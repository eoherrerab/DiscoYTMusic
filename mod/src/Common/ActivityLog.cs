using System;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiscoYTMusic
{
    /// <summary>
    /// CSV activity log of what YouTube Music does, one file per game session (named after when the session started).
    /// Each line is one event: its own columns (who, why, how long) plus the context it happened in (playlist,
    /// account, player, game). Columns are grouped by entity with dotted names (track.title, playlist.id...); empty
    /// when they do not apply or are not known. Booleans are true/false, dates ISO 8601 with the offset, durations
    /// and positions in seconds with a decimal point. The file is opened for each line and closed again, so it can be
    /// moved, opened or deleted while the game runs; a deleted file (or folder) is made again with its header.
    /// </summary>
    internal static class ActivityLog
    {
        private static readonly string[] Columns =
        {
            "_id", "timestamp", "eventType",
            "session.id",
            "mod.version", "mod.statusReason",
            "track.id", "track.title", "track.artist", "track.duration", "track.position", "track.startReason",
            "track.pauseDuration",
            "playlist.id", "playlist.type", "playlist.title", "playlist.author", "playlist.lastCheck",
            "playlist.isAvailable", "playlist.isPlayable",
            "buffering.duration",
            "ad.duration",
            "connection.offlineDuration",
            "player.webViewVersion", "player.ytMusicVersion", "player.restartAttempt",
            "audioDevice.name",
            "account.isSignedIn", "account.lastCheck",
            "game.version", "game.scene",
            "log.folder",
        };

        private const int MaxPending = 2000; // lines kept while the file cannot be written (e.g. open in Excel)
        private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffzzz";

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> Folder;

        private static readonly object Gate = new object();
        private static readonly string SessionId = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        private static readonly string SessionName = "DiscoYTMusic-activity-" + SessionId + ".csv";
        private static readonly StringBuilder pending = new StringBuilder();
        private static int pendingLines;
        private static bool warned;
        private static string gameVersion = "";
        private static volatile string scene = "";

        /// <summary>%AppData%\DiscoYTMusic\Logs</summary>
        internal static string DefaultFolder => Path.Combine(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DiscoYTMusic"), "Logs");

        internal static string CurrentFolder => FolderOrDefault(Folder.Value);

        internal static string FolderOrDefault(string folder) => string.IsNullOrEmpty(folder) ? DefaultFolder : folder;

        internal static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("ActivityLog", "Enabled", true,
                "Write a CSV log of what YouTube Music played, paused, buffered, etc.");
            Folder = config.Bind("ActivityLog", "Folder", "",
                "Folder for the CSV files. Empty = %AppData%\\DiscoYTMusic\\Logs. Editable from Options > YT Music.");
            // Read here, on the game's thread (Unity's API is not for other threads).
            gameVersion = Application.version;
            scene = SceneManager.GetActiveScene().name;
            SceneManager.activeSceneChanged += (from, to) => scene = to.name;
        }

        /// <summary>Records one event. Never throws: a failing log must not affect playback.</summary>
        internal static void Write(string eventType, ActivityFields fields = null)
        {
            if (Enabled == null || !Enabled.Value) return;
            try
            {
                var f = fields ?? new ActivityFields();
                var now = f.At ?? DateTimeOffset.Now;
                string playlistId = f.PlaylistId ?? ConfiguredPlaylistId();
                bool? available = null, playable = null;
                if (playlistId.Length > 0)
                {
                    switch (Plugin.Player.GetProbe(playlistId, out _))
                    {
                        case YtPlayer.ProbeResult.Ok: available = true; playable = true; break;
                        case YtPlayer.ProbeResult.NoPlayable: available = true; playable = false; break;
                        case YtPlayer.ProbeResult.NotFound: available = false; break;
                    }
                }
                string signedIn = Plugin.SignedIn.Value;

                var values = new[]
                {
                    Guid.NewGuid().ToString(),
                    now.ToString(TimeFormat, CultureInfo.InvariantCulture),
                    eventType,
                    SessionId,
                    Plugin.Version,
                    f.StatusReason,
                    f.TrackId,
                    f.TrackTitle,
                    f.TrackArtist,
                    Number(f.TrackDuration),
                    Number(f.TrackPosition),
                    f.StartReason,
                    Number(f.PauseDuration),
                    playlistId,
                    playlistId.Length == 0 ? "" : playlistId.StartsWith("OLAK5uy_") ? "album" : "playlist",
                    PlaylistTitle(playlistId),
                    PlaylistAuthor(playlistId),
                    PlaylistLastCheck(playlistId),
                    Bool(available),
                    Bool(playable),
                    Number(f.BufferingDuration),
                    Number(f.AdDuration),
                    Number(f.OfflineDuration),
                    Plugin.Player.RuntimeVersion,
                    Plugin.Player.PageVersion,
                    f.RestartAttempt.HasValue ? f.RestartAttempt.Value.ToString(CultureInfo.InvariantCulture) : "",
                    DefaultAudioDevice.Name,
                    f.SignedIn.HasValue ? Bool(f.SignedIn) : signedIn == "yes" ? "true" : signedIn == "no" ? "false" : "",
                    IsoTime(Plugin.SignedInCheckedAt.Value),
                    gameVersion,
                    scene,
                    CurrentFolder,
                };
                var line = new StringBuilder(400);
                for (int i = 0; i < values.Length; i++)
                {
                    if (i > 0) line.Append(',');
                    Field(line, values[i]);
                }
                line.Append("\r\n");

                lock (Gate)
                {
                    if (pendingLines < MaxPending)
                    {
                        pending.Append(line);
                        pendingLines++;
                    }
                    Flush();
                }
            }
            catch (Exception e)
            {
                WarnOnce(e);
            }
        }

        private static string ConfiguredPlaylistId()
        {
            var pl = Playlist.Parse(Plugin.PlaylistUrl.Value ?? "");
            return pl.IsValid ? pl.Id : "";
        }

        private static string PlaylistTitle(string id)
        {
            if (id.Length == 0) return "";
            if (id == ConfiguredPlaylistId()) return Plugin.PlaylistName.Value;
            Plugin.Player.GetProbe(id, out string name);
            return name;
        }

        private static string PlaylistAuthor(string id)
        {
            if (id.Length == 0) return "";
            return id == ConfiguredPlaylistId() ? Plugin.PlaylistOwner.Value : Plugin.Player.GetProbeOwner(id);
        }

        /// <summary>When Google last confirmed this playlist ("id|time" in the settings), or empty.</summary>
        private static string PlaylistLastCheck(string id)
        {
            string stored = Plugin.PlaylistCheckedAt.Value ?? "";
            int bar = stored.IndexOf('|');
            return id.Length > 0 && bar > 0 && stored.Substring(0, bar) == id ? IsoTime(stored.Substring(bar + 1)) : "";
        }

        /// <summary>A stored UTC time ("o" format) as local ISO 8601 with the offset, like the timestamps; else empty.</summary>
        private static string IsoTime(string stored) =>
            DateTimeOffset.TryParse(stored ?? "", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                ? at.ToLocalTime().ToString(TimeFormat, CultureInfo.InvariantCulture)
                : "";

        private static string Number(double? value) =>
            value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
                ? value.Value.ToString("0.###", CultureInfo.InvariantCulture)
                : "";

        private static string Bool(bool? value) => value.HasValue ? (value.Value ? "true" : "false") : "";

        /// <summary>Appends the waiting lines to this session's file, making it (and its folder) if missing.</summary>
        private static void Flush()
        {
            if (pendingLines == 0) return;
            try
            {
                string path = Path.Combine(CurrentFolder, SessionName);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    var text = new StringBuilder();
                    byte[] bom = new byte[0];
                    if (file.Length == 0)
                    {
                        // A new (or emptied) file starts with the header, after the BOM so Excel shows accents.
                        bom = new UTF8Encoding(true).GetPreamble();
                        for (int i = 0; i < Columns.Length; i++)
                        {
                            if (i > 0) text.Append(',');
                            Field(text, Columns[i]);
                        }
                        text.Append("\r\n");
                    }
                    text.Append(pending);
                    byte[] body = new UTF8Encoding(false).GetBytes(text.ToString());
                    file.Write(bom, 0, bom.Length);
                    file.Write(body, 0, body.Length);
                }
                pending.Length = 0;
                pendingLines = 0;
                warned = false;
            }
            catch (Exception e)
            {
                // Kept for the next line (up to MaxPending); playback is never affected.
                WarnOnce(e);
            }
        }

        private static void WarnOnce(Exception e)
        {
            if (!warned) Plugin.Log.LogWarning("Could not write the activity log (kept for the next try): " + e.Message);
            warned = true;
        }

        private static StringBuilder Field(StringBuilder sb, string value)
        {
            value = (value ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\"", "\"\"");
            return sb.Append('"').Append(value).Append('"');
        }

        /// <summary>A last try for waiting lines (game quitting). Files are never left open.</summary>
        internal static void Close()
        {
            lock (Gate) Flush();
        }
    }
}
