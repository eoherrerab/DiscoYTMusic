using System;
using System.Collections.Generic;
using TMPro;

namespace DiscoYTMusic
{
    /// <summary>Keeps the tab in the game's language: fixed texts are bound and written again when it changes.</summary>
    internal sealed partial class OptionsTab
    {
        /// <summary>Texts that show a fixed (translated) string, set again when the game's language changes.</summary>
        private readonly List<KeyValuePair<TMP_Text, Func<string>>> bindings = new List<KeyValuePair<TMP_Text, Func<string>>>();

        /// <summary>A localized game text of the menu, to follow its font (some languages use another font).</summary>
        private TMP_Text fontReference;
        private TMP_FontAsset builtWithFont;

        private void Bind(TMP_Text t, Func<string> text)
        {
            t.text = text();
            bindings.Add(new KeyValuePair<TMP_Text, Func<string>>(t, text));
        }

        private void BindFitting(TMP_Text t, Func<string> text)
        {
            Ui.SetFittingText(t, text());
            bindings.Add(new KeyValuePair<TMP_Text, Func<string>>(t, text));
        }

        private void OnLanguageChanged()
        {
            foreach (var binding in bindings)
                if (binding.Key != null) binding.Key.text = binding.Value();
            if (linkInput != null && linkInput.placeholder is TMP_Text placeholder) placeholder.text = Text.LinkPlaceholder;
            if (fontReference != null && fontReference.font != builtWithFont)
            {
                Ui.SwapFont(page, builtWithFont, fontReference.font);
                Ui.SwapFont(tabButton.gameObject, builtWithFont, fontReference.font);
                if (deviceRow != null) Ui.SwapFont(deviceRow, builtWithFont, fontReference.font);
                builtWithFont = fontReference.font;
            }
            signInButtonText = null; // forces the button text to be written again
            shownDevice = null;
            RefreshDevice();
            RefreshLog();
            RefreshEnabled();
            RefreshRuntime();
            RefreshStatus();
            RefreshAccount();
        }
    }
}
