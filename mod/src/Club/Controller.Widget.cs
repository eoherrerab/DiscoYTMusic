using System;
using TMPro;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>The music widget: two-line title, play/pause and shuffle buttons.</summary>
    internal sealed partial class Controller
    {
        private TextMeshProUGUI title;
        private float titleAlpha = 1f;
        private TMP_FontAsset widgetFont; // font of the game's widget texts, followed when the language changes
        private Marquee nowPlaying;
        private SelectedButtonController playButton;
        private ToggleButtonController shuffleButton;

        private string lastText, lastArtist;

        // Cleaned song title and artist, cached (cleaning runs regular expressions; the widget syncs every frame).
        private string rawTitle, cleanTitle, rawAuthor, cleanAuthor;
        private bool? lastPlayingVisual;

        // After a click, show the expected state for a moment instead of waiting for the next poll.
        private bool optimisticPlaying;
        private float optimisticUntil;
        private float shuffleGraceUntil;

        /// <summary>When to put the game's song name back after showing why YouTube Music stopped.</summary>
        private float restoreGameTitleAt = -1f;

        /// <summary>Widget title. In YouTube Music mode: song on top, artist below (each scrolls if too long).</summary>
        private void SetTitle(string text, string artist = "")
        {
            if (title == null || string.IsNullOrEmpty(text)) return;
            if (text == lastText && artist == lastArtist) return;
            lastText = text;
            lastArtist = artist;
            title.text = string.IsNullOrEmpty(artist) ? text : text + " - " + artist;
            if (ytMode && nowPlaying != null) nowPlaying.Set(text, artist);
        }

        private void RestoreGameTitleWhenDue()
        {
            if (restoreGameTitleAt <= 0f || Time.unscaledTime < restoreGameTitleAt) return;
            restoreGameTitleAt = -1f;
            if (panel == null || ytMode) return;
            try
            {
                if (panel.TrackList != null && panel.TrackList.Count > 0)
                    MusicPanelAccess.Call(panel, "UpdateTrackName");
                lastText = lastArtist = null;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not restore the song name: " + e.Message);
            }
        }

        private void SyncWidget()
        {
            var player = Plugin.Player;
            var snap = player.Current;
            bool songShown = player.Ready && snap.Ready && !string.IsNullOrEmpty(snap.Title);

            if (controlsLocked)
            {
                SetTitle(Text.SwitchingAudioDevice); // alone: no artist below it
            }
            else if (player.SigningIn)
            {
                SetTitle(Text.SigningIn);
            }
            else if (player.Offline && !songShown)
            {
                SetTitle(Text.NoInternet, Text.Retrying);
            }
            else if (player.Ready && snap.Ready)
            {
                if (snap.Ad) SetTitle(snap.Display);
                else if (!string.IsNullOrEmpty(snap.Title)) // empty between songs: keep the previous title
                {
                    if (!ReferenceEquals(rawTitle, snap.Title)) cleanTitle = NameCleanup.Clean(rawTitle = snap.Title);
                    if (!ReferenceEquals(rawAuthor, snap.Author)) cleanAuthor = NameCleanup.Clean(rawAuthor = snap.Author);
                    string second = player.Offline ? Text.NoInternet : YtAudio.OutputFailing ? Text.AudioDeviceUnavailable
                        : buffering ? Text.Buffering : cleanAuthor;
                    SetTitle(cleanTitle, second);
                }
            }
            else if (player.Loading && player.Reopening != null)
            {
                // The same playlist opened again at a song (to get past a stuck page): it is that song coming up,
                // not YouTube Music loading.
                var track = player.Reopening;
                SetTitle(NameCleanup.Clean(track.Title), Text.Buffering);
            }
            else if (player.Loading || !player.Running)
            {
                SetTitle(Text.Loading);
            }

            ApplyPlayVisual();
            if (buildRoutine == null) UpdateHighlight(player.Ready ? snap.VideoId : null);

            if (player.Ready && snap.Ready && shuffleButton != null && Time.unscaledTime > shuffleGraceUntil && shuffleButton.isSelected != snap.Shuffle)
                shuffleButton.Toggle();
        }

        internal void ApplyPlayVisual()
        {
            if (playButton == null) return;
            // While waiting for the club to show, it is "about to play": no paused-then-playing flicker.
            bool playing = waitingForClub || pausedForDevice || ResumingAfterDevice
                || (Time.unscaledTime < optimisticUntil ? optimisticPlaying : Plugin.Player.Ready && Plugin.Player.Current.IsPlaying);
            // The page plays (resumed some other way) while the sound is held: let it through.
            // (By the page's own state: the widget also shows "playing" while the mod holds the song for a device change.)
            if (Plugin.Player.Ready && Plugin.Player.Current.IsPlaying && !waitingForClub && !pausedForDevice && !ResumingAfterDevice
                && Time.unscaledTime >= optimisticUntil && YtAudio.Holding) YtAudio.Release();
            if (lastPlayingVisual == playing) return;
            lastPlayingVisual = playing;
            if (playing)
            {
                playButton.SelectOn();
                playButton.GetButton().enabled = true;
            }
            else
            {
                playButton.SelectOff();
            }
        }

        internal void OnTogglePressed()
        {
            pausedForDevice = false; // the user decides now
            if (!Plugin.Player.Ready) return;
            optimisticPlaying = !Plugin.Player.Current.IsPlaying;
            optimisticUntil = Time.unscaledTime + 2f;
            if (optimisticPlaying) YtAudio.ReleaseWhenSoundArrives(); else YtAudio.Hold(); // the sound answers at once
            Plugin.Player.Enqueue(CmdType.Toggle);
        }

        internal void OnShufflePressed()
        {
            shuffleGraceUntil = Time.unscaledTime + 3f;
            Plugin.Player.Enqueue(CmdType.Shuffle);
        }

        internal void OnNightMode(bool night)
        {
            RegreyAfterGameRecolor(); // greyed (device change, buffering): stay grey, return in the new colour
            // The song list header turns yellow at night and cyan by day (the game swaps its material).
            if (listHeaderMarquee != null && listHeader != null) listHeaderMarquee.SetMaterial(listHeader.fontSharedMaterial);
            if (songTime != null && title != null) songTime.fontSharedMaterial = title.fontSharedMaterial;
            if (ytButton == null) return;
            try
            {
                ytButton.ChangeColor(night);
                ytButton.ChangeTextColor(night);
            }
            catch { }
        }
    }
}
