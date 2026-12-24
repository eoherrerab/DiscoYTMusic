using System.Threading;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// Keeping things working: the player closing (reopened up to 3 times), the self-check, playlists that stop
    /// existing, no internet (game music meanwhile), the saved playlist's check, and resetting to defaults.
    /// </summary>
    internal sealed partial class Controller
    {
        private const int MaxRelaunches = 3;
        private const float StableResetSeconds = 300f;  // this long playing fine forgets earlier relaunches

        private int relaunches;
        private float stableSince = -1f;

        /// <summary>Handles player problems while YT MUSIC is selected. False if the frame should stop here.</summary>
        private bool CheckPlayerHealth(YtPlayer player)
        {
            if (player.Failed && player.BrowserLost)
            {
                if (player.Running) return false; // let the old worker finish before starting a new one
                if (relaunches >= MaxRelaunches)
                {
                    relaunches = 0;
                    SetEnabled(false, Text.Reasons.PlayerKeptClosing);
                    return false;
                }
                relaunches++;
                Plugin.LogInfo("The player closed unexpectedly, reopening it (" + relaunches + "/" + MaxRelaunches + ").");
                ActivityLog.Write("player.restart", new ActivityFields { RestartAttempt = relaunches });
                requestedId = null;
                var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
                if (pl.IsValid) RequestPlaylist(pl, forceReload: true);
                SetTitle(string.Format(Text.Reconnecting, relaunches, MaxRelaunches));
                stableSince = -1f;
                return false;
            }
            if (player.Failed)
            {
                FallBackToGame(player.Status);
                return false;
            }
            if (player.Ready && player.Current.IsPlaying)
            {
                if (stableSince < 0f) stableSince = Time.unscaledTime;
                else if (relaunches > 0 && Time.unscaledTime - stableSince > StableResetSeconds) relaunches = 0;
            }
            if (!player.Loading && !player.SigningIn && (player.OpenProblem == YtPlayer.LoadProblem.NothingPlayable
                || (player.Ready && player.NothingPlayable)))
            {
                // The playlist is there but nothing in it plays: picking YT MUSIC again would not help, so the mod
                // turns off with the reason, like a playlist that is gone; the check at game start turns it back on
                // once something in it plays again.
                ActivityLog.Write("playlist.unplayable", new ActivityFields { PlaylistId = player.LoadedId });
                SetEnabled(false, Text.Reasons.NoPlayable);
                return false;
            }
            if (!player.Loading && !player.Ready && !player.SigningIn && player.OpenProblem == YtPlayer.LoadProblem.CookieConsent)
            {
                // YouTube's cookie question could not be answered: the game's music; tried again when picked.
                ActivityLog.Write("player.cookieConsentBlocked", new ActivityFields { PlaylistId = player.LoadedId });
                FallBackToGame(Text.CookieConsentBlocked, keepSource: true);
                return false;
            }
            if (!player.Loading && !player.Ready && !player.SigningIn && player.OpenProblem == YtPlayer.LoadProblem.NotLoaded)
            {
                SetEnabled(false, Text.Reasons.PlaylistUnavailable);
                return false;
            }
            if (player.DiagError != null)
            {
                SetEnabled(false, Text.Reasons.WithDetail(Text.Reasons.Diagnostics, player.DiagError));
                return false;
            }
            if (player.Offline && !player.SigningIn)
            {
                EnterOfflineFallback();
                return false;
            }
            return true;
        }

        // ---------- No internet: the game's music meanwhile, back to YouTube Music by itself ----------

        private bool offlinePaused;   // the game's music stands in, and YouTube Music comes back by itself
        private bool noConnection;    // known: YouTube Music cannot be reached (YT MUSIC greyed out meanwhile)
        private float nextConnectionCheck;
        private int connectionCheck;  // 0 idle, 1 asking, 2 answer: online, 3 answer: offline
        private bool switchingForOffline;
        private const float ConnectionCheckSeconds = 5f;

        /// <summary>YouTube Music cannot be reached: the club plays the game's music meanwhile.</summary>
        internal bool OfflinePaused => noConnection;

        private float offlineSince = -1f; // when the club fell back for want of a connection (for the activity log)

        /// <summary>...and YouTube Music comes back by itself with it (no game category picked meanwhile).</summary>
        internal bool OfflineWaiting => noConnection && offlinePaused;

        private void EnterOfflineFallback()
        {
            offlinePaused = true;
            if (!noConnection)
            {
                noConnection = true;
                nextConnectionCheck = Time.unscaledTime + ConnectionCheckSeconds;
            }
            if (offlineSince < 0f) offlineSince = Time.unscaledTime;
            ActivityLog.Write("connection.lost");
            switchingForOffline = true;
            try { FallBackToGame(Text.NoInternetReason, keepSource: true, message: Text.OfflineFallbackTitle); }
            finally { switchingForOffline = false; }
        }

        /// <summary>
        /// Every frame while there is no connection: asks every 5 s, without end (a quick, light question). Once it is
        /// back, YT MUSIC can be picked again, and if the club was waiting for it (no game category picked meanwhile),
        /// YouTube Music comes back by itself.
        /// </summary>
        private void FollowConnection()
        {
            if (!noConnection) return;
            int answer = Volatile.Read(ref connectionCheck);
            if (answer >= 2)
            {
                Volatile.Write(ref connectionCheck, 0);
                if (answer == 3) return;
                noConnection = false;
                bool returning = offlinePaused && panel != null && !ytMode;
                offlinePaused = false;
                Plugin.LogInfo("Connection is back: " + (returning ? "returning to YouTube Music." : "YT MUSIC can be picked again."));
                var back = new ActivityFields();
                if (offlineSince >= 0f) back.OfflineDuration = System.Math.Round(Time.unscaledTime - offlineSince, 1);
                offlineSince = -1f;
                ActivityLog.Write("connection.restored", back);
                if (returning) OnYtClicked();
                return;
            }
            if (answer == 1 || Time.unscaledTime < nextConnectionCheck) return;
            nextConnectionCheck = Time.unscaledTime + ConnectionCheckSeconds;
            Volatile.Write(ref connectionCheck, 1);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool online = false;
                try { online = Plugin.Player.CheckConnection(); } catch { }
                Volatile.Write(ref connectionCheck, online ? 2 : 3);
            });
        }

        private bool ytBlockedForOffline;

        /// <summary>
        /// While YouTube Music cannot be reached, YT MUSIC is greyed out and cannot be picked, like CUSTOM without
        /// music of one's own: picking it could only fail. It comes back as soon as the connection does.
        /// </summary>
        private void FollowOfflineYtButton()
        {
            if (ytButton == null || panel == null) return;
            bool block = noConnection && !ytMode;
            if (block && !ytButton.isBlocked) ytButton.BlockButton();
            else if (!block && ytBlockedForOffline && ytButton.isBlocked)
            {
                ytButton.ResetButton();
                if (ytMode) ytButton.SelectOn();
            }
            ytBlockedForOffline = block;
        }

        // ---------- Checking the saved playlist (game start, mod turned on) ----------

        private string validatingId;
        private string validateRetryId;
        private float validateRetryAt = -1f;
        private bool suppressValidation;

        internal void ValidateSavedPlaylist(string why)
        {
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value);
            if (!pl.IsValid || Win32.WebView2Version() == null) return;
            validatingId = pl.Id;
            Plugin.LogInfo("Checking the saved playlist (" + why + ").");
            Plugin.Player.Recheck(pl);
        }

        private void CheckValidation()
        {
            if (validateRetryId != null && Time.unscaledTime >= validateRetryAt)
            {
                string retry = validateRetryId;
                validateRetryId = null;
                bool stillRelevant = Plugin.Enabled.Value || Text.Reasons.AboutPlaylist(Plugin.DisabledReason.Value);
                if (Playlist.Parse(Plugin.PlaylistUrl.Value).Id == retry && stillRelevant) ValidateSavedPlaylist("retry");
            }
            if (validatingId == null) return;

            var result = Plugin.Player.GetProbe(validatingId, out string name);
            if (result == YtPlayer.ProbeResult.Checking || result == YtPlayer.ProbeResult.None) return;
            string id = validatingId;
            validatingId = null;
            if (Playlist.Parse(Plugin.PlaylistUrl.Value).Id != id) return; // the link changed meanwhile

            switch (result)
            {
                case YtPlayer.ProbeResult.Ok:
                    if (!string.IsNullOrEmpty(name)) Plugin.PlaylistName.Value = name;
                    string owner = Plugin.Player.GetProbeOwner(id);
                    if (!string.IsNullOrEmpty(owner)) Plugin.PlaylistOwner.Value = owner;
                    if (!Plugin.Enabled.Value && Text.Reasons.AboutPlaylist(Plugin.DisabledReason.Value))
                    {
                        Plugin.LogInfo("The saved playlist is available again (" + Plugin.DisabledReason.Value + ").");
                        suppressValidation = true;
                        SetEnabled(true, logReason: "playlist_available");
                        suppressValidation = false;
                    }
                    break;

                case YtPlayer.ProbeResult.Offline:
                case YtPlayer.ProbeResult.Error:
                    // Could not check (no internet...): try again later, change nothing.
                    validateRetryAt = Time.unscaledTime + 30f;
                    validateRetryId = id;
                    break;

                case YtPlayer.ProbeResult.NoPlayable:
                case YtPlayer.ProbeResult.NotFound:
                    bool gone = result == YtPlayer.ProbeResult.NotFound;
                    string reason = gone ? Text.Reasons.PlaylistUnavailable : Text.Reasons.NoPlayable;
                    if (Plugin.Enabled.Value || (Plugin.DisabledReason.Value != reason && Text.Reasons.AboutPlaylist(Plugin.DisabledReason.Value)))
                    {
                        // Off (or still off, with the reason as it is now).
                        ActivityLog.Write(gone ? "playlist.unavailable" : "playlist.unplayable", new ActivityFields { PlaylistId = id });
                        SetEnabled(false, reason);
                    }
                    else
                    {
                        // Still unavailable: close the player the check started.
                        ThreadPool.QueueUserWorkItem(_ => Plugin.Player.Shutdown());
                    }
                    break;
            }
        }

        // ---------- Defaults ----------

        /// <summary>The game's Options "Default" button: mod off, no playlist, signed out, log in its default folder.</summary>
        internal void ApplyDefaults()
        {
            if (Plugin.Enabled.Value) SetEnabled(false, logReason: "defaults");
            validatingId = null;
            Plugin.DisabledReason.Value = "";
            Plugin.PlaylistUrl.Value = "";
            Plugin.PlaylistName.Value = "";
            Plugin.PlaylistOwner.Value = "";
            Plugin.LastSource.Value = SourceGame;
            Plugin.SignedIn.Value = "no";
            ActivityLog.Close();
            ActivityLog.Enabled.Value = true;
            ActivityLog.Folder.Value = "";
            // Signing out = deleting the player's profile, once the player has closed (or at its next start).
            Plugin.WipeProfile.Value = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Plugin.Player.Shutdown();
                Plugin.Player.WipeProfileNow();
            });
            Plugin.LogInfo("YT Music options reset to defaults.");
        }
    }
}
