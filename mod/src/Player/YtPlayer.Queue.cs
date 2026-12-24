using System;
using System.Collections.Generic;

namespace DiscoYTMusic
{
    /// <summary>
    /// Keeps playback on the playlist: YouTube Music's own autoplay stays off, a song from anywhere else (its own
    /// continuation, a single song) is cut short, the playlist starts over when it ends (like the game's categories),
    /// and after a Refresh the play queue is renewed at the next song.
    /// </summary>
    internal sealed partial class YtPlayer
    {
        // After a Refresh the open play queue is outdated; it is reopened when the next song starts.
        private volatile bool queueStale;
        private string staleVideoId = "";

        private void RenewQueueIfStale(PlayerSnapshot snap)
        {
            if (!queueStale || !Ready || wanted == null || !snap.Ready || snap.Ad) return;
            if (string.IsNullOrEmpty(snap.VideoId) || snap.VideoId == staleVideoId) return;
            queueStale = false;
            bool shuffled = snap.Shuffle;
            log("Renewing the play queue at " + snap.VideoId + (shuffled ? " (shuffled)" : "") + ".");
            LoadPlaylist(wanted, snap.VideoId);
            if (shuffled && Ready) page.Evaluate(PlayerScripts.ShuffleJs);
        }

        private volatile bool checkCurrentAfterRefresh;

        /// <summary>
        /// After a Refresh, the current song is normally left to finish (the new play queue starts at the next one).
        /// Not if it was taken out of the playlist (or can no longer play): then it is cut short and the playlist
        /// goes on from its first playable song, with the new queue. Decided once the whole song list is read.
        /// </summary>
        private bool DropRemovedSong(PlayerSnapshot snap, List<TrackInfo> tracks)
        {
            if (!checkCurrentAfterRefresh || TracksListId != wanted.Id || FetchingTracks || tracks.Count == 0 || string.IsNullOrEmpty(snap.VideoId)) return false;
            var current = tracks.Find(t => t.VideoId == snap.VideoId);
            if (current != null && current.Playable) { checkCurrentAfterRefresh = false; return false; }
            if (HasMoreTracks) { RequestMoreTracks(); return false; } // maybe further down: read on first
            checkCurrentAfterRefresh = false;
            var first = tracks.Find(t => t.Playable && !string.IsNullOrEmpty(t.VideoId));
            if (first == null) return false; // nothing left that plays: handled as such (NothingPlayable)
            log("\"" + snap.Title + "\" " + (current == null ? "is no longer in the playlist" : "can no longer be played")
                + " (refreshed): going on from the first playable song, " + first.VideoId + ".");
            bool shuffled = snap.Shuffle;
            queueStale = false; // opening it now renews the queue
            YtAudio.FlushForTrackChange();
            autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
            LoadPlaylist(wanted, first.VideoId);
            if (shuffled && Ready) page.Evaluate(PlayerScripts.ShuffleJs);
            return true;
        }

        private string checkedVideoId;
        private const int MaxStartOvers = 3;
        private int startOverStreak;        // starts over without a song playing since
        private bool startOverGivenUp;
        private string autoplayResult;     // last result of AutoplayOffJs on the open playlist
        private DateTime nextAutoplayCheck;

        /// <summary>
        /// Keeps YouTube Music's own "Autoplay" off, so the playlist ends where it ends (then <see cref="KeepInPlaylist"/>
        /// starts it over, like the game's categories). Checked once the queue shows, and now and then afterwards.
        /// </summary>
        private string repeatResult;
        private DateTime nextRepeatCheck;

        /// <summary>
        /// Keeps YouTube Music's Repeat on "all", so the playlist goes round by itself (see
        /// <see cref="PlayerScripts.RepeatAllJs"/>). If that cannot be done, the mod starts it over itself.
        /// </summary>
        private void KeepRepeatAll()
        {
            if (!Ready || DateTime.UtcNow < nextRepeatCheck) return;
            string result = page.Evaluate(PlayerScripts.RepeatAllJs) ?? "unknown";
            string state = result.Split('|')[0];
            nextRepeatCheck = DateTime.UtcNow.AddSeconds(state == "clicked" ? 1 : state == "all" ? 30 : 10);
            if (state == repeatResult && state != "clicked") return;
            repeatResult = state;
            if (state == "all") log("YouTube Music's repeat is on \"all\": the playlist goes round by itself.");
            else if (state != "clicked") log("YouTube Music's repeat could not be set (" + result + "); the mod starts the playlist over itself.");
        }

