using System.Collections;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiscoYTMusic
{
    /// <summary>
    /// On a YouTube Music song slot whose name is cut short ("..."): resting the cursor on it shows the game's own
    /// tooltip with the song (full title), the artist and the length, one per line. Like the game's tooltips, it shows after a moment and
    /// goes away when the cursor leaves or clicks.
    /// </summary>
    internal sealed class SongTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        private const float Delay = 0.25f; // the game's own delay at normal speed

        private TMP_Text[] names;
        private string content;

        public static void Attach(GameObject slot, TMP_Text[] names, TrackInfo track)
        {
            var tip = slot.AddComponent<SongTooltip>();
            tip.names = names;
            tip.content = string.Format(Text.TooltipSong, NameCleanup.Clean(track.Title)) + "\n"
                + string.Format(Text.TooltipArtist, NameCleanup.Clean(track.Artist)) + "\n"
                + string.Format(Text.TooltipDuration, track.Duration);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            StopAllCoroutines();
            StartCoroutine(ShowSoon());
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        public void OnPointerDown(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        /// <summary>
        /// Only when the visible name does not fit (the game's slot shows "..."). The slot shows a different copy of
        /// the name while the cursor is on it, switched on just now: its text is laid out first, or it would not know
        /// yet that it is cut short (that missed the first time over a song).
        /// </summary>
        private bool IsCutShort()
        {
            if (names == null) return false;
            foreach (var name in names)
            {
                if (name == null || !name.isActiveAndEnabled) continue;
                name.ForceMeshUpdate();
                if (name.isTextTruncated) return true;
            }
            return false;
        }

        private IEnumerator ShowSoon()
        {
            yield return new WaitForSecondsRealtime(Delay);
            if (IsCutShort() && UIManager.Instance != null) UIManager.Instance.ShowTooltip(content);
        }

        private void Hide()
        {
            StopAllCoroutines();
            if (UIManager.Instance != null) UIManager.Instance.HideTooltip();
        }
    }
}
