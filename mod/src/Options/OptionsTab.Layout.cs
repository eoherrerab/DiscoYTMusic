using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>Building blocks for the tab, made from the game's own rows, buttons and fonts.</summary>
    internal sealed partial class OptionsTab
    {
        private const string LabelPath = "NORMAL/Panel/Medium Header";

        private static TMP_Text RowLabel(GameObject row) => row.transform.Find(LabelPath).GetComponent<TMP_Text>();

        private void NewHeader(GameObject template, Func<string> text)
        {
            if (template == null) return;
            var header = Instantiate(template, content, false);
            header.name = "YT Header " + text();
            header.SetActive(true);
            Ui.StripLocalization(header);
            foreach (var t in header.GetComponentsInChildren<TMP_Text>(true)) Bind(t, text);
        }

        /// <param name="bind">False for rows whose label is rewritten with live information (it follows the language anyway).</param>
        private GameObject NewRow(GameObject template, string name, Func<string> labelText, float labelWidth, bool bind = true)
        {
            var row = Instantiate(template, content, false);
            row.name = name;
            Ui.StripLocalization(row);
            var label = RowLabel(row);
            if (bind) BindFitting(label, labelText);
            else Ui.SetFittingText(label, labelText());
            label.fontSizeMin = Mathf.Min(14f, label.fontSize);
            ResizeKeepingEdge(label.rectTransform, labelWidth, keepLeft: true);
            return row;
        }

        /// <summary>Changes a RectTransform's width while keeping its left (or right) edge in place.</summary>
        private static void ResizeKeepingEdge(RectTransform rt, float width, bool keepLeft)
        {
            if (!Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x)) return; // stretched: leave it alone
            float old = rt.sizeDelta.x;
            var position = rt.anchoredPosition;
            position.x += keepLeft ? rt.pivot.x * (width - old) : (1f - rt.pivot.x) * (old - width);
            rt.anchoredPosition = position;
            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer }.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>
        /// A horizontal layout box filling a row from after its label to the game's control (<paramref name="rightEdgeOf"/>),
        /// 7 px from the top and bottom. Children with flexible width share the space; nothing overflows the row.
        /// </summary>
        private static RectTransform FlexBox(string name, Transform rowPanel, TMP_Text label, RectTransform rightEdgeOf,
            bool endAtLeftEdge = false, float spacing = 14f, float extraRightInset = 10f)
        {
            var box = NewRect(name, rowPanel);
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            var corners = new Vector3[4];
            var panel = (RectTransform)rowPanel;
            label.rectTransform.GetWorldCorners(corners);
            float labelRight = panel.InverseTransformPoint(corners[2]).x - panel.rect.xMin;
            rightEdgeOf.GetWorldCorners(corners);
            float controlEdge = panel.InverseTransformPoint(endAtLeftEdge ? corners[0] : corners[2]).x - (endAtLeftEdge ? 4f : 0f);
            float rightInset = Mathf.Clamp(panel.rect.xMax - controlEdge, 0f, 200f) + extraRightInset;
            box.offsetMin = new Vector2(Mathf.Max(150f, labelRight + 14f), 7f);
            box.offsetMax = new Vector2(-rightInset, -7f);

            var layout = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            return box;
        }

        private static TextMeshProUGUI NewTmp(string name, Transform parent, TMP_Text style, float size)
        {
            var rt = NewRect(name, parent);
            Stretch(rt, 0f, 0f, 0f, 0f);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = style.font;
            t.fontSize = size;
            t.color = Color.white;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>The link field, styled like the game's selector background.</summary>
        private static TMP_InputField CreateInput(RectTransform parent, Image backgroundTemplate, TMP_Text style)
        {
            var rt = NewRect("Link Input", parent);
            rt.gameObject.SetActive(false); // TMP_InputField must be configured before it enables
            var layout = rt.gameObject.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1f;
            layout.minWidth = 200f;

            var background = rt.gameObject.AddComponent<Image>();
            if (backgroundTemplate != null)
            {
                background.sprite = backgroundTemplate.sprite;
                background.type = backgroundTemplate.type;
                background.color = backgroundTemplate.color;
                background.pixelsPerUnitMultiplier = backgroundTemplate.pixelsPerUnitMultiplier;
            }
            else
            {
                background.color = new Color(0.1f, 0.4f, 0.35f);
            }

            var area = NewRect("Text Area", rt);
            Stretch(area, 14f, 14f, 4f, 4f);
            area.gameObject.AddComponent<RectMask2D>();

            float size = Mathf.Max(16f, style.fontSize * 0.8f);
            var placeholder = NewTmp("Placeholder", area, style, size);
            placeholder.text = Text.LinkPlaceholder; // updated by OnLanguageChanged
            placeholder.color = new Color(1f, 1f, 1f, 0.45f);
            placeholder.fontStyle = FontStyles.Italic;
            var text = NewTmp("Text", area, style, size);
            text.overflowMode = TextOverflowModes.Overflow; // the field scrolls; "..." would hide the end of long links

            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = background;
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.fontAsset = style.font;
            input.pointSize = size;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 500;
            input.richText = false;
            input.customCaretColor = true;
            input.caretColor = Color.white;
            input.caretWidth = 2;
            input.selectionColor = new Color(1f, 1f, 1f, 0.3f);
            rt.gameObject.SetActive(true);
            return input;
        }

        /// <summary>A text in its own layout box.</summary>
        /// <param name="width">Fixed width, or negative to share the remaining space.</param>
        private static TMP_Text CreateText(RectTransform parent, TMP_Text style, float width)
        {
            var rt = NewRect("Text Box", parent);
            var layout = rt.gameObject.AddComponent<LayoutElement>();
            if (width < 0f)
            {
                layout.flexibleWidth = 1f;
                layout.minWidth = 100f;
            }
            else
            {
                layout.preferredWidth = layout.minWidth = width;
                layout.flexibleWidth = 0f;
            }
            var t = NewTmp("Text", rt, style, Mathf.Max(15f, style.fontSize * 0.75f));
            t.enableWordWrapping = true;
            t.color = style.color;
            return t;
        }

        /// <summary>A label inside a row (like "Name" in Info), styled like the row's own label.</summary>
        private static TMP_Text SubLabel(RectTransform box, TMP_Text style, float width, string text)
        {
            var t = CreateText(box, style, width);
            t.fontSize = style.fontSize;
            t.fontStyle = style.fontStyle;
            t.characterSpacing = style.characterSpacing;
            t.color = style.color;
            t.enableWordWrapping = false;
            t.text = text;
            return t;
        }

        /// <summary>Shows or hides a text made by <see cref="CreateText"/> (with its layout box).</summary>
        private static void SetShown(TMP_Text t, bool shown)
        {
            var box = t.transform.parent.gameObject;
            if (box.activeSelf != shown) box.SetActive(shown);
        }

        /// <summary>A 130 px copy of the game's row button (state backgrounds stretched, arrow icon removed).</summary>
        private BaseButtonController AddCompactButton(RectTransform box, GameObject buttonRowTemplate, string name, Func<string> label, UnityAction onClick)
        {
            var template = buttonRowTemplate.GetComponentInChildren<BaseButtonController>(true);
            var go = Instantiate(template.gameObject, box, false);
            go.name = name;
            go.SetActive(true);
            Ui.StripLocalization(go);
            var layout = go.AddComponent<LayoutElement>();
            layout.preferredWidth = layout.minWidth = 130f;
            layout.flexibleWidth = 0f;
            foreach (Transform state in go.transform) // DISABLED / NORMAL / HOVER / CLICKED
            {
                Stretch((RectTransform)state, 0f, 0f, 0f, 0f);
                foreach (Transform child in state)
                {
                    if (child.name == "GameObject") // full-row overlay of the disabled state
                    {
                        child.gameObject.SetActive(false);
                        continue;
                    }
                    Stretch((RectTransform)child, 0f, 0f, 0f, 0f);
                    foreach (Transform part in child)
                        if (part.name.StartsWith("Icon")) part.gameObject.SetActive(false);
                }
            }
            foreach (var t in go.GetComponentsInChildren<TMP_Text>(true))
            {
                BindFitting(t, label);
                t.rectTransform.sizeDelta = new Vector2(110f, t.rectTransform.sizeDelta.y);
                t.alignment = TextAlignmentOptions.Center;
            }
            var button = go.GetComponent<BaseButtonController>();
            button.ResetButton();
            button.GetButton().onClick.AddListener(onClick);
            return button;
        }
    }
}