        private void KeepAutoplayOff()
        {
            KeepRepeatAll();
            if (!Ready || DateTime.UtcNow < nextAutoplayCheck) return;
            string result = page.Evaluate(PlayerScripts.AutoplayOffJs) ?? "missing";
            string[] parts = result.Split(new[] { '|' }, 3);
            string state = parts[0];
            nextAutoplayCheck = DateTime.UtcNow.AddSeconds(state == "missing" ? 5 : 60);
            if (state == autoplayResult) return;
            autoplayResult = state;
            string found = parts.Length == 3 ? " (found by " + parts[1] + ": " + parts[2] + ")" : "";
            if (state == "turned-off") log("YouTube Music's autoplay turned off, so the playlist ends where it ends" + found + ".");
            else if (state == "off") log("YouTube Music's autoplay is off" + found + ".");
            else if (state == "missing") log("YouTube Music's autoplay switch not found yet (songs it adds are still caught).");
            else log("YouTube Music's autoplay check: " + result);
        }

        /// <summary>
        /// When the playlist ends, YouTube Music goes on with songs of its own choosing (autoplay). The game's categories
        /// start over instead, and so does the mod: a song played from another list (the page's address), or not in
        /// the playlist (once its whole list is known), fades out and the playlist opens again at its first song (shuffled again if shuffle is on).
        /// </summary>
        private void KeepInPlaylist(PlayerSnapshot snap)
        {
            if (!Ready || wanted == null || !snap.Ready || snap.Ad) return;
            if (snap.State == 1)
            {
                startOverStreak = 0; // a song plays: starting over works
                lastSkipTo = null;   // and whatever got it unstuck worked: a later stop is a new one
            }
            var tracks = Tracks;
            if (SkipUnplayable(snap, tracks)) return;
            if (DropRemovedSong(snap, tracks)) return;
            if (string.IsNullOrEmpty(snap.VideoId)) return;
            if (snap.State == 0 && tracks.Count > 0 && TracksListId == wanted.Id)
            {
                OnEnded(snap, tracks);
                return;
            }
            if (snap.VideoId == checkedVideoId) return;

            // The page's address says which list the song is played from: the playlist itself
            // (watch?v=...&list=OLAK5uy_...) or, once YouTube Music goes on by itself, a radio of its own making
            // (list=RDAMPL...). Exact, immediate and independent of how much of the song list is read.
            // No list at all (watch?v=... alone) means a single song, outside the playlist, even if the same song is
            // in it.
            string urlVideo = QueryParam(snap.Url, "v"), urlList = QueryParam(snap.Url, "list");
            if (urlVideo == snap.VideoId)
            {
                checkedVideoId = snap.VideoId;
                if (urlList == wanted.Id) return;
                StartOver(snap, tracks, "\"" + snap.Title + "\" is not played from the playlist ("
                    + (string.IsNullOrEmpty(urlList) ? "a single song" : "list " + urlList) + ")", cutCurrent: true);
                return;
            }
            if (urlVideo != null) return; // the address is not updated yet: next time

            // The address cannot be read (not a song page): compare with the song list instead.
            if (TracksListId != wanted.Id || tracks.Count == 0) return; // the list is not known yet
            foreach (var t in tracks)
            {
                // By its id only: two different songs can share a title.
                if (t.VideoId == snap.VideoId)
                {
                    checkedVideoId = snap.VideoId;
                    return;
                }
            }
            if (HasMoreTracks)
            {
                RequestMoreTracks(); // maybe further down the list: look again once more songs are read
                return;
            }
            checkedVideoId = snap.VideoId;
            StartOver(snap, tracks, "\"" + snap.Title + "\" is not in the playlist (YouTube Music's autoplay after its last song)", cutCurrent: true);
        }

