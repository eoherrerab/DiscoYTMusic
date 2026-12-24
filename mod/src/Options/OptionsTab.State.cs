using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>What the user changed (pending until Save), the Enabled switch, Save and Default, and shared helpers.</summary>
    internal sealed partial class OptionsTab
    {
        private bool pendingEnabled;
        private bool pendingLogOn;
        private string pendingLogFolder = "";

        private float nextRefresh;
        private float lastEdit;
        private string transientStatus; // a message shown for a few seconds in the Info row
        private float transientUntil;
        private bool saveEnabledByUs;
        private string runtimeVersion;
        private float nextRuntimeCheck;
        private string signInButtonText;
        private bool showsSignedIn;
        private string refreshingId;

        private bool EnabledChanged => pendingEnabled != Plugin.Enabled.Value;

        private bool LinkChanged => linkInput.text.Trim() != Plugin.PlaylistUrl.Value.Trim();

        private bool LogChanged => pendingLogOn != ActivityLog.Enabled.Value || pendingLogFolder != ActivityLog.Folder.Value;

        /// <summary>The link in the field points to a playlist known to exist (checked, or open in the player).</summary>
        private bool LinkConfirmed
        {
            get
            {
                var pl = Playlist.Parse(linkInput.text);
                if (!pl.IsValid) return false;
                return Plugin.Player.GetProbe(pl.Id, out _) == YtPlayer.ProbeResult.Ok || Plugin.Player.LoadedId == pl.Id;
            }
        }

        /// <summary>
        /// Saving with the mod on needs a playlist known to exist: the link checked now (or open in the player). One
        /// exception: no internet to check it, but it is the saved link, checked before (the mod waits for the
        /// connection by itself).
        /// </summary>
        private bool EnableAllowed
        {
            get
            {
                if (!pendingEnabled || LinkConfirmed) return true;
                var pl = Playlist.Parse(linkInput.text);
                if (!pl.IsValid || LinkChanged || Plugin.PlaylistName.Value.Length == 0) return false;
                return Plugin.Player.GetProbe(pl.Id, out _) == YtPlayer.ProbeResult.Offline || Plugin.Player.Offline;
            }
        }

        private void LoadValues()
        {
            linkInput.SetTextWithoutNotify(Plugin.PlaylistUrl.Value);
            pendingEnabled = Plugin.Enabled.Value;
            RefreshEnabled();
            pendingLogOn = ActivityLog.Enabled.Value;
            pendingLogFolder = ActivityLog.Folder.Value;
            RefreshLog();
            runtimeVersion = Win32.WebView2Version();
            transientStatus = null;
            saveEnabledByUs = false;
            lastEdit = -10f;
            RefreshRuntime();
            RefreshStatus();
            RefreshAccount();
        }

        /// <summary>Shows a message in the Info row for a few seconds.</summary>
        private void Flash(string message)
        {
            transientStatus = message;
            transientUntil = Time.unscaledTime + 5f;
            RefreshStatus();
        }

        // ---------- Enabled ----------

        private void ToggleEnabled()
        {
            pendingEnabled = !pendingEnabled;
            RefreshEnabled();
            UpdateSaveButton();
        }

        private void RefreshEnabled()
        {
            enabledLabel.text = pendingEnabled ? Text.On : Text.Off;
            // Next to the switch, like the link's state: a few words in colour, and below, smaller, why and what
            // happens next (cut short with "..." if it does not fit: the whole of it shows under the cursor).
            string state = "", explanation = "";
            string stored = Plugin.DisabledReason.Value;
            var controller = Controller.Instance;
            if (!Plugin.Enabled.Value && stored.Length > 0)
            {
                state = Colored(Warning, Text.OffAuto);
                explanation = Text.ReasonShort(stored);
            }
            else if (Plugin.Enabled.Value && controller != null && controller.OfflinePaused)
            {
                state = Colored(Warning, Text.StatePaused);
                explanation = controller.OfflineWaiting ? Text.PausedOffline : Text.OfflineBackAvailable;
            }
            string warning = Plugin.Player.DiagWarning;
            if (Plugin.Enabled.Value && warning != null && state.Length == 0)
                state = Colored(Warning, string.Format(Text.DiagOptional, warning));
            if (explanation.Length > 0) state += SecondLine(explanation);
            if (stateText.text != state) stateText.text = state;
        }

        // ---------- Save / Default ----------

        /// <summary>The game blocks Save until one of its own settings changes: unblock it for ours, block it for an unconfirmed link.</summary>
        private void UpdateSaveButton()
        {
            if (!LinkChanged && !EnabledChanged && !LogChanged) return;
            bool ok = (!LinkChanged || LinkConfirmed) && EnableAllowed;
            if (ok && (!saveEnabledByUs || applyButton.isBlocked))
            {
                applyButton.ResetButton();
                saveEnabledByUs = true;
            }
            else if (!ok && !applyButton.isBlocked)
            {
                applyButton.BlockButton();
                saveEnabledByUs = false;
            }
        }

        private void Save()
        {
            if (!EnableAllowed) return; // the button is blocked then; this only guards against a stale click
            bool linkSaved = false;
            if (LinkChanged && LinkConfirmed)
            {
                var pl = Playlist.Parse(linkInput.text);
                Plugin.Player.GetProbe(pl.Id, out string probedName);
                Plugin.PlaylistUrl.Value = linkInput.text.Trim();
                Plugin.PlaylistName.Value = probedName ?? "";
                Plugin.PlaylistOwner.Value = Plugin.Player.GetProbeOwner(pl.Id) ?? "";
                linkSaved = true;
            }
            if (linkSaved)
            {
                Controller.Instance?.OnPlaylistChanged();
                if (!(Controller.Instance?.TakingOver ?? false)) Flash(Text.SavedLoadsLater);
            }
            if (EnabledChanged) Controller.Instance?.SetEnabled(pendingEnabled);
            if (LogChanged)
            {
                bool wasOn = ActivityLog.Enabled.Value;
                ActivityLog.Close();
                ActivityLog.Folder.Value = pendingLogFolder;
                ActivityLog.Enabled.Value = pendingLogOn;
                if (pendingLogOn) ActivityLog.Write(wasOn ? "log.folderChange" : "log.enable");
                Plugin.LogInfo("Activity log " + (pendingLogOn ? "on, folder " + ActivityLog.CurrentFolder : "off") + ".");
            }
            // A newly confirmed playlist lifts a "playlist not available" shutdown.
            if (linkSaved && !Plugin.Enabled.Value && Text.Reasons.AboutPlaylist(Plugin.DisabledReason.Value))
            {
                Controller.Instance?.SetEnabled(true, logReason: "playlist_changed");
                pendingEnabled = true;
            }
            if (linkSaved) Plugin.LogInfo("Options saved: playlist=" + Plugin.PlaylistUrl.Value);
            RefreshStatus();
        }

        /// <summary>The game's Default button (it applies at once, so this does too).</summary>
        private void ResetToDefaults()
        {
            Controller.Instance?.ApplyDefaults();
            LoadValues();
            Flash(Text.ResetDone);
        }

        // ---------- Shared helpers ----------

        /// <summary>The text in that color (as it is without one, or when empty).</summary>
        private static string Colored(string color, string text) =>
            color == null || string.IsNullOrEmpty(text) ? text : "<color=" + color + ">" + text + "</color>";

        /// <summary>YouTube Music cannot be reached right now (known to the player or the club).</summary>
        private static bool NoConnectionNow()
        {
            var controller = Controller.Instance;
            return Plugin.Player.Offline || (controller != null && controller.OfflinePaused);
        }

        /// <summary>"(last check: ...)" as its own smaller line: "Last check: ..." (no brackets, capital first).</summary>
        private static string SecondLine(string text) => "\n<size=80%>" + Colored(Faint, Plain(text)) + "</size>";

        /// <summary>"(last check: ...)" as text on its own: "Last check: ..." (no brackets, capital first).</summary>
        private static string Plain(string text)
        {
            text = text.Trim().TrimStart('(', '（').TrimEnd(')', '）').Trim();
            return text.Length > 0 ? char.ToUpper(text[0]) + text.Substring(1) : text;
        }
    }
}
