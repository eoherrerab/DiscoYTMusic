using I2.Loc;
using TMPro;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>Small helpers for reusing the game's UI objects.</summary>
    internal static class Ui
    {
        /// <summary>Removes I2 Localization components, so cloned texts keep what the mod writes into them.</summary>
        internal static void StripLocalization(GameObject root)
        {
            foreach (var localize in root.GetComponentsInChildren<Localize>(includeInactive: true))
                Object.DestroyImmediate(localize);
        }

        /// <summary>Sets a text that shrinks (never grows) to fit its box.</summary>
        internal static void SetFittingText(TMP_Text t, string text)
        {
            t.text = text;
            t.enableAutoSizing = true;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = Mathf.Min(10f, t.fontSize);
        }

        /// <summary>
        /// Gives every text under <paramref name="root"/> that uses <paramref name="from"/> the font <paramref name="to"/>
        /// (the game switches fonts for some languages, e.g. Chinese or Japanese).
        /// </summary>
        internal static void SwapFont(GameObject root, TMP_FontAsset from, TMP_FontAsset to)
        {
            if (root == null || to == null || from == to) return;
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(includeInactive: true))
            {
                if (t.font != from) continue;
                t.font = to;
                t.fontSharedMaterial = to.material;
            }
        }

        /// <summary>Full hierarchy path of a transform, for logs.</summary>
        internal static string PathOf(Transform t)
        {
            string path = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }
            return path;
        }
    }
}
