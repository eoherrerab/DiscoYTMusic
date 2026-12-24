using System;
using System.Globalization;

namespace DiscoYTMusic
{
    /// <summary>An event's own columns; the context columns are filled by <see cref="ActivityLog"/>.</summary>
    internal sealed class ActivityFields
    {
        public string StatusReason;
        public string TrackId, TrackTitle, TrackArtist, StartReason;
        public double? TrackDuration, TrackPosition, PauseDuration;
        /// <summary>The playlist the event is about, when it is not the saved one (e.g. a link being checked).</summary>
        public string PlaylistId;
        public double? BufferingDuration, AdDuration, OfflineDuration;
        public int? RestartAttempt;
        /// <summary>account.isSignedIn as the event itself says (sign-in, sign-out), ahead of the saved state.</summary>
        public bool? SignedIn;
        /// <summary>When it happened, if it is written later (a pick waits for its song to start).</summary>
        public DateTimeOffset? At;

        /// <summary>The song playing now (nothing during an ad).</summary>
        internal static ActivityFields Of(PlayerSnapshot snap)
        {
            var f = new ActivityFields();
            if (snap == null || !snap.Ready || snap.Ad) return f;
            f.TrackId = snap.VideoId;
            f.TrackTitle = NameCleanup.Clean(snap.Title);
            f.TrackArtist = NameCleanup.Clean(snap.Author);
            if (!snap.Live && snap.Duration > 0) f.TrackDuration = Math.Round(snap.Duration, 3);
            if (snap.Time >= 0) f.TrackPosition = Math.Round(snap.Time, 1);
            return f;
        }

        /// <summary>A song picked from the list (not playing yet).</summary>
        internal static ActivityFields Of(TrackInfo track)
        {
            var f = new ActivityFields
            {
                TrackId = track.VideoId,
                TrackTitle = NameCleanup.Clean(track.Title),
                TrackArtist = NameCleanup.Clean(track.Artist),
            };
            // "3:45" or "1:02:03" from the list
            if (!string.IsNullOrEmpty(track.Duration))
            {
                double seconds = 0;
                bool ok = true;
                foreach (string part in track.Duration.Split(':'))
                {
                    if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) { ok = false; break; }
                    seconds = seconds * 60 + n;
                }
                if (ok) f.TrackDuration = seconds;
            }
            return f;
        }
    }
}
