using System;
using TMPro;

namespace DiscoYTMusic
{
    /// <summary>Following the game's language in the club: texts set once, and the font some languages switch to.</summary>
    internal sealed partial class Controller
    {
        /// <summary>Follows the game's language (see Text.Localization.cs).</summary>
        internal static void FollowGameLanguage()
        {
            try { Text.FollowGameLanguage(I2.Loc.LocalizationManager.CurrentLanguage, I2.Loc.LocalizationManager.CurrentLanguageCode); }
            catch (Exception e) { Plugin.Log.LogWarning("Could not read the game's language: " + e.Message); }
        }

        /// <summary>Texts set once are written again; the rest follow on their next refresh.</summary>
        private void OnLanguageChanged()
        {
            lastText = lastArtist = null;
            if (loadingLine != null) loadingLine.GetComponent<TMP_Text>().text = Text.LoadingTracks;
            if (title != null && title.font != widgetFont && widgetFont != null)
            {
                // The game switched fonts for this language: follow it.
                if (nowPlaying != null) Ui.SwapFont(nowPlaying.gameObject, widgetFont, title.font);
                if (listHeaderMarquee != null) Ui.SwapFont(listHeaderMarquee.gameObject, widgetFont, title.font);
                if (loadingLine != null) Ui.SwapFont(loadingLine, widgetFont, title.font);
            }
            if (title != null) widgetFont = title.font;
            if (panel != null && ytMode) RefreshSection();
        }
    }
}
