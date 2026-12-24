using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// The song list's category bar shows three categories at a time and opens at the first ones. With YouTube Music
    /// playing, it opens at YT MUSIC instead (the last page), so the selected category is in sight.
    /// </summary>
    internal sealed partial class Controller
    {
        private bool listWasOpen;

        /// <summary>Every frame: when the song list opens with YouTube Music selected, show YT MUSIC in the bar.</summary>
        private void ShowYtInCategoryBar()
        {
            var list = panel != null ? panel.songListPanel : null;
            bool open = list != null && list.activeInHierarchy;
            if (open && !listWasOpen && ytMode) StartCoroutine(ScrollBarToEnd(list));
            listWasOpen = open;
        }

        /// <summary>
        /// Moves the bar to the page that shows the selected category (e.g. back to a game category when YouTube
        /// Music stops with the list open), in the same state the bar's own arrows leave.
        /// </summary>
        private void ShowSelectedCategoryInBar()
        {
            var list = panel != null ? panel.songListPanel : null;
            if (list != null && list.activeInHierarchy) StartCoroutine(ScrollBarTo(list, null));
        }

        private static IEnumerator ScrollBarToEnd(GameObject list) => ScrollBarTo(list, null, toEnd: true);

        private static IEnumerator ScrollBarTo(GameObject list, RectTransform target, bool toEnd = false)
        {
            // After the bar's own first set-up (it starts at the first page when the list first opens).
            yield return null;
            var arrows = list != null ? list.GetComponentInChildren<ScrollArrowPanel>(true) : null;
            if (arrows == null) yield break;
            var scroll = Traverse.Create(arrows).Field("scrollpanel").GetValue<ScrollRectFix>();
            var left = Traverse.Create(arrows).Field("leftArrow").GetValue<BaseButtonController>();
            var right = Traverse.Create(arrows).Field("rightArrow").GetValue<BaseButtonController>();
            float step = Traverse.Create(arrows).Field("changevalue").GetValue<float>();
            if (scroll == null || scroll.verticalScrollbar == null || left == null || right == null || step <= 0f) yield break;
            int last = Mathf.RoundToInt(1f / step);

            int page = last;
            if (!toEnd)
            {
                // The selected category's button, found by trying each page until it is in view.
                if (target == null)
                    foreach (var button in scroll.GetComponentsInChildren<SelectedButtonController>(true))
                        if (button.isSelected && button.gameObject.activeInHierarchy) target = (RectTransform)button.transform;
                if (target == null) yield break;
                var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
                page = -1;
                for (int p = 0; p <= last && page < 0; p++)
                {
                    scroll.verticalScrollbar.value = Mathf.Clamp01(p * step);
                    Canvas.ForceUpdateCanvases();
                    if (InView(target, viewport)) page = p;
                }
                if (page < 0) page = 0;
            }

            // Same state the bar's own arrows leave on that page.
            scroll.verticalScrollbar.value = Mathf.Clamp01(page * step);
            Traverse.Create(arrows).Field("i").SetValue(page);
            if (page <= 0) left.BlockButton(); else left.ResetButton();
            if (page >= last) right.BlockButton(); else right.ResetButton();
        }

        private static bool InView(RectTransform target, RectTransform viewport)
        {
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            Vector3 center = (corners[0] + corners[2]) / 2f;
            viewport.GetWorldCorners(corners);
            return center.x >= corners[0].x && center.x <= corners[2].x && center.y >= corners[0].y && center.y <= corners[2].y;
        }
    }
}
