using System;
using System.Diagnostics;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>
    /// The song's position and length ("1:23 / 5:47") on a line of its own under the title and artist. The widget
    /// grows by that line: the game's right column lays its panels out one under another, so the ones below move down
    /// (at night the events table, which takes the room left over, simply gets that much shorter).
    /// </summary>
    internal sealed partial class Controller
    {
        private const float TimeRowHeight = 16f;

        private TextMeshProUGUI songTime;
        private string shownSongTime;
        private double heardPosition = -1; // last position heard (YouTube Music), kept while the sound is stopped
        private string heardVideoId;
        private int heardTrackChanges;

        /// <summary>
        /// Makes room for the time line: the widget, its list button and both of its columns grow; the line goes
        /// between the title and the buttons, and the volume bar moves down with the buttons. Left as it is if the
        /// widget is not built the way this expects.
        /// </summary>
        private void AddSongTimeRow(MusicPanel p)
        {
            songTime = null;
            shownSongTime = null;
            var root = p.transform as RectTransform;
            var main = p.transform.Find("MusicPanel/Main Panel");
            var listButton = main != null ? main.Find("MusicListButton") as RectTransform : null;
            var middle = main != null ? main.Find("MiddlePanel") as RectTransform : null;
            var header = middle != null ? middle.Find("Medium Header") as RectTransform : null;
            var right = main != null ? main.Find("RightPanel") as RectTransform : null;
            var slider = right != null ? right.Find("Slider") as RectTransform : null;
            var icon = right != null ? right.Find("Icon (2)") as RectTransform : null;
            var middleLayout = middle != null ? middle.GetComponent<VerticalLayoutGroup>() : null;
            if (root == null || listButton == null || header == null || right == null || slider == null || icon == null || middleLayout == null)
            {
                Plugin.Log.LogWarning("Song time: the music widget is not laid out as expected; not shown.");
                return;
            }

            float grow = TimeRowHeight + middleLayout.spacing;
            Grow(root, grow);
            Grow(listButton, grow);
            Grow(middle, grow);
            Grow(right, grow);
            slider.anchoredPosition -= new Vector2(0f, grow);     // stays level with the buttons
            icon.anchoredPosition += new Vector2(0f, grow / 2f);  // centred on the right column: stays at the top
            // The song list hangs from the widget's centre: keep it where it was.
            if (p.songListPanel != null && p.songListPanel.transform.parent == root)
                ((RectTransform)p.songListPanel.transform).anchoredPosition += new Vector2(0f, grow / 2f);

            var row = new GameObject("YT Song Time", typeof(RectTransform)) { layer = middle.gameObject.layer };
            var rowRect = (RectTransform)row.transform;
            rowRect.SetParent(middle, false);
            rowRect.sizeDelta = new Vector2(header.sizeDelta.x, TimeRowHeight);
            var element = row.AddComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = TimeRowHeight;
            rowRect.SetSiblingIndex(header.GetSiblingIndex() + 1);

            songTime = row.AddComponent<TextMeshProUGUI>();
            songTime.font = title.font;
            songTime.fontSharedMaterial = title.fontSharedMaterial;
            float size = nowPlaying != null ? nowPlaying.PairSize : Mathf.Clamp(title.fontSize, 13f, 17f);
            songTime.fontSize = size * Marquee.SecondLineScale;
            songTime.color = new Color(title.color.r, title.color.g, title.color.b, Marquee.SecondLineAlpha);
            songTime.alignment = TextAlignmentOptions.MidlineLeft;
            songTime.enableWordWrapping = false;
            songTime.overflowMode = TextOverflowModes.Overflow;
            songTime.raycastTarget = false;
            songTime.text = "";

            if (root.parent is RectTransform column) LayoutRebuilder.ForceRebuildLayoutImmediate(column);
        }

        private static void Grow(RectTransform rt, float by) => rt.sizeDelta += new Vector2(0f, by);

        /// <summary>Every frame: the time of what is heard, YouTube Music or the game's song (text only changes once a second).</summary>
        private void UpdateSongTime()
        {
            if (songTime == null) return;
            string text = ytMode ? YouTubeMusicTime() : GameSongTime();
            if (text == shownSongTime) return;
            shownSongTime = text;
            songTime.text = text;
        }

        private string YouTubeMusicTime()
        {
            var snap = Plugin.Player.Current;
            if (!Plugin.Player.Ready || !snap.Ready || snap.Ad || waitingForClub) return "";
            // The clock follows what is heard, not the page: it stops the moment the sound stops (pause, device
            // change), even before the page's own state says so, and never jumps back afterwards.
            if (heardTrackChanges != YtAudio.TrackChanges)
            {
                // Next / previous / a song picked: the clock held so far belongs to what was playing before (it may
                // be the same song, e.g. the only one that plays): start from the page's position again.
                heardTrackChanges = YtAudio.TrackChanges;
                heardPosition = -1;
            }
            bool sounding = YtAudio.Sounding;
            double position;
            if (!sounding && heardVideoId == snap.VideoId && heardPosition >= 0)
            {
                position = heardPosition;
            }
            else
            {
                // The page's position, moved on since it was read while playing, minus the audio still on its way.
                position = snap.Time - YtAudio.DelaySeconds;
                if (snap.State == 1 && sounding) position += (Stopwatch.GetTimestamp() - snap.ReadAt) / (double)Stopwatch.Frequency;
            }
            if (sounding)
            {
                heardPosition = position;
                heardVideoId = snap.VideoId;
            }
            return Format(position, snap.Duration);
        }

        private static string GameSongTime()
        {
            var am = AudioManager.Instance;
            var source = am != null ? am.mainAudioSource : null;
            if (source == null || source.clip == null) return "";
            return Format(source.time, source.clip.length);
        }

        /// <summary>"1:23 / 5:47" (hours when needed: "1:02:33 / 2:10:00"); only the position if the length is unknown.</summary>
        private static string Format(double position, double length)
        {
            if (length > 0) position = Math.Min(position, length);
            position = Math.Max(0, position);
            bool hours = length >= 3600 || position >= 3600;
            string p = Clock(position, hours);
            return length > 0 ? p + " / " + Clock(length, hours) : p;
        }

        private static string Clock(double seconds, bool hours)
        {
            int s = (int)seconds;
            return hours
                ? (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00")
                : (s / 60) + ":" + (s % 60).ToString("00");
        }
    }
}
