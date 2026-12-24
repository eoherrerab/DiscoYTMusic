using System;
using System.Collections.Generic;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>Opening a playlist, and reading its song list in batches (in a second tab, on its own thread).</summary>
    internal sealed partial class YtPlayer
    {
        // ---------- Playlist info and song list, read by the game ----------

        public volatile string PlaylistName = "";

        /// <summary>Who the playlist / album is credited to (owner, artist, "Various Artists"...).</summary>
        public volatile string PlaylistOwner = "";

        /// <summary>Songs read so far. Replaced (never modified) when more arrive; <see cref="TracksVersion"/> changes.</summary>
        public volatile List<TrackInfo> Tracks = new List<TrackInfo>();

        public volatile int TracksVersion;

        /// <summary>Playlist the <see cref="Tracks"/> belong to.</summary>
        public volatile string TracksListId = "";

        public volatile bool HasMoreTracks;
        public volatile bool FetchingTracks;
        public volatile bool ListFailed;

        private volatile bool moreRequested;
        private volatile string continuationToken;
        private IPage listTab;
        private Thread listThread;

        /// <summary>The song list in the game scrolled near its end: fetch the next batch.</summary>
        /// <summary>While the same playlist is opened again at one of its songs: that song.</summary>
        public volatile TrackInfo Reopening;

        /// <summary>The whole song list is read and none of its songs can be played.</summary>
        public volatile bool NothingPlayable;

        public void RequestMoreTracks()
        {
            if (HasMoreTracks && !FetchingTracks) moreRequested = true;
        }

        /// <summary>
        /// Opens <paramref name="pl"/> in the player (at <paramref name="startVideoId"/> if given) and waits until it
        /// plays. Reopening the same playlist at a song keeps the song list already read.
        /// </summary>
        private void LoadPlaylist(PlaylistRef pl, string startVideoId = null)
        {
            try
            {
                OpenPlaylist(pl, startVideoId);
            }
            finally
            {
                Loading = false;
                Reopening = null;
                YtAudio.ResumeInput(); // whatever happened, the sound is never left shut off
            }
        }

        private void OpenPlaylist(PlaylistRef pl, string startVideoId)
        {
            bool sameList = wanted != null && wanted.Id == pl.Id && startVideoId != null;
            Reopening = sameList ? Tracks.Find(t => t.VideoId == startVideoId) : null;
            YtAudio.SuspendInput(); // nothing of the page being left is heard
            OpenProblem = LoadProblem.None;
            wanted = pl;
            Ready = false;
            Loading = true;
            LoadedId = "";
            if (!sameList)
            {
                NothingPlayable = false;
                queueStale = false;
                PlaylistName = "";
                PlaylistOwner = "";
                Tracks = new List<TrackInfo>();
                TracksListId = pl.Id;
                HasMoreTracks = false;
                TracksVersion++;
            }
            autoplayResult = null;
            nextAutoplayCheck = DateTime.MinValue;
            repeatResult = null;
            nextRepeatCheck = DateTime.MinValue;
            volumeApplied = false;
            log("Opening " + pl.Kind + " " + pl.Id);
            if (!IsOnline())
            {
                // Known at once: no need to wait for the page to time out (e.g. the loading screen would wait for it).
                NoConnectionToOpen(pl);
                return;
            }
            Navigate(page, startVideoId == null
                ? pl.WatchUrl
                : "https://music.youtube.com/watch?v=" + Uri.EscapeDataString(startVideoId) + "&list=" + Uri.EscapeDataString(pl.Id));
            // The new page is in place (the old one, and its sound, are gone): take its sound from the very start.
            YtAudio.ResumeInput();

            // The song list is read alongside (without holding up playback): it also tells early if nothing can play.
            if (!sameList) StartListLoader(pl);
            var deadline = DateTime.UtcNow.AddSeconds(30);
            var askPlayAt = DateTime.UtcNow.AddSeconds(10);
            var nudgeAt = DateTime.UtcNow.AddSeconds(5);
            bool nudged = false;
            PlayerSnapshot snap = null;
            var consentSince = DateTime.MinValue;
            while (DateTime.UtcNow < deadline && !stopRequested)
            {
                snap = Poll();
                if (snap.Ready && (snap.IsPlaying || snap.Ad)) break;
                // YouTube's cookie question (Europe and others). The player program answers it ("reject all") by
                // itself; if the page is still there after a while, it could not: stop waiting.
                if (!IsCookieConsentPage(snap.Url)) consentSince = DateTime.MinValue;
                else if (consentSince == DateTime.MinValue)
                {
                    consentSince = DateTime.UtcNow;
                    log("YouTube's cookie consent page is open (" + snap.Url + "); waiting for the player program to decline it.");
                }
                else if ((DateTime.UtcNow - consentSince).TotalSeconds > ConsentWaitSeconds) break;
                if (NothingPlayable) break;
                if (!nudged && snap.Ready && DateTime.UtcNow > nudgeAt && TracksListId == pl.Id)
                {
                    // Not playing after a few seconds: maybe the page landed on a song that cannot play (e.g. the
                    // first one is greyed out). Go to the first one that can.
                    var first = Tracks.Find(t => t.Playable && !string.IsNullOrEmpty(t.VideoId));
                    if (first != null && first.VideoId != snap.VideoId)
                    {
                        nudged = true;
                        log("Not playing yet; starting at the first playable song, " + first.VideoId + ".");
                        page.Evaluate(string.Format(PlayerScripts.PlayTrackJs, Json.Quote(first.VideoId)));
                    }
                }
                if (snap.Ready && DateTime.UtcNow > askPlayAt)
                {
                    page.Evaluate(PlayerScripts.PlayJs);
                    askPlayAt = DateTime.UtcNow.AddSeconds(10);
                }
                Thread.Sleep(400);
            }
            Loading = false;
            Reopening = null;

            if (NothingPlayable && !stopRequested)
            {
                Status = Text.NoPlayableSongs;
                OpenProblem = LoadProblem.NothingPlayable;
                logWarn("None of the songs of " + pl.Id + " can be played.");
                return;
            }
            bool opened = snap != null && snap.Ready;
            if (!opened && !stopRequested && snap != null && IsCookieConsentPage(snap.Url))
            {
                // Not "the playlist is gone": the mod stays on and tries again next time.
                Status = Text.CookieConsentBlocked;
                OpenProblem = LoadProblem.CookieConsent;
                logWarn("YouTube's cookie consent page could not be answered (" + snap.Url + "); the game's music meanwhile.");
                return;
            }
            if (!opened && !stopRequested && !IsOnline())
            {
                NoConnectionToOpen(pl);
                return;
            }
            if (!opened)
            {
                Status = Text.PlaylistDidNotLoad;
                OpenProblem = LoadProblem.NotLoaded;
                logWarn("The YouTube Music player did not load for " + pl.Id + " (" + snap?.Url + ").");
                return;
            }

            // Also registered for every new document; run now in case the page was already there.
            try { page.Evaluate(PlayerScripts.CaptureJs); }
            catch (Exception e) { logWarn("Audio capture hook: " + e.Message); }

            Current = snap;
            autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
            LoadedId = pl.Id;
            Interlocked.Increment(ref openCount);
            Status = "";
            Offline = false;
            Ready = true;
            diagAt = DateTime.UtcNow.AddSeconds(2);
            diagRetried = false;
            log("Playing " + pl.Id + " (state " + snap.State + (snap.Ad ? ", ad" : "") + ")");
            if (holdAtStart)
            {
                // Opened during the loading screen: back to the start, paused, until the club is on screen.
                holdAtStart = false;
                autoResumeUntil = DateTime.MinValue;
                page.Evaluate(PlayerScripts.PauseRewindJs);
                log("Held at the start until the club shows.");
            }

        }

        /// <summary>Refresh: reads the song list again from scratch; the play queue follows at the next song.</summary>
        private void RefreshList()
        {
            if (wanted == null || !Ready) return;
            log("Refreshing the song list of " + wanted.Id + ".");
            Tracks = new List<TrackInfo>();
            TracksListId = wanted.Id;
            HasMoreTracks = false;
            TracksVersion++;
            StartListLoader(wanted);
            // The play queue YouTube Music built when the playlist opened does not change by itself:
            // reopen it at the next song, so the current one is not interrupted.
            staleVideoId = Current.VideoId ?? "";
            queueStale = true;
            checkCurrentAfterRefresh = true;
        }

        // ---------- Song list ----------

        private void StartListLoader(PlaylistRef pl)
        {
            listThread = new Thread(() => ListLoader(pl)) { IsBackground = true, Name = "DiscoYTMusic-list" };
            listThread.Start();
        }

        /// <summary>
        /// Keeps a background tab on the playlist page: reads the first batch of songs, then one more each time
        /// <see cref="RequestMoreTracks"/> asks. Ends when another playlist is opened (or a Refresh starts a new loader).
        /// </summary>
        private void ListLoader(PlaylistRef pl)
        {
            Thread me = Thread.CurrentThread;
            bool StillWanted() => !stopRequested && listThread == me && wanted != null && wanted.Id == pl.Id;

            FetchingTracks = true;
            ListFailed = false;
            try
            {
                OpenListTab(pl);
                object first = Json.Parse(listTab.Evaluate(PlayerScripts.FirstPageJs, awaitPromise: true, timeoutMs: 60000));
                if (!StillWanted()) return;
                if (Json.Str(first, "error") != null)
                {
                    logWarn("Could not read the song list (" + Json.Str(first, "error") + ")");
                    return;
                }
                PlaylistName = Json.Str(first, "name") ?? "";
                PlaylistOwner = Json.Str(first, "owner") ?? "";
                if (PlaylistOwner.Length == 0)
                    logWarn("Could not find who the playlist is credited to. Header: " + (Json.Str(first, "ownerDebug") ?? ""));
                AppendTracks(pl, Json.Get(first, "items"), Json.Str(first, "token"));
                log("Song list \"" + PlaylistName + "\" by \"" + PlaylistOwner + "\": " + Tracks.Count + " songs loaded" + (HasMoreTracks ? " (more available)" : ""));
                FetchingTracks = false;
                if (Tracks.Count > 0) PlaylistConfirmed(pl.Id); // read from Google just now

                while (StillWanted())
                {
                    if (moreRequested && HasMoreTracks)
                    {
                        moreRequested = false;
                        FetchingTracks = true;
                        string script = PlayerScripts.MorePageJs.Replace("__TOKEN__", Json.Quote(continuationToken));
                        object more;
                        try
                        {
                            more = Json.Parse(listTab.Evaluate(script, awaitPromise: true, timeoutMs: 45000));
                        }
                        catch (Exception e)
                        {
                            // A throttled background tab can stall: reopen it (after the connection is back, if that was it).
                            logWarn("Loading more songs stalled (" + e.Message + "), reopening the song list tab.");
                            if (!IsOnline() && !WaitForConnection(StillWanted)) break;
                            OpenListTab(pl);
                            more = Json.Parse(listTab.Evaluate(script, awaitPromise: true, timeoutMs: 45000));
                        }
                        if (!StillWanted()) break;

                        string error = Json.Str(more, "error");
                        if (error != null)
                        {
                            if (!IsOnline())
                            {
                                logWarn("No connection while loading more songs; they load when it is back.");
                                FetchingTracks = false;
                                if (!WaitForConnection(StillWanted)) break;
                                moreRequested = true;
                                continue;
                            }
                            logWarn("Could not load more songs: " + error);
                            HasMoreTracks = false;
                        }
                        else
                        {
                            AppendTracks(pl, Json.Get(more, "items"), Json.Str(more, "token"));
                            log("Song list: " + Tracks.Count + " songs loaded" + (HasMoreTracks ? " (more available)" : ""));
                        }
                        FetchingTracks = false;
                    }
                    Thread.Sleep(200);
                }
            }
            catch (Exception e)
            {
                if (StillWanted())
                {
                    ListFailed = true;
                    HasMoreTracks = false;
                    logWarn("Reading the song list failed: " + e.Message);
                }
            }
            finally
            {
                if (listThread == me) FetchingTracks = false;
            }
        }

        private void OpenListTab(PlaylistRef pl)
        {
            CloseListTab();
            listTab = host.OpenTab(ListTab, pl.PageUrl);
            WaitForApp(listTab);
        }

        private void CloseListTab()
        {
            if (listTab != null && host != null) host.CloseTab(ListTab);
            listTab = null;
        }

        /// <summary>Adds a batch to a new copy of the list (skipping songs already in it) and publishes it.</summary>
        private void AppendTracks(PlaylistRef pl, object items, string token)
        {
            var list = new List<TrackInfo>(Tracks);
            var seen = new HashSet<string>();
            foreach (var track in list)
                if (!string.IsNullOrEmpty(track.VideoId)) seen.Add(track.VideoId);

            int added = 0;
            foreach (var item in Json.Arr(items) ?? new List<object>())
            {
                string videoId = Json.Str(item, "videoId") ?? "";
                if (videoId.Length > 0 && !seen.Add(videoId)) continue;
                list.Add(new TrackInfo
                {
                    Title = Json.Str(item, "title") ?? "",
                    Artist = Json.Str(item, "artist") ?? "",
                    Duration = Json.Str(item, "duration") ?? "",
                    VideoId = videoId,
                    Playable = Json.Bool(item, "playable", def: true),
                });
                added++;
            }
            continuationToken = token;
            HasMoreTracks = !string.IsNullOrEmpty(token) && added > 0;
            bool anyPlayable = list.Exists(t => t.Playable && !string.IsNullOrEmpty(t.VideoId));
            if (!anyPlayable && HasMoreTracks) moreRequested = true; // keep reading: maybe further down
            NothingPlayable = !anyPlayable && !HasMoreTracks && list.Count > 0;
            Tracks = list;
            TracksListId = pl.Id;
            TracksVersion++;
        }

        private const double ConsentWaitSeconds = 15;

        /// <summary>YouTube's / Google's cookie consent page (consent.youtube.com, consent.google.com...).</summary>
        private static bool IsCookieConsentPage(string url) =>
            !string.IsNullOrEmpty(url) && url.StartsWith("https://consent.", StringComparison.OrdinalIgnoreCase);

        /// <summary>No internet is not "the playlist is gone": everything stays on and it is tried again.</summary>
        private void NoConnectionToOpen(PlaylistRef pl)
        {
            Status = Text.NoInternet;
            OpenProblem = LoadProblem.NoInternet;
            offlineRetryAt = DateTime.UtcNow.AddSeconds(RetrySeconds);
            logWarn("Could not open " + pl.Id + ": no connection. Retrying every " + RetrySeconds + " s.");
        }
    }
}
