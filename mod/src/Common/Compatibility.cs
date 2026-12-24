using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// Checks, before anything is changed, that the game still has every method the mod hooks into and every private
    /// member it reads. A game update can rename or remove them: then the mod stays off as a whole (the game runs as if
    /// it were not installed) instead of half working, and says so once.
    /// </summary>
    internal static class Compatibility
    {
        /// <summary>Private members read through reflection (see MusicPanelAccess, OptionsTab, CategoryBar).</summary>
        private static readonly Dictionary<Type, string[]> Fields = new Dictionary<Type, string[]>
        {
            { typeof(MusicPanel), new[] { "Custom", "SongsList", "currentMusicCategory", "customSection", "exitButton",
                "playPauseButton", "shuffleButton", "songListItemPrefab", "trackNameText" } },
            { typeof(OptionsPanel), new[] { "applyButton", "defaultButton", "generalButton", "generalPage", "graphicPage", "soundPage" } },
            { typeof(ScrollArrowPanel), new[] { "scrollpanel", "leftArrow", "rightArrow", "changevalue", "i" } },
        };

        private static readonly Dictionary<Type, string[]> Methods = new Dictionary<Type, string[]>
        {
            { typeof(MusicPanel), new[] { "ConvertToMusicCategory", "GetSectionForCategory", "UpdatePlayPauseButtonState", "UpdateTrackName" } },
            { typeof(Managers.UIManager), new[] { "ShowTooltip", "HideTooltip" } },
            { typeof(MainMenuController), new[] { "ShowTooltip", "HideTooltip" } },
        };

        /// <summary>What is missing ("Type.member"); empty when the game is as expected.</summary>
        internal static List<string> FindMissing()
        {
            var missing = new List<string>();
            foreach (var patch in typeof(Patches).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            {
                foreach (var attribute in patch.GetCustomAttributes(typeof(HarmonyPatch), false))
                {
                    var info = ((HarmonyPatch)attribute).info;
                    if (info.declaringType == null || info.methodName == null) continue;
                    if (AccessTools.Method(info.declaringType, info.methodName) == null)
                        missing.Add(info.declaringType.Name + "." + info.methodName + "()");
                }
            }
            foreach (var type in Fields)
                foreach (string name in type.Value)
                    if (AccessTools.Field(type.Key, name) == null) missing.Add(type.Key.Name + "." + name);
            foreach (var type in Methods)
                foreach (string name in type.Value)
                    if (AccessTools.Method(type.Key, name) == null) missing.Add(type.Key.Name + "." + name + "()");
            return missing;
        }
    }

    /// <summary>
    /// The "not compatible with this version of the game" notice, on top of the main menu with a Close button: in the
    /// game's own confirmation panel (the one that asks before deleting a save) when the game still has it, else in a
    /// plain box of Unity's immediate GUI, which depends on none of the game's UI.
    /// </summary>
    internal sealed class IncompatibleNotice : MonoBehaviour
    {
        private const float WaitForMenuSeconds = 10f;
        private const string CloseTerm = "Close"; // the game's own word for closing its windows

        private string message;
        private string ok;
        private bool plain;      // drawn by OnGUI
        private float since;
        private GUIStyle style;

        internal static void Show()
        {
            var host = new GameObject("DiscoYTMusic Notice");
            DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<IncompatibleNotice>();
        }

        private void Update()
        {
            if (plain) return;
            if (message == null)
            {
                // In the game's language if it can be read (that too may have changed), else in English.
                try { Text.FollowGameLanguage(I2.Loc.LocalizationManager.CurrentLanguage, I2.Loc.LocalizationManager.CurrentLanguageCode); }
                catch { }
                message = string.Format(Text.IncompatibleGame, Plugin.Version, Application.version);
                ok = Text.IncompatibleOk;
            }
            since += Time.unscaledDeltaTime;
            bool menuUp = false;
            try { menuUp = MenuUp(); } catch { }
            if (!menuUp)
            {
                if (since > WaitForMenuSeconds) plain = true;
                return;
            }
            bool shown = false;
            try { shown = ShowInGamePanel(); }
            catch (Exception e) { Plugin.LogInfo("The notice could not use the game's panel: " + e.Message); }
            if (shown) Destroy(gameObject);
            else plain = true;
        }

        private static bool MenuUp() => MainMenuController.Instance != null && MainMenuController.Instance.isActiveAndEnabled;

        /// <summary>A copy of the game's delete-save confirmation, with the notice for text and one button.</summary>
        private bool ShowInGamePanel()
        {
            var saves = MainMenuController.Instance.savesPanel;
            GameObject original = saves.confirmationPanel;
            Transform canvas = saves.transform.parent;
            if (original == null || canvas == null || saves.deleteText == null || saves.yes == null || saves.no == null) return false;
            string textPath = PathFrom(original.transform, saves.deleteText.transform);
            string yesPath = PathFrom(original.transform, saves.yes.transform);
            string noPath = PathFrom(original.transform, saves.no.transform);
            if (textPath == null || yesPath == null || noPath == null) return false;

            bool wasActive = original.activeSelf;
            original.SetActive(false); // so the copy starts inactive, before the game's translations act on it
            GameObject panel = Instantiate(original, canvas, false);
            original.SetActive(wasActive);
            panel.name = "DiscoYTMusic Notice";
            var text = panel.transform.Find(textPath).GetComponent<TMPro.TMP_Text>();
            var button = panel.transform.Find(yesPath).GetComponent<BaseButtonController>();
            panel.transform.Find(noPath).gameObject.SetActive(false);
            foreach (var c in text.GetComponentsInChildren<I2.Loc.LocalizationParamsManager>(true)) DestroyImmediate(c);
            foreach (var c in text.GetComponentsInChildren<I2.Loc.Localize>(true)) DestroyImmediate(c);
            // The button says the game's own "Close", in the game's language; the mod's "OK" only if the game lacks it.
            bool gameWord = !string.IsNullOrEmpty(I2.Loc.LocalizationManager.GetTranslation(CloseTerm));
            foreach (var c in button.GetComponentsInChildren<I2.Loc.Localize>(true))
            {
                if (gameWord) c.SetTerm(CloseTerm);
                else DestroyImmediate(c);
            }
            if (!gameWord) foreach (var label in button.GetComponentsInChildren<TMPro.TMP_Text>(true)) label.text = ok;

            // The game's layout: the text at the top, the buttons in the bottom 120; taller for a longer text, the one
            // button in the middle.
            var box = (RectTransform)panel.transform;
            var textBox = (RectTransform)text.transform;
            text.text = message;
            float textHeight = Mathf.Max(textBox.sizeDelta.y, text.GetPreferredValues(message, textBox.sizeDelta.x, 0f).y + 10f);
            float growth = textHeight - textBox.sizeDelta.y;
            textBox.sizeDelta = new Vector2(textBox.sizeDelta.x, textHeight);
            textBox.anchoredPosition -= new Vector2(0f, growth / 2f);
            box.sizeDelta += new Vector2(0f, growth);
            box.anchoredPosition = Vector2.zero;
            var buttonBox = (RectTransform)button.transform;
            buttonBox.anchoredPosition = new Vector2(box.sizeDelta.x / 2f, buttonBox.anchoredPosition.y);

            button.GetButton().onClick.AddListener(() =>
            {
                button.HoverOff(); // the cursor back to the usual one
                AudioManager.Instance.PlaySFX(Enums.Sounds.MainUIBaseButton);
                Destroy(panel);
            });
            panel.transform.SetAsLastSibling();
            panel.SetActive(true);
            return true;
        }

        /// <summary>"a/b/c" from root to target, or null when target is not under root.</summary>
        private static string PathFrom(Transform root, Transform target)
        {
            string path = null;
            for (Transform t = target; t != null; t = t.parent)
            {
                if (t == root) return path;
                path = path == null ? t.name : t.name + "/" + path;
            }
            return null;
        }

        private void OnGUI()
        {
            if (!plain) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 16, alignment = TextAnchor.MiddleCenter };
            float width = Mathf.Min(560f, Screen.width - 40f), height = 190f;
            var area = new Rect((Screen.width - width) / 2f, 40f, width, height);
            GUI.Box(area, "");
            GUI.Box(area, ""); // twice: one box is see-through
            GUI.Label(new Rect(area.x + 20f, area.y + 15f, width - 40f, height - 75f), message, style);
            if (GUI.Button(new Rect(area.x + width / 2f - 60f, area.yMax - 50f, 120f, 34f), ok)) Destroy(gameObject);
        }
    }
}
