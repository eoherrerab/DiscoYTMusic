using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiscoYTMusic
{
    /// <summary>
    /// One or two lines of text laid over a game text (song + artist in the widget, playlist + author in the song
    /// list header). A line that does not fit scrolls sideways like an old car radio: it rests at the start, scrolls,
    /// and its repeat slides in behind it so the loop is seamless.
    /// </summary>
    internal sealed class Marquee : MonoBehaviour
    {
        private const float Speed = 30f;       // px per second
        private const float StartPause = 2f;   // seconds a line rests at its start
        private const float Gap = 45f;         // px between the end of a text and its repeat
        internal const float SecondLineScale = 0.85f;
        internal const float SecondLineAlpha = 0.7f;

        private sealed class Line
        {
            public RectTransform Row;
            public TextMeshProUGUI Text;
            public TextMeshProUGUI Repeat; // follows Text while scrolling
            public string Value = "";
            public float Width;
            public float Offset;
            public float Wait;
            public bool Scrolling;
        }

        private RectTransform viewport;
        private Line top;
        private Line bottom;
        private float measuredForWidth = -1f;
        private bool single = true;
        private float pairSize;

        /// <summary>Size of the top line when there are two lines.</summary>
        public float PairSize => pairSize;
        private float singleSize;

        /// <summary>Creates the marquee over <paramref name="template"/> (hidden until activated).</summary>
        /// <param name="fontSize">Top line size when there are two lines (default: fitted to the widget title).</param>
        /// <param name="singleLineSize">Size of a lone line (default: same as <paramref name="fontSize"/>).</param>
        public static Marquee Create(TextMeshProUGUI template, float? fontSize = null, float? singleLineSize = null)
        {
            var go = new GameObject("YT Now Playing", typeof(RectTransform)) { layer = template.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(template.transform, worldPositionStays: false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.AddComponent<RectMask2D>();

            var marquee = go.AddComponent<Marquee>();
            marquee.viewport = rt;
            float size = fontSize ?? Mathf.Clamp(template.enableAutoSizing ? template.fontSizeMax : template.fontSize, 13f, 17f);
            marquee.pairSize = size;
            marquee.singleSize = singleLineSize ?? size;
            marquee.top = marquee.NewLine("Title", template, size, template.color);
            var dim = template.color;
            dim.a *= SecondLineAlpha;
            marquee.bottom = marquee.NewLine("Artist", template, size * SecondLineScale, dim);
            marquee.Layout();
            go.SetActive(false);
            return marquee;
        }

        /// <summary>Uses the game text's material (the game switches it for night: yellow, or day: cyan).</summary>
        public void SetMaterial(Material material)
        {
            if (material == null) return;
            foreach (var line in new[] { top, bottom })
            {
                line.Text.fontSharedMaterial = material;
                line.Repeat.fontSharedMaterial = material;
            }
        }

        /// <summary>Shows <paramref name="first"/> on top and <paramref name="second"/> below (one centred line if empty).</summary>
        public void Set(string first, string second)
        {
            SetLine(top, first ?? "");
            SetLine(bottom, second ?? "");
            bool isSingle = bottom.Value.Length == 0;
            if (isSingle != single)
            {
                single = isSingle;
                Layout();
            }
            measuredForWidth = -1f; // re-measure next frame (fonts and layout may not be ready yet)
        }

        private Line NewLine(string name, TextMeshProUGUI style, float size, Color color)
        {
            var row = new GameObject(name, typeof(RectTransform)) { layer = gameObject.layer };
            var line = new Line { Row = (RectTransform)row.transform };
            line.Row.SetParent(viewport, worldPositionStays: false);
            line.Text = NewText("Text", line.Row, style, size, color);
            line.Repeat = NewText("Repeat", line.Row, style, size, color);
            line.Repeat.gameObject.SetActive(false);
            return line;
        }

        private static TextMeshProUGUI NewText(string name, RectTransform parent, TextMeshProUGUI style, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, worldPositionStays: false);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = style.font;
            t.fontSharedMaterial = style.fontSharedMaterial;
            t.fontStyle = style.fontStyle;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false; // song titles can contain '<'
            t.raycastTarget = false;
            return t;
        }

        private static void SetLine(Line line, string value)
        {
            if (line.Value == value) return;
            line.Value = value;
            line.Text.text = value;
            line.Repeat.text = value;
            line.Offset = 0f;
            line.Wait = StartPause;
        }

        /// <summary>Top half / bottom half, or the whole height (and a bigger font) for a single line.</summary>
        private void Layout()
        {
            top.Row.anchorMin = new Vector2(0f, single ? 0f : 0.5f);
            top.Row.anchorMax = Vector2.one;
            bottom.Row.anchorMin = Vector2.zero;
            bottom.Row.anchorMax = new Vector2(1f, 0.5f);
            foreach (var row in new[] { top.Row, bottom.Row }) row.offsetMin = row.offsetMax = Vector2.zero;
            bottom.Row.gameObject.SetActive(!single);
            top.Text.fontSize = top.Repeat.fontSize = single ? singleSize : pairSize;
            measuredForWidth = -1f;
        }

        private void Measure()
        {
            float available = measuredForWidth = viewport.rect.width;
            foreach (var line in new[] { top, bottom })
            {
                line.Width = line.Value.Length == 0 ? 0f : line.Text.GetPreferredValues(line.Value).x;
                line.Scrolling = available > 1f && line.Width > available + 0.5f;
                line.Text.rectTransform.sizeDelta = new Vector2(line.Width + 2f, 0f);
                line.Repeat.rectTransform.sizeDelta = new Vector2(line.Width + 2f, 0f);
                line.Repeat.gameObject.SetActive(line.Scrolling);
                if (!line.Scrolling)
                {
                    line.Offset = 0f;
                    line.Wait = StartPause;
                }
                Place(line);
            }
        }

        private static void Place(Line line)
        {
            line.Text.rectTransform.anchoredPosition = new Vector2(-line.Offset, 0f);
            line.Repeat.rectTransform.anchoredPosition = new Vector2(-line.Offset + line.Width + Gap, 0f);
        }

        private void Update()
        {
            if (!Mathf.Approximately(measuredForWidth, viewport.rect.width)) Measure();
            Step(top);
            if (!single) Step(bottom);
        }

        private static void Step(Line line)
        {
            if (!line.Scrolling) return;
            if (line.Wait > 0f)
            {
                line.Wait -= Time.unscaledDeltaTime;
                return;
            }
            line.Offset += Speed * Time.unscaledDeltaTime;
            if (line.Offset >= line.Width + Gap)
            {
                // The repeat is now exactly where the text started: jump back and rest.
                line.Offset = 0f;
                line.Wait = StartPause;
            }
            Place(line);
        }
    }
}
