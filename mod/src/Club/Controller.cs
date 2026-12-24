using System;
using System.Collections;
using System.Threading;
using Enums;
using TMPro;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// Unity-side glue (one instance, survives scene loads): adds the YT MUSIC category to the club's music widget,
    /// switches between the game's music and YouTube Music, and keeps the widget in sync with the player.
    /// </summary>
    internal sealed partial class Controller : MonoBehaviour
    {
        internal static Controller Instance;

        private const string SourceYouTube = "youtube";
        private const string SourceGame = "game";

        // The club's music widget (null outside the club).
        private MusicPanel panel;
        private SelectedButtonController customButton;
        private YtAudio audio;

        /// <summary>YT MUSIC is the selected category.</summary>
        private bool ytMode;

        /// <summary>Playlist last asked of the player (to avoid opening it twice).</summary>
        private string requestedId;

        private bool gameWindowUnknown = true;

        /// <summary>YT MUSIC is selected in the club: the widget drives YouTube Music, the game's music is held back.</summary>
        internal bool TakingOver => panel != null && ytMode;

        private void Awake()
        {
            Instance = this;
            audio = gameObject.AddComponent<YtAudio>();
            DefaultAudioDevice.Watch();
            Text.Changed += OnLanguageChanged;
            Win32.RememberGameWindow();
            Application.quitting += () =>
            {
                WritePendingSelects(null);
                ActivityLog.Write("game.quit");
                ActivityLog.Close();
                // Never hold up the game's closing: the player is asked to close, and given a moment. If it is busy
                // (e.g. waiting for a page that cannot load without internet), the game closes anyway; the player
                // program closes by itself once the game is gone.
                var shutdown = new Thread(() => { try { Plugin.Player.Shutdown(); } catch { } }) { IsBackground = true, Name = "DiscoYTMusic-quit" };
                shutdown.Start();
                shutdown.Join(QuitWaitMs);
            };
        }

        private const int QuitWaitMs = 2000;
        private long signedInNotedTicks;
        private long playlistNotedTicks;

        private void Start()
        {
            // At game start, check the saved playlist if the mod is on, or if it turned itself off because the playlist
            // was unavailable (it may be back).
            bool wasUnavailable = !Plugin.Enabled.Value && Text.Reasons.AboutPlaylist(Plugin.DisabledReason.Value);
            if (Plugin.Enabled.Value || wasUnavailable) ValidateSavedPlaylist("game start");
        }

        private float lastFrameAt;

        /// <summary>Diagnostics: logs when the game itself stopped for a while (scene loads, saving...).</summary>
        private void NoteGameFreezes()
        {
            float now = Time.realtimeSinceStartup;
            if (lastFrameAt > 0f && now - lastFrameAt > 0.5f)
            {
                Plugin.LogInfo("The game was frozen for " + ((now - lastFrameAt) * 1000f).ToString("0") + " ms (scene: "
                    + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ").");
                if (TakingOver) YtAudio.LogReport("during the freeze");
            }
            lastFrameAt = now;
        }

        private void Update()
        {
            NoteGameFreezes();
            if (Time.frameCount % 30 == 0) FollowGameLanguage();
            CheckValidation();
            if (gameWindowUnknown && Time.frameCount % 60 == 0)
            {
                Win32.RememberGameWindow();
                gameWindowUnknown = false;
            }
            FollowAudioDeviceChanges();
            RestoreGameTitleWhenDue();
            UpdateSongTime();
            ShowYtInCategoryBar();
            FollowBuffering();
            FollowOfflineYtButton();

            var player = Plugin.Player;
            if (player.LoggedIn.HasValue)
            {
                string signedIn = player.LoggedIn.Value ? "yes" : "no";
                bool changed = Plugin.SignedIn.Value != signedIn;
                if (changed) Plugin.SignedIn.Value = signedIn;
            }
            long playlistConfirmed = player.PlaylistConfirmedTicks;
            if (playlistConfirmed != 0 && playlistConfirmed != playlistNotedTicks)
            {
                playlistNotedTicks = playlistConfirmed;
                Plugin.PlaylistCheckedAt.Value = player.PlaylistConfirmedId + "|"
                    + new System.DateTime(playlistConfirmed, System.DateTimeKind.Utc).ToString("o");
            }
            // When Google last confirmed it (not each re-reading of an open page): for Options' "last check".
            long confirmed = player.AccountConfirmedTicks;
            if (confirmed != 0 && confirmed != signedInNotedTicks)
            {
                signedInNotedTicks = confirmed;
                Plugin.SignedInCheckedAt.Value = new System.DateTime(confirmed, System.DateTimeKind.Utc).ToString("o");
            }

            FollowConnection();
            if (panel != null && offlinePaused && !ytMode) return;
            if (panel == null || !ytMode) return;
            if (!CheckPlayerHealth(player)) return;

            FollowForYouTubeMusic(player);
            TrackActivity();
            SyncWidget();
            if (Time.unscaledTime >= nextSectionRefresh)
            {
                RefreshSection();
                nextSectionRefresh = Time.unscaledTime + 0.5f;
            }
        }

        private void LateUpdate()
        {
            // Keep the game's own music silent while YouTube Music plays (or is about to). The sources are muted
            // directly: the "MusicVolume" mixer value is read back (and saved!) by the game's Sound options.
            if (TakingOver) SetGameMusicMuted(true);
        }

        private bool waitingForClub;

        /// <summary>
        /// The widget starts while the loading screen is still showing, during the club's first heavy frames.
        /// YT MUSIC is selected and shown at once (the game's song never appears), but it only starts sounding once
        /// the club is on screen (its first frame, like the game's own music). With a game category nothing waits.
        /// </summary>
        private IEnumerator EnterYtOnceClubShows(MusicPanel p)
        {
            waitingForClub = true;
            OnYtClicked(startPlaying: false);
            // The widget starts while the club is still loading; the next frame is the first one on screen (the
            // club fading in from black, when the game starts its own music too). No need to wait for the game to
            // run smoothly: the sound has its own thread and a queue in Windows, so the last hitches of the loading
            // do not cut it.
            yield return null;
            bool stillWaiting = waitingForClub;
            waitingForClub = false;
            // Still wanted (the user may have picked a game category meanwhile)?
            if (panel == p && stillWaiting && ytMode) StartYtPlayback();
        }

        // ---------- Music widget lifecycle ----------

        internal void OnPanelStart(MusicPanel p)
        {
            panel = p;
            offlinePaused = false;
            title = MusicPanelAccess.Get<TextMeshProUGUI>(p, "trackNameText");
            titleAlpha = title.alpha;
            widgetFont = title.font;
            try
            {
                nowPlaying = Marquee.Create(title);
            }
            catch (Exception e)
            {
                nowPlaying = null;
                Plugin.Log.LogWarning("Two-line title unavailable: " + e.Message);
            }
            AddSongTimeRow(p);
            playButton = MusicPanelAccess.Get<SelectedButtonController>(p, "playPauseButton");
            shuffleButton = MusicPanelAccess.Get<ToggleButtonController>(p, "shuffleButton");
            customButton = MusicPanelAccess.Get<SelectedButtonController>(p, "Custom");
            ytMode = false;
            requestedId = null;
            try
            {
                BuildCategory(p);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not add the YT MUSIC category: " + e);
                return;
            }
            ytButton.gameObject.SetActive(Plugin.Enabled.Value);
            if (Plugin.Enabled.Value && Plugin.LastSource.Value == SourceYouTube) StartCoroutine(EnterYtOnceClubShows(p));
        }

        /// <summary>The game started its main-menu theme (leaving the club): give the music back at once.</summary>
        internal void OnLeavingClub()
        {
            if (panel == null || !ytMode) return;
            waitingForClub = false;
            Plugin.Player.Enqueue(CmdType.Pause);
            Plugin.Player.PrepareForNextVisit();
            Restore(refreshWidget: false, inClub: false);
            ytMode = false; // still the choice for the next visit (LastSource is kept)
        }

        internal void OnPanelDestroy(MusicPanel p)
        {
            if (p != panel) return;
            waitingForClub = false;
            if (ytMode)
            {
                Plugin.Player.Enqueue(CmdType.Pause);
                Restore(refreshWidget: false, inClub: false);
                ytMode = false;
            }
            panel = null;
        }

        // ---------- Switching between YouTube Music and the game's music ----------

        /// <param name="startPlaying">False while the club is not on screen yet: selected and shown, but silent.</param>
        private void OnYtClicked(bool startPlaying = true)
        {
            offlinePaused = false;
            if (panel == null) return;
            panel.ResetButtonsAndSections();
            // The reset above unblocks CUSTOM, which the game keeps blocked when the user has no music of their own.
            if (SettingsManager.instance != null && SettingsManager.instance.selectedMyMusic == 0) customButton.BlockButton();
            ytSection.SetActive(true);
            if (ytButton.isBlocked) ytButton.ResetButton(); // greyed while waiting for the connection (see FollowOfflineYtButton)
            ytButton.SelectOn();
            EnterYt(startPlaying);
            // Also when YouTube Music comes back by itself (connection back) with the list open: YT MUSIC in view.
            ShowSelectedCategoryInBar();
            if (listHeader != null)
            {
                if (listHeaderOriginal == null) listHeaderOriginal = listHeader.text;
                if (listHeaderLoc != null) listHeaderLoc.enabled = false; // it would re-translate the header otherwise
            }
            RefreshSection();
        }

        private void EnterYt(bool startPlaying)
        {
            ytMode = true;
            Plugin.LastSource.Value = SourceYouTube;
            Apply(startPlaying);
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            if (!pl.IsValid) SetTitle(Text.NoPlaylistSet);
            else if (startPlaying) RequestPlaylist(pl, forceReload: false, fromStart: true);
        }

        /// <summary>The club is on screen: YouTube Music starts sounding.</summary>
        private void StartYtPlayback()
        {
            // Keep showing "playing" until the player reports it (the Play command takes a moment).
            optimisticPlaying = true;
            optimisticUntil = Time.unscaledTime + 2f;
            audio.Play();
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            if (pl.IsValid) RequestPlaylist(pl, forceReload: false, fromStart: true);
        }

        /// <summary>Makes the player play <paramref name="pl"/>: resumes it if it is already open, otherwise opens it.</summary>
        /// <param name="fromStart">
        /// Entering the club or picking YT MUSIC: like the game's categories, the playlist starts at its first song
        /// (an already open playlist is not resumed where it was left).
        /// </param>
        private void RequestPlaylist(PlaylistRef pl, bool forceReload, bool fromStart = false)
        {
            var player = Plugin.Player;
            if (player.SigningIn) return; // resumes when the sign-in window closes
            if (!player.Running)
            {
                player.Start();
                requestedId = null;
            }
            if (!forceReload && player.Ready && player.LoadedId == pl.Id)
            {
                YtAudio.ReleaseWhenSoundArrives();
                var first = fromStart && player.TracksListId == pl.Id
                    ? player.Tracks.Find(t => t.Playable && !string.IsNullOrEmpty(t.VideoId)) : null;
                if (first != null) player.PlayTrack(first.VideoId); // from its start (the same song: back to 0:00)
                else player.Enqueue(CmdType.Play);
            }
            else if (forceReload || requestedId != pl.Id || (!player.Loading && !player.Ready))
            {
                requestedId = pl.Id;
                player.Load(pl);
            }
            else
            {
                player.PlayWhenOpen(); // still opening (e.g. from the loading screen): play once it is open
            }
        }

        /// <summary>Called before the game switches to one of its own categories.</summary>
        internal void OnGameCategoryChosen()
        {
            waitingForClub = false; // a game category picked before YouTube Music started sounding wins
            if (offlinePaused && !switchingForOffline)
            {
                // The user picked a game category: stop waiting to go back to YouTube Music, and keep the player
                // paused (it would otherwise pick the song up again, unheard, once the connection is back).
                offlinePaused = false;
                Plugin.LastSource.Value = SourceGame;
                Plugin.Player.Enqueue(CmdType.Pause);
            }
            if (!ytMode) return;
            ytMode = false;
            Plugin.LastSource.Value = SourceGame;
            Plugin.Player.Enqueue(CmdType.Pause);
            Restore(refreshWidget: false);
            if (ytButton != null) ytButton.ResetButton();
            if (ytSection != null) ytSection.SetActive(false);
            RestoreListHeader();
        }

        /// <summary>Options saved a new playlist link.</summary>
        internal void OnPlaylistChanged()
        {
            if (!ytMode) return;
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            if (pl.IsValid) RequestPlaylist(pl, forceReload: true);
            else SetTitle(Text.NoPlaylistSet);
        }

        /// <summary>Turns the mod on/off (Options switch, or automatically when something is wrong).</summary>
        /// <param name="reasonCode">Why it turned itself off: a <see cref="Text.Reasons"/> code (null when the user did).</param>
        /// <param name="logReason">The activity log's mod.statusReason when it is not the user nor a reason code.</param>
        internal void SetEnabled(bool on, string reasonCode = null, string logReason = null)
        {
            Plugin.Enabled.Value = on;
            Plugin.DisabledReason.Value = on ? "" : reasonCode ?? "";
            string reason = reasonCode != null ? Text.Reason(reasonCode) : null;
            if (!on)
            {
                if (panel != null && ytMode) FallBackToGame(reason ?? Text.TurnedOff);
                Plugin.LastSource.Value = SourceGame;
                ThreadPool.QueueUserWorkItem(_ => Plugin.Player.Shutdown()); // frees the player without a hitch
            }
            if (ytButton != null) ytButton.gameObject.SetActive(on);
            Plugin.LogInfo(on ? "YouTube Music turned on." : "YouTube Music turned off" + (reasonCode != null ? ": " + reasonCode : "."));
            if (on && !suppressValidation) ValidateSavedPlaylist("turned on");
            ActivityLog.Write(on ? "mod.enable" : "mod.disable",
                new ActivityFields { StatusReason = logReason ?? StatusReason(reasonCode) });
        }

        /// <summary>The activity log's mod.statusReason for a <see cref="Text.Reasons"/> code (none: the user).</summary>
        private static string StatusReason(string reasonCode)
        {
            if (string.IsNullOrEmpty(reasonCode)) return "user";
            int bar = reasonCode.IndexOf('|');
            switch (bar > 0 ? reasonCode.Substring(0, bar) : reasonCode)
            {
                case Text.Reasons.PlaylistUnavailable: return "playlist_unavailable";
                case Text.Reasons.NoPlayable: return "no_playable";
                case Text.Reasons.PlayerKeptClosing: return "player_kept_closing";
                case Text.Reasons.Diagnostics: return "self_check_failed";
                default: return "other";
            }
        }

        /// <summary>
        /// Leaves YT MUSIC for the game category used before it (DANCE if that was CUSTOM without the user's music).
        /// The reason shows on the widget for a few seconds.
        /// </summary>
        /// <param name="keepSource">Keep YT MUSIC as the remembered choice (it comes back by itself).</param>
        private void FallBackToGame(string reason, bool keepSource = false, string message = null)
        {
            Plugin.LogWarning("YouTube Music stopped (the game's music meanwhile): " + reason);
            // A "Buffering..." in progress ends here: the time it lasted is YouTube Music's, not the game music's.
            if (buffering) EndBuffering(Plugin.Player.Current);
            ytMode = false;
            if (!keepSource) Plugin.LastSource.Value = SourceGame;
            Restore(refreshWidget: false);
            ytButton.ResetButton();
            ytSection.SetActive(false);
            RestoreListHeader();

            var current = MusicPanelAccess.Get<string>(panel, "currentMusicCategory");
            MusicCategories category;
            try { category = (MusicCategories)Enum.Parse(typeof(MusicCategories), current, ignoreCase: true); }
            catch { category = MusicCategories.Dance; }
            if (category == MusicCategories.Custom && SettingsManager.instance.selectedMyMusic == 0) category = MusicCategories.Dance;
            panel.ChangeSection(category);
            // With the list open, its category bar would still show YT MUSIC: move it to the category now playing.
            ShowSelectedCategoryInBar();

            SetTitle(message ?? string.Format(Text.FellBack, reason));
            restoreGameTitleAt = Time.unscaledTime + 5f;
        }

        // ---------- Audio ----------

        /// <summary>YouTube Music takes over: the game's track keeps running muted (looping, so it never advances).</summary>
        private void Apply(bool startAudio = true)
        {
            lastText = lastArtist = null;
            lastPlayingVisual = null;
            var am = AudioManager.Instance;
            if (am != null)
            {
                am.mainAudioSource.loop = true;
                SetGameMusicMuted(true);
            }
            if (startAudio) audio.Play(); // YouTube Music now sounds through the game's Music channel
            if (nowPlaying != null && title != null)
            {
                title.alpha = 0f; // hidden, but keeps its place in the layout
                nowPlaying.gameObject.SetActive(true);
            }
            SetTitle(Text.Loading);
        }

        /// <summary>Gives the music back to the game.</summary>
        /// <param name="inClub">
        /// False when the club is being left: the game has already switched to its main-menu theme, which must keep
        /// looping (otherwise the game's stale end-of-track handler plays club songs in the menu).
        /// </param>
        private void Restore(bool refreshWidget, bool inClub = true)
        {
            pausedForDevice = false;
            var am = AudioManager.Instance;
            if (am != null)
            {
                if (inClub && am.mainAudioSource.clip != am.baseMusic) am.mainAudioSource.loop = false;
                SetGameMusicMuted(false);
            }
            audio.Stop();
            if (nowPlaying != null) nowPlaying.gameObject.SetActive(false);
            if (title != null) title.alpha = titleAlpha;
            lastText = lastArtist = null;
            if (!refreshWidget || panel == null) return;
            try
            {
                if (panel.TrackList != null && panel.TrackList.Count > 0)
                    MusicPanelAccess.Call(panel, "UpdateTrackName");
                MusicPanelAccess.Call(panel, "UpdatePlayPauseButtonState");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not restore the music widget: " + e.Message);
            }
        }

        private static void SetGameMusicMuted(bool muted)
        {
            var am = AudioManager.Instance;
            if (am == null) return;
            if (am.mainAudioSource != null && am.mainAudioSource.mute != muted) am.mainAudioSource.mute = muted;
            if (am.eventAudioSource != null && am.eventAudioSource.mute != muted) am.eventAudioSource.mute = muted;
        }
    }
}
