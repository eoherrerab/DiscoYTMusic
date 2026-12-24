namespace DiscoYTMusic
{
    /// <summary>What the YouTube Music page reported on the last poll.</summary>
    internal sealed class PlayerSnapshot
    {
        /// <summary>How many times this page's "Are you still there?" pause dialog was answered.</summary>
        public int YouThere;

        /// <summary>The page has a working player (<c>#movie_player</c>).</summary>
        public bool Ready;

        /// <summary>YouTube player state: -1 unstarted, 0 ended, 1 playing, 2 paused, 3 buffering, 5 cued.</summary>
        public int State = -1;

        public string Title = "";
        public string Author = "";
        public string VideoId = "";
        public int Volume = -1;
        public bool Shuffle;
        public bool? LoggedIn;
        public bool Ad;
        public bool Muted;
        public string Url = "";

        public bool IsPlaying => State == 1 || State == 3;

        /// <summary>Position in the song and its length, in seconds (0 if unknown, e.g. a live stream's length).</summary>
        public double Time;
        public double Duration;

        /// <summary>A live stream (never ends): skipped like a song that cannot play.</summary>
        public bool Live;

        /// <summary>
        /// When this was read (<see cref="System.Diagnostics.Stopwatch"/> timestamp): the position moves on from there
        /// while playing.
        /// </summary>
        public long ReadAt;

        /// <summary>"Title - Artist" for logs and the single-line title.</summary>
        public string Display => Ad ? Text.Advertisement : NameCleanup.Display(Title, Author);
    }

    /// <summary>One row of the playlist's song list.</summary>
    internal sealed class TrackInfo
    {
        public string Title;
        public string Artist;
        public string Duration;
        public string VideoId;

        /// <summary>False when YouTube Music greys the song out (not available in the user's region, removed...).</summary>
        public bool Playable;
    }

    internal enum CmdType
    {
        Load,
        Next,
        Previous,
        Toggle,
        Play,
        Pause,
        Shuffle,
        Volume,
        PlayTrack,
        SignOut,
        CheckAccount,
        Probe,
        SignIn,
        Refresh,
        PrepareStart
    }

    /// <summary>A request queued for the player's worker thread.</summary>
    internal struct Cmd
    {
        public CmdType Type;

        /// <summary>Numeric argument (volume; 1 = "rewind" for Pause; 1 = "switch account" for SignIn).</summary>
        public int Value;

        /// <summary>Text argument (video id for PlayTrack).</summary>
        public string Text;

        public PlaylistRef Playlist;
    }

    /// <summary>A browser tab in the player process, driven through the Chrome DevTools Protocol.</summary>
    internal interface IPage
    {
        object Send(string method, string paramsJson = "{}", int timeoutMs = 10000);

        string Evaluate(string expression, bool awaitPromise = false, int timeoutMs = 10000);
    }
}
