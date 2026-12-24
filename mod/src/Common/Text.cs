namespace DiscoYTMusic
{
    /// <summary>All user-facing text, in English. Translations: see Text.Localization.cs and the lang/*.lang files.</summary>
    internal static partial class Text
    {
        // ---------- Club: category, widget and song list ----------

        public static string CategoryButton => T("CategoryButton", "YT MUSIC");
        public static string Loading => T("Loading", "Loading YouTube Music...");
        public static string Buffering => T("Buffering", "Buffering...");
        public static string LoadingTracks => T("LoadingTracks", "Loading songs...");
        public static string NoPlaylistSet => T("NoPlaylistSet", "Set a playlist in Options > YT Music");
        public static string Advertisement => T("Advertisement", "Advertisement");
        public static string Reconnecting => T("Reconnecting", "Reconnecting to YouTube Music ({0}/{1})...");
        public static string SigningIn => T("SigningIn", "Sign in in the window that just opened. It closes by itself when you are done.");
        public static string NoInternet => T("NoInternet", "No internet connection");
        public static string Retrying => T("Retrying", "Retrying every 5 seconds...");
        public static string OfflineFallbackTitle => T("OfflineFallbackTitle", "No internet connection: playing the game's music");

        // ---------- Options: tab and rows ----------

        public static string OptionsTab => T("OptionsTab", "YT Music");
        public static string RowEnabled => T("RowEnabled", "Enabled");
        public static string On => T("On", "On");
        public static string Off => T("Off", "Off");
        public static string HeaderPlaylist => T("HeaderPlaylist", "Playlist / album");
        public static string RowLink => T("RowLink", "Link");
        public static string RowInfo => T("RowInfo", "Info");
        public static string NameLabel => T("NameLabel", "Name");
        public static string ArtistLabel => T("ArtistLabel", "Artist");
        public static string AuthorLabel => T("AuthorLabel", "Author");
        public static string LinkPlaceholder => T("LinkPlaceholder", "Paste a music.youtube.com playlist or album link");
        public static string RefreshButton => T("RefreshButton", "Refresh");
        public static string HeaderPlayer => T("HeaderPlayer", "Player");
        public static string RowWebView2 => T("RowWebView2", "Microsoft Edge WebView2 Runtime");
        public static string InstallButton => T("InstallButton", "Install");
        public static string HeaderAccount => T("HeaderAccount", "Account");
        public static string RowAccount => T("RowAccount", "YouTube Music account");
        public static string SignInButton => T("SignInButton", "Sign in");
        public static string SignOutButton => T("SignOutButton", "Sign out");
        public static string HeaderLog => T("HeaderLog", "Activity log");
        public static string RowLogEnabled => T("RowLogEnabled", "Save a log of what plays on YouTube Music (CSV)");
        public static string RowLogFolder => T("RowLogFolder", "Folder");
        public static string RowOutputDevice => T("RowOutputDevice", "Output device");
        public static string NoOutputDevice => T("NoOutputDevice", "None");
        public static string SwitchingAudioDevice => T("SwitchingAudioDevice", "Switching audio device...");
        public static string AudioDeviceUnavailable => T("AudioDeviceUnavailable", "Audio device unavailable");
        public static string TooltipSong => T("TooltipSong", "Song: {0}");
        public static string TooltipArtist => T("TooltipArtist", "Artist: {0}");
        public static string TooltipDuration => T("TooltipDuration", "Duration: {0}");
        public static string ChangeFolderButton => T("ChangeFolderButton", "Change");
        public static string DefaultFolderButton => T("DefaultFolderButton", "Default");
        public static string LogDefaultFolder => T("LogDefaultFolder", "{0} (default)");
        public static string PickFolderTitle => T("PickFolderTitle", "Folder for the YouTube Music activity log");

        // ---------- Options: link status ----------

        public static string BadgeValid => T("BadgeValid", "Valid");
        public static string BadgeInvalid => T("BadgeInvalid", "Not valid");
        public static string BadgeNoPlayable => T("BadgeNoPlayable", "No playable songs");
        public static string BadgeOffline => T("BadgeOffline", "No connection");
        public static string LastSuccessfulCheck => T("LastSuccessfulCheck", "(last successful check: {0})");
        public static string BadgeChecking => T("BadgeChecking", "Checking...");
        public static string NameUnknownYet => T("NameUnknownYet", "The name appears once the link is checked.");
        public static string PlaylistNotFound => T("PlaylistNotFound", "This playlist or album does not exist, or it is private.");
        public static string PlaylistNotFoundSignIn => T("PlaylistNotFoundSignIn", "This playlist or album does not exist, or it is private (sign in below if it is yours).");
        public static string CheckFailed => T("CheckFailed", "Could not check the link right now. Make sure the player below works.");
        public static string NoInternetCheck => T("NoInternetCheck", "No internet connection. The link could not be checked.");
        public static string Refreshed => T("Refreshed", "Refreshed: the list now matches the playlist (added and removed songs). Playback catches up from the next song.");
        public static string CheckedOk => T("CheckedOk", "Checked: the playlist is available.");
        public static string SavedLoadsLater => T("SavedLoadsLater", "Saved. It will load when you pick YT MUSIC in your club's song list.");

        // ---------- Options: other states and messages ----------

        public static string WebView2Installed => T("WebView2Installed", "Installed");
        public static string WebView2InstalledNote => T("WebView2InstalledNote", "(version {0}, kept up to date by Windows)");
        public static string WebView2NotInstalled => T("WebView2NotInstalled", "Not installed");
        public static string WebView2NotInstalledNote => T("WebView2NotInstalledNote", "(required to play YouTube Music)");
        public static string InstallStarted => T("InstallStarted", "Installing WebView2... When it finishes, pick YT MUSIC again.");
        public static string InstallerMissing => T("InstallerMissing", "Opening the official WebView2 download page in your browser.");
        public static string AccountUnknown => T("AccountUnknown", "Not checked yet");
        public static string AccountChecking => T("AccountChecking", "Checking...");
        public static string AccountWaiting => T("AccountWaiting", "Waiting for you to sign in...");
        public static string AccountLastChecked => T("AccountLastChecked", "(last check: {0})");
        public static string AccountSignedIn => T("AccountSignedIn", "Signed in");
        public static string AccountSignedOut => T("AccountSignedOut", "Not signed in");
        public static string AccountSignedOutNote => T("AccountSignedOutNote", "(public playlists only, with ads)");
        public static string SignedOut => T("SignedOut", "Signed out.");
        public static string FolderNotWritable => T("FolderNotWritable", "Cannot write to that folder. Pick another one.");
        public static string ResetDone => T("ResetDone", "YT Music settings reset: turned off, no playlist, signed out.");
        public static string PausedOffline => T("PausedOffline", "No internet connection. The game's music plays until it is back.");
        public static string OfflineBackAvailable => T("OfflineBackAvailable", "No internet connection. YT MUSIC can be picked again once it is back.");

        // ---------- Link validation ----------

        public static string UrlEmpty => T("UrlEmpty", "Paste a YouTube Music playlist or album link.");
        public static string UrlNotALink => T("UrlNotALink", "That does not look like a link.");
        public static string UrlNotYouTube => T("UrlNotYouTube", "Only YouTube / YouTube Music links are supported.");
        public static string UrlIsSong => T("UrlIsSong", "That is a single song, not a playlist. Use a playlist or album link.");
        public static string UrlNoPlaylist => T("UrlNoPlaylist", "That link does not point to a playlist or album.");
        public static string UrlIsMix => T("UrlIsMix", "Automatic mixes are not supported yet. Use a playlist or album.");
        public static string UrlUnsupportedList => T("UrlUnsupportedList", "This kind of list is not supported yet. Use a playlist or album.");

        // ---------- Why the mod stopped or turned itself off ----------

        public static string TurnedOff => T("TurnedOff", "turned off");
        public static string NoInternetReason => T("NoInternetReason", "no internet connection");
        public static string StartFailed => T("StartFailed", "YouTube Music failed to start: {0}");
        public static string LostConnection => T("LostConnection", "Lost connection to the player: {0}");
        public static string DiagOptional => T("DiagOptional", "YouTube Music changed: {0} not available. The rest works.");
        public static string FellBack => T("FellBack", "YouTube Music stopped: {0}");
        public static string CookieConsentBlocked => T("CookieConsentBlocked", "YouTube asked to accept or reject cookies and it could not be answered. Pick YT MUSIC to try again");
        public static string IncompatibleGame => T("IncompatibleGame", "Disco YT Music {0} is not compatible with this version of the game ({1}), probably after a game update.\nThe mod is off and the game works as usual. Check for a newer version of the mod.");
        public static string IncompatibleOk => T("IncompatibleOk", "OK");
        public static string StatePaused => T("StatePaused", "Paused");
        public static string ShortNoPlayable => T("ShortNoPlayable", "None of its songs can be played. Back on at game start if that changes.");
        public static string ShortUnavailable => T("ShortUnavailable", "The playlist is not available. Back on at game start if it returns.");
        public static string ShortKeptClosing => T("ShortKeptClosing", "The player closed several times. Turn it on to try again.");
        public static string ShortDiag => T("ShortDiag", "YouTube Music changed, missing: {0}. Look for a newer version of the mod.");
        public static string OffAuto => T("OffAuto", "Turned off by itself");
        public static string NoPlayableReason => T("NoPlayableReason", "None of the playlist's songs can be played (blocked in your region, removed or private).");
        public static string NoPlayableSongs => T("NoPlayableSongs", "None of its songs can be played");
        public static string PlaylistDidNotLoad => T("PlaylistDidNotLoad", "YouTube Music did not load the playlist. It may be private or no longer exist.");
        public static string PlaylistUnavailableReason => T("PlaylistUnavailableReason", "The playlist or album is not available (it may be private or no longer exist).");
        public static string BrowserKeptClosing => T("BrowserKeptClosing", "The YouTube Music player was closed several times in a row.");
        public static string DiagMissing => T("DiagMissing", "YouTube Music changed its page and the mod cannot control it (missing: {0}).");
        public static string WebView2Missing => T("WebView2Missing", "Microsoft Edge WebView2 Runtime is not installed (Options > YT Music > Install).");

        // ---------- Why the mod turned itself off (stored as a code, shown in the current language) ----------

        /// <summary>Reason codes saved in the config (so the reason shows in whatever language is active later).</summary>
        internal static class Reasons
        {
            public const string PlaylistUnavailable = "@PlaylistUnavailableReason";
            public const string PlayerKeptClosing = "@BrowserKeptClosing";
            public const string Diagnostics = "@DiagMissing";
            public const string NoPlayable = "@NoPlayableSongs";

            /// <summary>Turned off because of the playlist itself (gone, or nothing in it plays): it may come back.</summary>
            public static bool AboutPlaylist(string stored) => stored == PlaylistUnavailable || stored == NoPlayable;

            public static string WithDetail(string code, string detail) => code + "|" + detail;
        }

        /// <summary>
        /// One short line for Options (why, and what happens next) for a stored reason; the longer
        /// <see cref="Reason"/> is for the widget.
        /// </summary>
        public static string ReasonShort(string stored)
        {
            if (string.IsNullOrEmpty(stored) || stored[0] != '@') return Reason(stored);
            int bar = stored.IndexOf('|');
            string key = (bar < 0 ? stored : stored.Substring(0, bar)).Substring(1);
            string detail = bar < 0 ? "" : stored.Substring(bar + 1);
            switch (key)
            {
                case "PlaylistUnavailableReason": return ShortUnavailable;
                case "NoPlayableSongs": return ShortNoPlayable;
                case "BrowserKeptClosing": return ShortKeptClosing;
                case "DiagMissing": return string.Format(ShortDiag, detail);
                default: return Reason(stored);
            }
        }

        /// <summary>Text for a stored reason: a code (optionally "code|detail") or, from older versions, plain text.</summary>
        public static string Reason(string stored)
        {
            if (string.IsNullOrEmpty(stored) || stored[0] != '@') return stored ?? "";
            int bar = stored.IndexOf('|');
            string key = (bar < 0 ? stored : stored.Substring(0, bar)).Substring(1);
            string detail = bar < 0 ? "" : stored.Substring(bar + 1);
            string text;
            switch (key)
            {
                case "PlaylistUnavailableReason": text = PlaylistUnavailableReason; break;
                case "BrowserKeptClosing": text = BrowserKeptClosing; break;
                case "DiagMissing": text = DiagMissing; break;
                case "NoPlayableSongs": text = NoPlayableReason; break;
                default: return stored;
            }
            return text.Contains("{0}") ? string.Format(text, detail) : text;
        }
    }
}
