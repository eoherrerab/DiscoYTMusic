using System.Collections.Generic;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// Greys out the playback controls that have nothing to act on, in YouTube Music mode:
    /// <list type="bullet">
    /// <item>No song open (the playlist opening or reopening at a picked song, no connection, coming back after it):
    /// play / pause, next, previous and shuffle. A click there would wait and act once the playlist is open (a "next"
    /// would skip its first song).</item>
    /// <item>A song open but waiting ("Buffering...", opened but not started, an advertisement): play / pause only.
    /// Next, previous and the songs stay the way out of a song that does not load.</item>
    /// </list>
    /// The volume, the categories and the song list always stay available.
    /// </summary>
    internal sealed partial class Controller
    {
        private static readonly string[] PlayOnly = { "playPauseButton" };
        private static readonly string[] AllPlayback = { "playPauseButton", "nextTrackButton", "previousTrackButton", "shuffleButton" };

        private readonly List<GreyedGraphic> playGreyed = new List<GreyedGraphic>();
        private readonly Dictionary<string, GameObject> playCovers = new Dictionary<string, GameObject>();
        private MusicPanel playCoverFor;
        private string[] playLockedControls; // null: none
        private float unstartedSince = -1f;
        private const float UnstartedLockAfter = 0.5f; // the usual short -1 between songs does not flicker the button

        private bool playLocked => playLockedControls != null;

        /// <summary>Every frame.</summary>
        private void FollowBuffering()
        {
            var player = Plugin.Player;
            var now = player.Current;
            bool unstarted = now != null && now.State == -1 && !string.IsNullOrEmpty(now.Title) && YtAudio.Wanted;
            if (!unstarted) unstartedSince = -1f;
            else if (unstartedSince < 0f) unstartedSince = Time.unscaledTime;
            bool ad = now != null && now.Ready && now.Ad && YtAudio.Wanted;
            // Stopped with no song after "next" when nothing else plays: about to start again (see SkipUnplayable).
            bool emptyCued = now != null && now.State == 5 && string.IsNullOrEmpty(now.Title) && YtAudio.Wanted;
            bool nothingOpen = player.Loading || !player.Ready;
            bool waiting = buffering || ad || emptyCued
                // Straight on from another lock it stays locked (no white blink in between); otherwise only after a
                // moment, so the usual short -1 between songs does not flicker the button.
                || (unstarted && (playLocked || Time.unscaledTime - unstartedSince >= UnstartedLockAfter));
            bool active = panel != null && ytMode && !controlsLocked;
            SetPlayLocked(!active ? null : nothingOpen ? AllPlayback : waiting ? PlayOnly : null);
        }

        private void SetPlayLocked(string[] controls)
        {
            if (controls == playLockedControls && playCoverFor == panel) return;
            playLockedControls = controls;
            // Repainted by the game while grey (e.g. shuffle turned on as the playlist opened): give back the new look.
            Regrey(playGreyed);
            Ungrey(playGreyed);
            if (playCoverFor != panel)
            {
                playCovers.Clear();
                playCoverFor = panel;
            }
            foreach (var cover in playCovers.Values)
                if (cover != null) cover.SetActive(false);
            if (panel == null || controls == null) return;
            foreach (string name in controls)
            {
                var button = MusicPanelAccess.Get<Component>(panel, name);
                if (button == null) continue;
                if (!playCovers.TryGetValue(name, out var cover) || cover == null)
                    playCovers[name] = cover = CreateCover(button.transform, sibling: true);
                FitCover(cover);
                cover.SetActive(true);
                Grey(button, playGreyed);
            }
        }
    }
}
