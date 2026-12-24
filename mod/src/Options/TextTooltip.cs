using System.Collections;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiscoYTMusic
{
    /// <summary>
    /// On a text of the Options tab cut short ("..."): resting the cursor on it shows the whole text after a moment,
    /// in the game's own tooltip (the club's, or the main menu's). Gone when the cursor leaves or clicks.
    /// </summary>
    internal sealed class TextTooltip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler
    {
        private const float Delay = 0.25f; // the game's own delay, as for song names

        private TMP_Text text;
        private bool inClub, inMenu; // whose tooltip is up

        public static void Attach(TMP_Text text)
        {
            text.raycastTarget = true;
            text.gameObject.AddComponent<TextTooltip>().text = text;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            StopAllCoroutines();
            StartCoroutine(ShowSoon());
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        public void OnPointerDown(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        private IEnumerator ShowSoon()
        {
            yield return new WaitForSecondsRealtime(Delay);
            if (text == null) yield break;
            text.ForceMeshUpdate();
            if (!text.isTextTruncated) yield break;
            // The whole text (the shown one ends in "..."), without its colour and size tags.
            string content = System.Text.RegularExpressions.Regex.Replace(text.text, "<[^>]*>", "").Trim();
            if (UIManager.Instance != null && UIManager.Instance.isActiveAndEnabled)
            {
                UIManager.Instance.ShowTooltip(content);
                inClub = true;
            }
            else if (MainMenuController.Instance != null && MainMenuController.Instance.isActiveAndEnabled)
            {
                MainMenuController.Instance.ShowTooltip(content);
                inMenu = true;
            }
        }

        private void Hide()
        {
            StopAllCoroutines();
            if (inClub && UIManager.Instance != null) UIManager.Instance.HideTooltip();
            if (inMenu && MainMenuController.Instance != null) MainMenuController.Instance.HideTooltip();
            inClub = inMenu = false;
        }
    }
}
