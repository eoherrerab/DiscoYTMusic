using System;
using System.Text.RegularExpressions;

namespace DiscoYTMusic
{
    /// <summary>What a YouTube / YouTube Music link points to (only playlists and albums can be played).</summary>
    internal enum PlaylistKind
    {
        Invalid,
        UserPlaylist,  // list=PL...
        Album,         // list=OLAK5uy_...
        Mix,           // list=RD... (automatic, endless: not supported)
        SingleSong,
    }

    /// <summary>A playlist or album identified from a link. The mod only ever opens music.youtube.com URLs built from the id.</summary>
    internal sealed class PlaylistRef
    {
        public PlaylistKind Kind;
        public string Id;

        /// <summary>Why the link cannot be used (when it is not valid).</summary>
        public string Error;

        public bool IsValid => Kind == PlaylistKind.UserPlaylist || Kind == PlaylistKind.Album;

        public string PageUrl => "https://music.youtube.com/playlist?list=" + Uri.EscapeDataString(Id);

        public string WatchUrl => "https://music.youtube.com/watch?list=" + Uri.EscapeDataString(Id);
    }

    /// <summary>Validates YouTube / YouTube Music links. Only playlists and albums are accepted.</summary>
    internal static class Playlist
    {
        private static readonly Regex ListParam = new Regex(@"[?&]list=([A-Za-z0-9_\-]+)", RegexOptions.Compiled);
        private static readonly Regex BrowseVl = new Regex(@"/browse/VL([A-Za-z0-9_\-]+)", RegexOptions.Compiled);

        public static PlaylistRef Parse(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0) return Fail(Text.UrlEmpty);
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return Fail(Text.UrlNotALink);

            // Exact host match, so "youtube.com.example.com" or "example.com/?u=youtube.com" are rejected.
            string host = uri.Host.ToLowerInvariant();
            if (host.StartsWith("www.")) host = host.Substring(4);
            if (host != "music.youtube.com" && host != "youtube.com" && host != "m.youtube.com" && host != "youtu.be")
                return Fail(Text.UrlNotYouTube);

            string id = null;
            var list = ListParam.Match(uri.Query);
            if (list.Success)
            {
                id = list.Groups[1].Value;
            }
            else
            {
                var browse = BrowseVl.Match(uri.AbsolutePath);
                if (browse.Success) id = browse.Groups[1].Value;
            }

            if (id == null)
            {
                bool isSong = uri.AbsolutePath.StartsWith("/watch") || host == "youtu.be" || uri.AbsolutePath.StartsWith("/shorts");
                return new PlaylistRef
                {
                    Kind = isSong ? PlaylistKind.SingleSong : PlaylistKind.Invalid,
                    Error = isSong ? Text.UrlIsSong : Text.UrlNoPlaylist,
                };
            }
            if (id.StartsWith("OLAK5uy_")) return new PlaylistRef { Kind = PlaylistKind.Album, Id = id };
            if (id.StartsWith("PL")) return new PlaylistRef { Kind = PlaylistKind.UserPlaylist, Id = id };
            if (id.StartsWith("RD")) return new PlaylistRef { Kind = PlaylistKind.Mix, Id = id, Error = Text.UrlIsMix };
            return new PlaylistRef { Kind = PlaylistKind.Invalid, Id = id, Error = Text.UrlUnsupportedList };
        }

        private static PlaylistRef Fail(string error) => new PlaylistRef { Kind = PlaylistKind.Invalid, Error = error };
    }

    /// <summary>The title/artist clean-up Pear Desktop applies (src/providers/song-info.ts).</summary>
    internal static class NameCleanup
    {
        private static readonly Regex[] Suffixes =
        {
            new Regex(@"\s*(- topic)$", RegexOptions.IgnoreCase),
            new Regex(@"\s*vevo$", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[]official(.*?)[)|\]]", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[]((lyrics?|visualizer|audio)\s*(video)?)[)|\]]", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[](performance video)[)|\]]", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[](clip official)[)|\]]", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[](video version)[)|\]]", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[](HD|HQ)\s*?(?:audio)?[)|\]]$", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[](live)[)|\]]$", RegexOptions.IgnoreCase),
            new Regex(@"\s*[(|\[]4K\s*?(?:upgrade)?[)|\]]$", RegexOptions.IgnoreCase),
        };

        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            foreach (var suffix in Suffixes) name = suffix.Replace(name, "", 1);
            return name.Trim();
        }

        /// <summary>"Title - Channel" (literal rule: no guessing which part is the artist).</summary>
        public static string Display(string title, string channel)
        {
            title = Clean(title);
            channel = Clean(channel);
            if (string.IsNullOrEmpty(title)) return "";
            return string.IsNullOrEmpty(channel) ? title : title + " - " + channel;
        }
    }
}
