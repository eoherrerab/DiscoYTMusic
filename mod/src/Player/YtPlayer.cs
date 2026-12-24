using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// The YouTube Music player: a hidden WebView2 window (<see cref="HostProcess"/>) driven from a worker thread.
    /// The game thread reads the public state below and queues commands; everything that talks to the page runs on
    /// the worker (or on the song-list / probe threads, each with its own tab).
    /// </summary>
    internal sealed partial class YtPlayer
    {
        private const int FullVolume = 100; // the game's Music volume does the mixing
        private const string MainTab = "main";
        private const string ListTab = "list";

        // ---------- State read by the game ----------

        public volatile PlayerSnapshot Current = new PlayerSnapshot();

        /// <summary>A playlist is open in the player: playback controls work.</summary>
        public volatile bool Ready;

        /// <summary>A playlist is being opened.</summary>
        public volatile bool Loading;

        /// <summary>The player could not be started, or was lost.</summary>
        public volatile bool Failed;

        /// <summary>...specifically: it was running and went away (closed, crashed).</summary>
        public volatile bool BrowserLost;

        public volatile bool RuntimeMissing;

        /// <summary>The sign-in window is shown to the user.</summary>
        public volatile bool SigningIn;

        public volatile bool CheckingAccount;

        /// <summary>Last error or progress message, for the UI.</summary>
        public volatile string Status = "";

        public enum LoadProblem { None, NoInternet, NotLoaded, NothingPlayable, CookieConsent }

        /// <summary>Why the last playlist did not open (no internet is retried; "not loaded" means it is gone).</summary>
        public volatile LoadProblem OpenProblem = LoadProblem.None;

        /// <summary>Id of the playlist open in the player (empty while none is).</summary>
        public volatile string LoadedId = "";

        /// <summary>How many times a playlist has been opened (again or not), for the activity log.</summary>
        public int OpenCount => Volatile.Read(ref openCount);
        private int openCount;

        /// <summary>The playlist Google last confirmed as there and playable, and when (UTC ticks; 0: not yet).</summary>
        public string PlaylistConfirmedId { get; private set; }
        public long PlaylistConfirmedTicks => Interlocked.Read(ref playlistConfirmedTicks);
        private long playlistConfirmedTicks;

        private void PlaylistConfirmed(string id)
        {
            PlaylistConfirmedId = id;
            Interlocked.Exchange(ref playlistConfirmedTicks, DateTime.UtcNow.Ticks);
        }

        public bool Running => worker != null && worker.IsAlive;

        /// <summary>
        /// Right after a song opens: a pause now is YouTube's own, and the player resumes it by itself (a pause asked
        /// by the user ends this time at once).
        /// </summary>
        public bool ResumesYouTubePauses => DateTime.UtcNow < autoResumeUntil;

        /// <summary>The WebView2 runtime's version once the player has started, or null.</summary>
        public string RuntimeVersion => host?.RuntimeVersion;

        // ---------- Internals ----------

        private readonly ConcurrentQueue<Cmd> commands = new ConcurrentQueue<Cmd>();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly object shutdownLock = new object();
        private readonly string dataDir;
        private readonly string hostExe;
        private readonly Action<string> log;
        private readonly Action<string> logWarn;

        private Thread worker;
        private volatile bool stopRequested;
        private HostProcess host;
        private IPage page;

        /// <summary>The playlist the user wants (kept while it is reopened, or while the connection is down).</summary>
        private PlaylistRef wanted;

        private bool volumeApplied;
        private DateTime autoResumeUntil = DateTime.MinValue;   // YouTube sometimes pauses a song right after opening it
        private int youThereLogged;                             // "Are you still there?" prompts answered and logged

        public YtPlayer(string dataDir, Action<string> log, Action<string> logWarn)
        {
            this.dataDir = dataDir;
            this.log = log;
            this.logWarn = logWarn;
            hostExe = Path.Combine(dataDir, Path.Combine("Host", "DiscoYTMusicHost.exe"));
        }

        private string ProfileDir => Path.Combine(dataDir, "WebView2Profile");

        // ---------- Commands (game thread) ----------

        /// <summary>Starts the worker (and the player process) if it is not running.</summary>
        public void Start()
        {
            if (Running) return;
            Failed = false;
            BrowserLost = false;
            RuntimeMissing = false;
            DiagError = null;
            Status = Text.Loading;
            OpenProblem = LoadProblem.None;
            stopRequested = false;
            worker = new Thread(Run) { IsBackground = true, Name = "DiscoYTMusic" };
            worker.Start();
        }

        public void Enqueue(CmdType type, int value = 0) => Post(new Cmd { Type = type, Value = value });

        public void PlayTrack(string videoId) => Post(new Cmd { Type = CmdType.PlayTrack, Text = videoId });

        /// <summary>Re-reads the song list of the playing playlist; the play queue is renewed at the next song.</summary>
        public void RefreshCurrent() => Post(new Cmd { Type = CmdType.Refresh });

        /// <param name="startPaused">
        /// Open it paused at the very start (during the loading screen); <see cref="PlayWhenOpen"/> cancels that.
        /// </param>
        public void Load(PlaylistRef pl, bool startPaused = false)
        {
            holdAtStart = startPaused;
            Offline = false; // a fresh attempt: set again if there is still no connection
            Ready = false;
            Loading = true;
            Status = Text.Loading;
            OpenProblem = LoadProblem.None;
            Post(new Cmd { Type = CmdType.Load, Playlist = pl });
        }

        /// <summary>
        /// Leaving the club: get the playlist ready at its first song, paused at the start, while the player is not
        /// heard (the next visit starts there, like the game's categories; ready, it starts at once).
        /// </summary>
        public void PrepareForNextVisit() => Post(new Cmd { Type = CmdType.PrepareStart });

        private void PrepareStart()
        {
            if (!Ready || wanted == null) return;
            var first = TracksListId == wanted.Id ? Tracks.Find(t => t.Playable && !string.IsNullOrEmpty(t.VideoId)) : null;
            if (first == null || Current.VideoId == first.VideoId)
            {
                page.Evaluate(PlayerScripts.PauseRewindJs);
                return;
            }
            log("Getting the first song ready for the next visit to the club.");
            holdAtStart = true;
            LoadPlaylist(wanted, first.VideoId); // opens there and holds it paused at the start
        }

        /// <summary>The club wants the playlist that is opening to play as soon as it is open.</summary>
        public void PlayWhenOpen() => holdAtStart = false;

        private volatile bool holdAtStart;

        private void Post(Cmd cmd)
        {
            commands.Enqueue(cmd);
            wake.Set();
        }

        /// <summary>Stops the worker and closes the player process (blocks up to a few seconds).</summary>
        public void Shutdown()
        {
            lock (shutdownLock)
            {
                stopRequested = true;
                wake.Set();
                worker?.Join(5000);
                worker = null;
                listThread = null;
                CloseListTab();
                host?.Dispose();
                host = null;
                Ready = false;
                Loading = false;
                SigningIn = false;
                CheckingAccount = false;
                LoadedId = "";
            }
        }

        /// <summary>Deletes the player's browser profile (sign-in, cookies). Only while the player is closed.</summary>
        public bool WipeProfileNow()
        {
            for (int attempt = 1; attempt <= 10; attempt++)
            {
                try
                {
                    if (Directory.Exists(ProfileDir)) Directory.Delete(ProfileDir, recursive: true);
                    Plugin.WipeProfile.Value = false;
                    loggedIn = 0;
                    log("Player profile deleted (signed out).");
                    return true;
                }
                catch (Exception e)
                {
                    if (attempt == 10) logWarn("Could not delete the player profile yet: " + e.Message);
                    Thread.Sleep(300); // the player's processes may still be closing
                }
            }
            return false;
        }

        // ---------- Worker ----------

        private void Run()
        {
            try
            {
                log("Starting the YouTube Music player (WebView2)...");
                if (Plugin.WipeProfile.Value) WipeProfileNow();
                host = HostProcess.Start(hostExe, ProfileDir, log, YtAudio.Write);
                if (host.RuntimeMissing)
                {
                    RuntimeMissing = true;
                    Fail(Text.WebView2Missing);
                    return;
                }
                log("Player ready, WebView2 runtime " + host.RuntimeVersion + ".");
                // Starting a process can minimize a full-screen game: bring it back.
                for (int i = 0; i < 8; i++)
                {
                    Thread.Sleep(250);
                    if (Win32.GameMinimized()) Win32.FocusGame();
                }
                page = host.Tab(MainTab);
                // The audio capture loads a small module from a blob: URL, which YouTube Music's content security
                // policy would refuse. The policy is only lifted in the mod's own hidden player.
                try { page.Send("Page.setBypassCSP", "{\"enabled\":true}"); }
                catch (Exception e) { logWarn("Could not relax the page's security policy (" + e.Message + "); the older audio capture will be used."); }
                page.Send("Page.addScriptToEvaluateOnNewDocument", "{\"source\":" + Json.Quote(PlayerScripts.CaptureJs) + "}");
                Status = "";
                MainLoop();
            }
            catch (Exception e)
            {
                if (!stopRequested)
                {
                    BrowserLost = true;
                    Fail(string.Format(Text.StartFailed, e.Message));
                }
            }
            finally
            {
                page = null;
            }
        }

        private void Fail(string message)
        {
            Ready = false;
            Loading = false;
            SigningIn = false;
            Failed = true;
            Status = message;
            lock (probeLock)
            {
                foreach (var id in new List<string>(probeResults.Keys))
                    if (probeResults[id] == ProbeResult.Checking) probeResults[id] = ProbeResult.Error;
            }
            logWarn(message);
        }

        private const double FastPollSeconds = 0.25;
        private DateTime fastPollUntil;

        private void MainLoop()
        {
            DateTime nextPoll = DateTime.UtcNow;
            DateTime nextUnmute = DateTime.UtcNow;
            string lastLogged = null;
            int failures = 0;
            while (!stopRequested)
            {
                try
                {
                    bool commanded = false;
                    while (commands.TryDequeue(out var cmd))
                    {
                        Execute(cmd);
                        commanded = true;
                    }
                    // After a command (play, pause, next...) the state is read more often for a moment, so the widget
                    // follows at once.
                    if (commanded)
                    {
                        fastPollUntil = DateTime.UtcNow.AddSeconds(2);
                        if (nextPoll > DateTime.UtcNow.AddSeconds(FastPollSeconds)) nextPoll = DateTime.UtcNow.AddSeconds(FastPollSeconds);
                    }

                    if (DateTime.UtcNow >= nextPoll)
                    {
                        var snap = Current = Poll();
                        WatchConnection(snap);
                        nextPoll = DateTime.UtcNow.AddSeconds(DateTime.UtcNow < fastPollUntil ? FastPollSeconds : 1);

                        string summary = snap.State + "|" + snap.Display + "|" + snap.Volume + "|" + snap.Muted;
                        if (Ready && summary != lastLogged)
                        {
                            log("Player: state=" + snap.State + " muted=" + snap.Muted + " volume=" + snap.Volume + " now=\"" + snap.Display + "\"");
                            lastLogged = summary;
                        }
                        RenewQueueIfStale(snap);
                        KeepInPlaylist(snap);
                        KeepAutoplayOff();
                        if (snap.LoggedIn.HasValue)
                        {
                            int value = snap.LoggedIn.Value ? 1 : 0;
                            if (value != loggedIn)
                            {
                                loggedIn = value;
                                log("YouTube Music account: " + (value == 1 ? "signed in" : "signed out"));
                            }
                            if (freshPage && Ready && !Offline)
                            {
                                freshPage = false;
                                AccountConfirmed();
                            }
                        }
                        CheckAccountAtSongStart(snap);
                        if (snap.YouThere > youThereLogged)
                        {
                            youThereLogged = snap.YouThere;
                            log("YouTube Music asked \"Are you still there?\": answered, playback goes on.");
                        }
                        else if (snap.YouThere < youThereLogged) youThereLogged = snap.YouThere; // a new page
                        if (Ready && snap.State == 1 && !volumeApplied)
                        {
                            page.Evaluate(string.Format(PlayerScripts.VolumeJs, FullVolume));
                            volumeApplied = true;
                        }
                        if (SigningIn && snap.LoggedIn == true && snap.Url.StartsWith("https://music.youtube.com"))
                        {
                            AccountConfirmed(); // Google has just let the user in: confirmed right now
                            FinishSignIn("signed in");
                        }
                        if (CheckingAccount && accountCheckUntil != DateTime.MinValue && (snap.LoggedIn.HasValue || DateTime.UtcNow > accountCheckUntil))
                        {
                            CheckingAccount = false;
                            accountCheckUntil = DateTime.MinValue;
                            if (!Ready) Navigate(page, "about:blank");
                        }
                        if (Ready && snap.State == 2 && DateTime.UtcNow < autoResumeUntil)
                        {
                            log("YouTube paused the song right after opening it; resuming.");
                            page.Evaluate(PlayerScripts.PlayJs);
                        }
                        if (Ready && snap.Muted && !snap.Ad && DateTime.UtcNow >= nextUnmute)
                        {
                            logWarn("Player was muted by YouTube, unmuting.");
                            page.Evaluate(string.Format(PlayerScripts.VolumeJs, FullVolume));
                            nextUnmute = DateTime.UtcNow.AddSeconds(5);
                        }
                    }

                    if (Ready && DateTime.UtcNow >= diagAt) RunDiagnostics();

                    if (host.WindowClosedByUser)
                    {
                        host.WindowClosedByUser = false;
                        if (SigningIn) FinishSignIn("sign-in window closed");
                    }
                    failures = 0;
                }
                catch (Exception e)
                {
                    if (stopRequested) break;
                    if (++failures >= 3 || !host.IsAlive)
                    {
                        BrowserLost = !host.IsAlive;
                        Fail(string.Format(Text.LostConnection, e.Message));
                        break;
                    }
                    logWarn("Player call failed (" + e.Message + "), retrying...");
                }
                wake.WaitOne(150);
            }
        }

        private void Execute(Cmd cmd)
        {
            switch (cmd.Type)
            {
                case CmdType.Load:
                    LoadPlaylist(cmd.Playlist);
                    return;
                case CmdType.Probe:
                    RunProbe(cmd.Playlist);
                    return;
                case CmdType.Refresh:
                    RefreshList();
                    return;
                case CmdType.PrepareStart:
                    PrepareStart();
                    return;
                case CmdType.SignIn:
                    if (cmd.Value == 1)
                    {
                        page.Send("Network.clearBrowserCookies");
                        log("Switching account: signed out first.");
                    }
                    log("Showing the sign-in window.");
                    Ready = false;
                    page.Send("Page.navigate", "{\"url\":" + Json.Quote(PlayerScripts.SignInUrl) + "}");
                    host.Window("show");
                    return;
                case CmdType.CheckAccount:
                    if (!Ready) Navigate(page, PlayerScripts.HomeUrl);
                    accountCheckUntil = DateTime.UtcNow.AddSeconds(15);
                    return;
                case CmdType.SignOut:
                    page.Send("Network.clearBrowserCookies");
                    ClearProbes();
                    loggedIn = 0;
                    log("Signed out of YouTube Music (browser profile cookies cleared).");
                    ActivityLog.Write("account.signOut", new ActivityFields { SignedIn = false });
                    if (wanted != null) LoadPlaylist(wanted);
                    else Navigate(page, "about:blank");
                    return;
            }

            // Playback controls only make sense once a playlist is open.
            if (!Ready) return;
            if (cmd.Type == CmdType.Toggle || cmd.Type == CmdType.Pause) autoResumeUntil = DateTime.MinValue; // the user wants it paused

            string result = null;
            switch (cmd.Type)
            {
                case CmdType.Next: result = page.Evaluate(PlayerScripts.NextJs); break;
                case CmdType.Previous: result = page.Evaluate(PlayerScripts.PrevJs); break;
                case CmdType.Toggle: result = page.Evaluate(PlayerScripts.ToggleJs); break;
                case CmdType.Play: result = page.Evaluate(PlayerScripts.PlayJs); break;
                case CmdType.Pause:
                    result = page.Evaluate(cmd.Value == 1 ? PlayerScripts.PauseRewindJs : PlayerScripts.PauseJs);
                    break;
                case CmdType.Shuffle: result = page.Evaluate(PlayerScripts.ShuffleJs); break;
                case CmdType.Volume: result = page.Evaluate(string.Format(PlayerScripts.VolumeJs, Clamp(cmd.Value))); break;
                case CmdType.PlayTrack:
                    autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
                    // The song that is playing (or just opened): from its start again, like the game. (Clicking it in
                    // the page's queue would pause it instead.)
                    if (cmd.Text == Current.VideoId)
                    {
                        page.Evaluate(PlayerScripts.RestartJs);
                        return;
                    }
                    // Not in the part of the queue the page has loaded: reopen the playlist at that song.
                    if (page.Evaluate(string.Format(PlayerScripts.PlayTrackJs, Json.Quote(cmd.Text))) == "missing" && wanted != null)
                        LoadPlaylist(wanted, cmd.Text);
                    return;
            }
            if (result == "missing") logWarn("Control for " + cmd.Type + " not found on the YouTube Music page.");
        }

        // ---------- Page helpers ----------

        private PlayerSnapshot Poll()
        {
            object o = Json.Parse(page.Evaluate(PlayerScripts.StateJs));
            return new PlayerSnapshot
            {
                Ready = Json.Bool(o, "ready"),
                State = (int)Json.Num(o, "state", -1),
                Title = Json.Str(o, "title") ?? "",
                Author = Json.Str(o, "author") ?? "",
                VideoId = Json.Str(o, "videoId") ?? "",
                Volume = (int)Json.Num(o, "volume", -1),
                Shuffle = Json.Bool(o, "shuffle"),
                LoggedIn = Json.Get(o, "loggedIn") is bool value ? value : (bool?)null,
                YouThere = (int)Json.Num(o, "youThere", 0),
                Ad = Json.Bool(o, "ad"),
                Muted = Json.Bool(o, "muted"),
                Url = Json.Str(o, "url") ?? "",
                Time = Json.Num(o, "time", 0),
                Duration = Json.Num(o, "duration", 0),
                Live = Json.Bool(o, "live"),
                ReadAt = System.Diagnostics.Stopwatch.GetTimestamp(),
            };
        }

        private void Navigate(IPage tab, string url)
        {
            if (tab == page) freshPage = true;
            tab.Send("Page.navigate", "{\"url\":" + Json.Quote(url) + "}");
            Thread.Sleep(500);
            if (!url.StartsWith("about:")) WaitForApp(tab);
        }

        private void WaitForApp(IPage tab)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < deadline && !stopRequested)
            {
                try
                {
                    if (Json.Bool(Json.Parse(tab.Evaluate(PlayerScripts.AppReadyJs)), "ready")) return;
                }
                catch { }
                Thread.Sleep(300);
            }
            throw new TimeoutException("Timed out loading YouTube Music");
        }

        private static int Clamp(int volume) => volume < 0 ? 0 : volume > 100 ? 100 : volume;

    }
}
