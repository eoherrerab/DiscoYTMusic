using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// BepInEx entry point: settings, the YouTube Music player, the in-game controller and the Harmony patches.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.discosim.ytmusic";
        public const string Name = "Disco YT Music";
        public const string Version = "1.0.1";

        internal static ManualLogSource Log;

        // General
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> DisabledReason;
        internal static ConfigEntry<string> PlaylistUrl;
        internal static ConfigEntry<string> PlaylistName;
        internal static ConfigEntry<string> PlaylistOwner;
        internal static ConfigEntry<string> LastSource;

        // Player
        internal static ConfigEntry<string> SignedIn;
        internal static ConfigEntry<string> SignedInCheckedAt;
        internal static ConfigEntry<string> PlaylistCheckedAt;

        // Internal
        internal static ConfigEntry<bool> WipeProfile;

        /// <summary>BepInEx/DiscoYTMusic: the player program and its browser profile.</summary>
        internal static string DataDir;

        internal static YtPlayer Player;

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind("General", "Enabled", false,
                "Adds a YT MUSIC category to the in-game song list.");
            DisabledReason = Config.Bind("General", "DisabledReason", "",
                "Why the mod turned itself off (set automatically; cleared when you turn it back on).");
            PlaylistUrl = Config.Bind("General", "PlaylistUrl", "",
                "YouTube Music playlist or album link (list=PL... or list=OLAK5uy_...). Editable from Options > YT Music.");
            PlaylistName = Config.Bind("General", "PlaylistName", "",
                "Name of the saved playlist/album, remembered for the Options tab (set automatically).");
            PlaylistOwner = Config.Bind("General", "PlaylistOwner", "",
                "Who the saved playlist/album is credited to (set automatically).");
            LastSource = Config.Bind("General", "LastSource", "game",
                "Music source picked last time: 'game' or 'youtube'. Restored when entering the club.");
            SignedIn = Config.Bind("Player", "SignedIn", "unknown",
                "Last known YouTube Music sign-in state of the mod's player (set automatically).");
            SignedInCheckedAt = Config.Bind("Player", "SignedInCheckedAt", "",
                "When the sign-in state was last read from YouTube Music with a connection (set automatically).");
            PlaylistCheckedAt = Config.Bind("General", "PlaylistCheckedAt", "",
                "Which playlist/album Google last confirmed as available, and when: id|time (set automatically).");
            WipeProfile = Config.Bind("Internal", "WipeProfile", false,
                "Set automatically: the player profile (sign-in) is deleted before the player next starts.");
            ActivityLog.Bind(Config);

            DataDir = Path.Combine(Paths.BepInExRootPath, "DiscoYTMusic");
            Directory.CreateDirectory(DataDir);

            Log.LogInfo("Game version " + Application.version + " (Unity " + Application.unityVersion + ").");

            // A game update may have changed what the mod hooks into: then it stays off as a whole, game untouched.
            var missing = Compatibility.FindMissing();
            if (missing.Count > 0)
            {
                Log.LogError(Name + " " + Version + " is not compatible with game version " + Application.version
                    + " and stays off. Missing in the game: " + string.Join(", ", missing.ToArray()) + ".");
                IncompatibleNotice.Show();
                return;
            }

            Player = new YtPlayer(DataDir, LogInfo, LogWarning);

            var host = new GameObject("DiscoYTMusic");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<Controller>();

            RepairSavedMusicVolume();
            var harmony = new Harmony(Guid);
            try
            {
                harmony.PatchAll(typeof(Patches));
            }
            catch (Exception e)
            {
                // Should not happen after the check above; if it does, undo every hook rather than run half-hooked.
                Log.LogError(Name + " " + Version + " could not hook into the game and stays off: " + e);
                try { harmony.UnpatchSelf(); } catch { }
                Destroy(host);
                Player = null;
                IncompatibleNotice.Show();
                return;
            }
            Log.LogInfo(Name + " " + Version + " loaded.");
        }

        /// <summary>
        /// Versions before 0.4.9 muted the game's music through the mixer, and the game's Sound options saved that as
        /// the user's music volume (0.0001). Undo it once.
        /// </summary>
        private void RepairSavedMusicVolume()
        {
            var done = Config.Bind("Internal", "MusicVolumeRepaired", false, "Set automatically.");
            if (done.Value) return;
            if (PlayerPrefs.GetFloat("MusicVolume", 1f) <= 0.00011f)
            {
                PlayerPrefs.SetFloat("MusicVolume", 1f);
                PlayerPrefs.Save();
                Log.LogWarning("Restored the game's music volume to 100% (an earlier version of this mod had saved it as 0).");
            }
            done.Value = true;
        }

        internal static void LogInfo(string message) => Log.LogInfo(DateTime.Now.ToString("HH:mm:ss ") + message);

        internal static void LogWarning(string message) => Log.LogWarning(DateTime.Now.ToString("HH:mm:ss ") + message);
    }
}
