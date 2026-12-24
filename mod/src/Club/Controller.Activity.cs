using System;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>Feeds the CSV activity log from what the player reports and what the user does; detects buffering.</summary>
    internal sealed partial class Controller
    {
        private const float BufferingThreshold = 1.5f; // shorter waits (normal at the start of a song) are not reported

        private string seenVideoId = "";
        private int seenOpenCount;
        /// <summary>Songs picked from the list, written once they start (with the player's own title and artist).</summary>
        private readonly System.Collections.Generic.List<ActivityFields> pendingSelects = new System.Collections.Generic.List<ActivityFields>();
        private const float SelectWaitSeconds = 10f;
        private int seenState = -1;
        private bool seenAd;
        private bool buffering;
        private float bufferingSince = -1f;

        /// <summary>Why the next song starts (next / previous / selected); "auto" if nothing was asked.</summary>
        private string pendingReason;
        private float pendingReasonUntil;

        private void ExpectTrackChange(string reason)
        {
            pendingReason = reason;
            pendingReasonUntil = Time.unscaledTime + 15f;
        }

        private float adSince = -1f;
        private float pausedSince = -1f;
        /// <summary>A pause by YouTube itself (right after a song opens): kept out of the log, with its resume.</summary>
        private ActivityFields youTubePause;
        private bool pauseLogged;    // a track.pause is written and waits for its track.resume
        private double seenTime;     // where the song was at the last look (to see it go back to its start)
        private const double RestartFromSeconds = 3, RestartToSeconds = 1.5;

        private static void LogSong(string evt, PlayerSnapshot snap) => ActivityLog.Write(evt, ActivityFields.Of(snap));

        private void TrackActivity()
        {
            var player = Plugin.Player;
            // A pick that never started (blocked, failed...) is written as the list shows it.
            if (pendingSelects.Count > 0 && (DateTimeOffset.Now - pendingSelects[0].At.Value).TotalSeconds > SelectWaitSeconds)
                WritePendingSelects(null);
            int opened = player.OpenCount;
            if (player.Ready && player.LoadedId.Length > 0 && opened != seenOpenCount)
            {
                // Every opening, the same playlist again too (e.g. after signing in): its first song starts anew.
                seenOpenCount = opened;
                seenVideoId = "";
                if (pendingReason == null || Time.unscaledTime >= pendingReasonUntil) ExpectTrackChange("open");
                ActivityLog.Write("playlist.open", new ActivityFields { PlaylistId = player.LoadedId });
            }
            var snap = player.Current;
            if (!player.Ready || !snap.Ready) return;

            if (snap.Ad != seenAd)
            {
                seenAd = snap.Ad;
                if (snap.Ad)
                {
                    adSince = Time.unscaledTime;
                    ActivityLog.Write("ad.start");
                }
                else
                {
                    var f = new ActivityFields();
                    if (adSince >= 0f) f.AdDuration = Math.Round(Time.unscaledTime - adSince, 1);
                    adSince = -1f;
                    ActivityLog.Write("ad.end", f);
                }
            }
            if (snap.Ad)
            {
                EndBuffering(snap);
                seenState = snap.State;
                return;
            }

            // A song starts: a new one, or the same one back at its start because it was asked for (Previous after
            // its first seconds, or picked again in the list).
            bool asked = pendingReason != null && Time.unscaledTime < pendingReasonUntil;
            bool restarted = snap.VideoId == seenVideoId && asked && (pendingReason == "previous" || pendingReason == "selected")
                && seenTime > RestartFromSeconds && snap.Time >= 0 && snap.Time < RestartToSeconds;
            if (snap.VideoId.Length > 0 && !string.IsNullOrEmpty(snap.Title) && (snap.VideoId != seenVideoId || restarted))
            {
                EndBuffering(snap);
                seenVideoId = snap.VideoId;
                string reason = asked ? pendingReason : "auto";
                pendingReason = null;
                pausedSince = -1f;
                pauseLogged = false;
                youTubePause = null;
                var start = ActivityFields.Of(snap);
                start.StartReason = reason;
                WritePendingSelects(start);
                ActivityLog.Write("track.start", start);
                if (snap.State == 2 && player.ResumesYouTubePauses)
                {
                    // Opened paused by YouTube: the player resumes it; not the user's.
                    pausedSince = Time.unscaledTime;
                    youTubePause = ActivityFields.Of(snap);
                    youTubePause.At = DateTimeOffset.Now;
                }
                seenState = snap.State;
                seenTime = snap.Time;
                return;
            }

            if (snap.VideoId == seenVideoId && !pausedForDevice && Time.unscaledTime >= deviceResumeUntil)
            {
                if (snap.State == 2 && seenState != 2 && !pauseLogged && youTubePause == null)
                {
                    pausedSince = Time.unscaledTime;
                    if (player.ResumesYouTubePauses)
                    {
                        youTubePause = ActivityFields.Of(snap);
                        youTubePause.At = DateTimeOffset.Now;
                    }
                    else
                    {
                        LogSong("track.pause", snap);
                        pauseLogged = true;
                    }
                }
                else if (snap.State == 1 && youTubePause != null)
                {
                    youTubePause = null; // resumed by the player: neither is the user's
                    pausedSince = -1f;
                }
                else if (snap.State == 1 && pauseLogged)
                {
                    // Playing again after a logged pause, straight away or through a moment of loading.
                    var resume = ActivityFields.Of(snap);
                    if (pausedSince >= 0f) resume.PauseDuration = Math.Round(Time.unscaledTime - pausedSince, 1);
                    pausedSince = -1f;
                    pauseLogged = false;
                    ActivityLog.Write("track.resume", resume);
                }
            }
            seenState = snap.State;
            if (snap.Time >= 0) seenTime = snap.Time;
            if (youTubePause != null && !player.ResumesYouTubePauses)
            {
                // Still paused once the player stopped resuming: a real pause after all, written with its own time.
                ActivityLog.Write("track.pause", youTubePause);
                youTubePause = null;
                pauseLogged = true;
            }

            if (snap.State == 3)
            {
                if (bufferingSince < 0f)
                {
                    bufferingSince = Time.unscaledTime;
                }
                else if (!buffering && Time.unscaledTime - bufferingSince > BufferingThreshold)
                {
                    buffering = true;
                    LogSong("buffering.start", snap);
                    Plugin.LogInfo("Buffering (waiting for YouTube Music).");
                }
            }
            else
            {
                EndBuffering(snap);
            }
        }

        private void EndBuffering(PlayerSnapshot snap)
        {
            if (buffering)
            {
                float seconds = Time.unscaledTime - bufferingSince;
                var end = ActivityFields.Of(snap);
                end.BufferingDuration = Math.Round(seconds, 1);
                ActivityLog.Write("buffering.end", end);
                Plugin.LogInfo("Buffering ended after " + seconds.ToString("0.0") + " s.");
            }
            buffering = false;
            bufferingSince = -1f;
        }

        /// <summary>A widget button was pressed: logged with the song it affects.</summary>
        internal void OnUserAction(string evt)
        {
            if (evt == "playback.next") ExpectTrackChange("next");
            else if (evt == "playback.previous") ExpectTrackChange("previous");
            LogSong(evt, Plugin.Player.Current); // no song during an ad
        }

        internal void OnTrackSelected(TrackInfo track)
        {
            ExpectTrackChange("selected");
            var f = ActivityFields.Of(track);
            f.At = DateTimeOffset.Now;
            pendingSelects.Add(f);
        }

        /// <summary>
        /// Writes the picks waiting for their song: with the player's title, artist and length when
        /// <paramref name="started"/> is that song (how it shows while playing), else as the list shows them.
        /// </summary>
        internal void WritePendingSelects(ActivityFields started)
        {
            foreach (var pick in pendingSelects)
            {
                if (started != null && started.TrackId == pick.TrackId)
                {
                    pick.TrackTitle = started.TrackTitle;
                    pick.TrackArtist = started.TrackArtist;
                    if (started.TrackDuration.HasValue) pick.TrackDuration = started.TrackDuration;
                }
                ActivityLog.Write("track.select", pick);
            }
            pendingSelects.Clear();
        }
    }
}