        /// <summary>Value of a query parameter of a URL (null if absent).</summary>
        private static string QueryParam(string url, string name)
        {
            if (string.IsNullOrEmpty(url)) return null;
            int q = url.IndexOf('?');
            if (q < 0) return null;
            foreach (string pair in url.Substring(q + 1).Split('&', '#'))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0 && pair.Substring(0, eq) == name) return Uri.UnescapeDataString(pair.Substring(eq + 1));
            }
            return null;
        }

        /// <summary>
        /// Playback stopped at the end of a song (YouTube Music's autoplay is off). Normally the playlist is over and
        /// starts again. With a very long playlist the page loads its queue in parts and could stop before the real
        /// end: then it goes on with the next song of the playlist instead (the song list is read further if needed).
        /// </summary>
        private void OnEnded(PlayerSnapshot snap, List<TrackInfo> tracks)
        {
            if (snap.Shuffle)
            {
                StartOver(snap, tracks, "the playlist ended", cutCurrent: false);
                return;
            }
            int index = tracks.FindIndex(t => t.VideoId == snap.VideoId);
            string next = null;
            for (int i = index + 1; index >= 0 && i < tracks.Count; i++)
                if (tracks[i].Playable && !string.IsNullOrEmpty(tracks[i].VideoId)) { next = tracks[i].VideoId; break; }
            if (next == null && HasMoreTracks)
            {
                RequestMoreTracks(); // the rest of the list is not read yet: decide once it is
                return;
            }
            if (next == null)
            {
                StartOver(snap, tracks, "the playlist ended", cutCurrent: false);
                return;
            }
            log("Playback stopped before the end of the playlist (the page's queue ran out): playing the next song, " + next + ".");
            autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
            if (page.Evaluate(string.Format(PlayerScripts.PlayTrackJs, Json.Quote(next))) != "ok")
                LoadPlaylist(wanted, next); // opens the playlist at that song: its queue goes on from there
        }

        private const double StuckSeconds = 10;
        private const double RetrySkipSeconds = 10;
        private string lastSkipTo;
        private const string ResumeMarker = "(play)";
        private int skipTrackChanges;
        private DateTime lastSkipAt;
        private const double EmptyCuedSeconds = 1; // two readings in a row (the state is read 4 times a second after a command)
        private DateTime stuckSince = DateTime.MaxValue;
        private DateTime unstartedNudged = DateTime.MinValue;
        private const double UnstartedPlaySeconds = 2;

        /// <summary>
        /// A song that cannot play (greyed out in the song list) is not waited on: if the page lands on one, or sits
        /// without starting for <see cref="StuckSeconds"/> (an error instead of a song), the next playable song of
        /// the playlist is played. True if it acted.
        /// </summary>
        private bool SkipUnplayable(PlayerSnapshot snap, List<TrackInfo> tracks)
        {
            // -1: no song started. 5 with no song: the page gave up on moving on (e.g. "next" when every song after
            // the current one is greyed out; with autoplay off it does not wrap around by itself).
            // (Its id can still be the last song's: the title is what is empty.)
            bool emptyCued = snap.State == 5 && (string.IsNullOrEmpty(snap.Title) || string.IsNullOrEmpty(snap.VideoId));
            // Only while the song is meant to play: not held at its start during the loading screen, not paused.
            if ((snap.State != -1 && !emptyCued) || !YtAudio.Wanted) stuckSince = DateTime.MaxValue;
            else if (stuckSince == DateTime.MaxValue) stuckSince = DateTime.UtcNow;
            if (snap.State != -1) unstartedNudged = DateTime.MinValue;
            if (TracksListId != wanted.Id || tracks.Count == 0 || NothingPlayable || !YtAudio.Wanted) return false;

            // A song opened but left unstarted (-1 with its title shown: e.g. after opening the playlist at a song
            // further down a long list): it only needs "play". Pressed once; skipping stays for if that does not help.
            if (snap.State == -1 && !string.IsNullOrEmpty(snap.Title) && unstartedNudged != stuckSince
                && (DateTime.UtcNow - stuckSince).TotalSeconds >= UnstartedPlaySeconds)
            {
                unstartedNudged = stuckSince;
                log("\"" + snap.Title + "\" was opened but not started: playing it.");
                page.Evaluate(PlayerScripts.PlayJs);
                return true;
            }

            int index = string.IsNullOrEmpty(snap.VideoId) ? -1 : tracks.FindIndex(t => t.VideoId == snap.VideoId);
            bool greyed = (index >= 0 && !tracks[index].Playable && !emptyCued) || (snap.Live && snap.State != -1);
            bool stuck = (DateTime.UtcNow - stuckSince).TotalSeconds >= (emptyCued ? EmptyCuedSeconds : StuckSeconds);
            if (!greyed && !stuck) return false;
            // Without internet nothing can load: skipping or reopening would only fail (slowly). The connection
            // handling takes over instead (the game's music until it is back).
            // (The connection is only asked about for a song that did not start: asking takes a moment, and a page
            // that simply stopped at the end of the queue or landed on a greyed-out song is not a connection matter.)
            if (Offline || Recovering || (!greyed && !emptyCued && !IsOnline()))
            {
                stuckSince = DateTime.MaxValue;
                return false;
            }

            // From the song that cannot play, or else the last one that did.
            if (index < 0 && checkedVideoId != null) index = tracks.FindIndex(t => t.VideoId == checkedVideoId);
            // The next playable song after it, going round to the start; the same song only if it is the only one.
            string next = null;
            for (int i = 1; i <= tracks.Count && next == null; i++)
            {
                var t = tracks[(Math.Max(index, -1) + i + tracks.Count) % tracks.Count];
                if (t.Playable && !string.IsNullOrEmpty(t.VideoId)) next = t.VideoId;
            }
            if (next == null) return false;
            stuckSince = DateTime.MaxValue;
            try { log("Page when stuck: " + page.Evaluate(PlayerScripts.QueueInfoJs)); } catch { }

            // "Next" pressed on the last song: YouTube Music (repeat on "all") goes round to the first one, but leaves it
            // waiting for "play" (it only plays on by itself when a song ends). So: just play. Only if that does not
            // help, the usual ways below.
            // A "next" pressed since the last try is a new stop, not that try failing.
            if (skipTrackChanges != YtAudio.TrackChanges) lastSkipTo = null;
            skipTrackChanges = YtAudio.TrackChanges;
            if (emptyCued && !(lastSkipTo == ResumeMarker && (DateTime.UtcNow - lastSkipAt).TotalSeconds < RetrySkipSeconds))
            {
                lastSkipTo = ResumeMarker;
                lastSkipAt = DateTime.UtcNow;
                log("The player stopped after going round the playlist: playing on.");
                autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
                page.Evaluate(PlayerScripts.PlayJs);
                return true;
            }
            // Tried that already a moment ago and the page is still stuck: open the playlist at that song instead.
            // Also straight away if it is the song the page still has (clicking it in the queue does nothing).
            bool again = next == snap.VideoId || (next == lastSkipTo && (DateTime.UtcNow - lastSkipAt).TotalSeconds < RetrySkipSeconds);
            lastSkipTo = next;
            lastSkipAt = DateTime.UtcNow;
            log((snap.Live ? "\"" + snap.Title + "\" is a live stream (it never ends)"
                    : greyed ? "\"" + snap.Title + "\" cannot be played"
                    : emptyCued ? "The player stopped with no song to go on to"
                    : "The player did not start a song for " + StuckSeconds + " s")
                + ": playing the next playable song, " + next + (again ? " (opening the playlist at it)" : "") + ".");
            autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
            if (again || page.Evaluate(string.Format(PlayerScripts.PlayTrackJs, Json.Quote(next))) != "ok")
                LoadPlaylist(wanted, next);
            return true;
        }

        /// <summary>
        /// Plays the playlist again from its first song (shuffled again if shuffle is on). The page's queue still holds
        /// the whole playlist, so it is just a click on its first song: no reloading, no "Loading" on the widget. The
        /// playlist is opened again only if that song is not in the queue.
        /// </summary>
        /// <param name="cutCurrent">Fade out what is playing (a song that is not in the playlist). Not after the
        /// last song ended: the end of it is still on its way to the speakers.</param>
        private void StartOver(PlayerSnapshot snap, List<TrackInfo> tracks, string why, bool cutCurrent)
        {
            // Never a loop: not without a song that can play, nor again and again without any song playing between.
            string first = null;
            foreach (var t in tracks)
                if (t.Playable && !string.IsNullOrEmpty(t.VideoId)) { first = t.VideoId; break; }
            if (first == null || startOverStreak >= MaxStartOvers)
            {
                if (!startOverGivenUp)
                    log(why + ": not starting the playlist over (" + (first == null ? "none of its songs can be played" : "it keeps stopping without playing") + ").");
                startOverGivenUp = true;
                return;
            }
            startOverStreak++;
            startOverGivenUp = false;
            bool shuffled = snap.Shuffle;
            log(why + ": starting the playlist over" + (shuffled ? " (shuffled)" : "") + ".");
            if (cutCurrent) YtAudio.FlushForTrackChange();
            autoResumeUntil = DateTime.UtcNow.AddSeconds(10);
            string result = first != null ? page.Evaluate(string.Format(PlayerScripts.PlayTrackJs, Json.Quote(first))) : "missing";
            if (result != "ok")
            {
                log("First song not in the page's queue: opening the playlist again.");
                LoadPlaylist(wanted, first); // at that song: the same playlist, so its song list is kept
            }
            if (shuffled && Ready) page.Evaluate(PlayerScripts.ShuffleJs);
        }
    }
}
