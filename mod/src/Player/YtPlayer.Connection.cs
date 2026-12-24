using System;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// No internet: noticed when playback stalls or a page cannot load, checked every 15 s, and recovered from when
    /// the connection is back. Lacking a connection never counts as "the playlist is gone".
    /// </summary>
    internal sealed partial class YtPlayer
    {
        private const double RetrySeconds = 5;
        private const double StallSeconds = 5;
        private const double RecoverSeconds = 5;

        /// <summary>Just back online: the connection handling reopens the song if it does not resume (see WatchConnection).</summary>
        private bool Recovering => reloadIfStuckAt != DateTime.MinValue;

        /// <summary>YouTube Music cannot be reached. Nothing is turned off meanwhile.</summary>
        public volatile bool Offline;

        private DateTime offlineRetryAt = DateTime.MinValue;
        private DateTime stallSince = DateTime.MinValue;
        private DateTime nextConnectionCheck = DateTime.MinValue;
        private DateTime reloadIfStuckAt = DateTime.MinValue;

        /// <summary>Checks the connection (from the player process) and updates <see cref="Offline"/>.</summary>
        /// <summary>Asks whether YouTube Music can be reached (from any thread; takes a moment without a connection).</summary>
        public bool CheckConnection() => IsOnline();

        private bool IsOnline()
        {
            HostProcess h = host;
            bool online = h == null || h.Ping();
            if (!online && !Offline) logWarn("No connection to YouTube Music.");
            Offline = !online;
            return online;
        }

        /// <summary>Waits, checking every 15 s, until the connection is back (true) or <paramref name="keepGoing"/> says stop.</summary>
        private bool WaitForConnection(Func<bool> keepGoing)
        {
            while (!stopRequested && keepGoing())
            {
                if (IsOnline()) return true;
                for (int i = 0; i < RetrySeconds * 2 && !stopRequested && keepGoing(); i++) Thread.Sleep(500);
            }
            return false;
        }

        /// <summary>
        /// Runs on every poll. Reopens a playlist that could not open for lack of connection; notices playback stuck
        /// for 10 s and checks the connection; once it is back, gives playback 12 s to resume (the game sends Play when
        /// it returns to YouTube Music) and otherwise reopens the playlist at the current song.
        /// </summary>
        private void WatchConnection(PlayerSnapshot snap)
        {
            DateTime now = DateTime.UtcNow;
            if (SigningIn || stopRequested) return;

            // A playlist that could not open while offline.
            if (!Ready && !Loading && wanted != null && OpenProblem == LoadProblem.NoInternet)
            {
                if (now < offlineRetryAt) return;
                offlineRetryAt = now.AddSeconds(RetrySeconds);
                if (IsOnline())
                {
                    log("Connection is back; opening the playlist.");
                    Status = "";
                    LoadPlaylist(wanted);
                }
                return;
            }

            // Offline: check every 15 s whatever the player shows (stuck, paused, in error or not open).
            if (Offline)
            {
                if (now < nextConnectionCheck) return;
                nextConnectionCheck = now.AddSeconds(RetrySeconds);
                if (IsOnline())
                {
                    log("Connection is back.");
                    stallSince = DateTime.MinValue;
                    // A song cut off while offline rarely starts again by itself: a short moment for the game's
                    // Play, then the playlist reopens at that song (not the next one).
                    reloadIfStuckAt = now.AddSeconds(RecoverSeconds);
                }
                return;
            }

            if (!Ready || !snap.Ready || snap.Ad)
            {
                stallSince = DateTime.MinValue;
                return;
            }
            bool stuck = snap.State == 3 || snap.State == -1 || snap.State == 0; // buffering, unstarted, ended
            if (!stuck)
            {
                stallSince = DateTime.MinValue;
                reloadIfStuckAt = DateTime.MinValue;
                return;
            }
            if (reloadIfStuckAt != DateTime.MinValue && now >= reloadIfStuckAt && wanted != null)
            {
                reloadIfStuckAt = DateTime.MinValue;
                log("Playback did not recover; reopening the playlist at the current song.");
                LoadPlaylist(wanted, string.IsNullOrEmpty(snap.VideoId) ? null : snap.VideoId);
                return;
            }
            if (stallSince == DateTime.MinValue)
            {
                stallSince = now;
                return;
            }
            if ((now - stallSince).TotalSeconds < StallSeconds || now < nextConnectionCheck) return;
            nextConnectionCheck = now.AddSeconds(RetrySeconds);
            IsOnline(); // sets Offline: the game plays its own music until the connection is back
        }
    }
}
