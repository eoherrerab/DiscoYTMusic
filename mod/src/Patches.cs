using System;
using HarmonyLib;

namespace DiscoYTMusic
{
    /// <summary>
    /// Harmony patches. While YT MUSIC is the selected category ("taking over"), the widget's controls drive
    /// YouTube Music and the game's own music logic is held back; otherwise the game runs untouched.
    /// </summary>
    internal static class Patches
    {
        private static Controller C => Controller.Instance;

        private static bool TakingOver => C != null && C.TakingOver;

        // ---------- Music widget lifecycle ----------

        [HarmonyPostfix, HarmonyPatch(typeof(MusicPanel), "Start")]
        private static void PanelStart(MusicPanel __instance) => C?.OnPanelStart(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "OnDestroy")]
        private static void PanelDestroy(MusicPanel __instance) => C?.OnPanelDestroy(__instance);

        // Any game category being chosen means leaving YT MUSIC.
        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "ActivateCategory")]
        private static void ActivateCategory() => C?.OnGameCategoryChosen();

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "ChangeSection")]
        private static void ChangeSection() => C?.OnGameCategoryChosen();

        [HarmonyPostfix, HarmonyPatch(typeof(MusicPanel), "ChangeIconColor")]
        private static void NightMode(bool night) => C?.OnNightMode(night);

        // ---------- Widget controls ----------

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "PlayNextTrack")]
        private static bool Next()
        {
            if (!TakingOver) return true;
            C.OnUserAction("playback.next");
            YtAudio.FlushForTrackChange();
            Plugin.Player.Enqueue(CmdType.Next);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "PlayPreviousTrack")]
        private static bool Previous()
        {
            if (!TakingOver) return true;
            C.OnUserAction("playback.previous");
            YtAudio.FlushForTrackChange();
            Plugin.Player.Enqueue(CmdType.Previous);
            return false;
        }

        // Clicking a game song while YT MUSIC is selected: ignore (that section is hidden anyway).
        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "PlayCurrentTrack")]
        private static bool PlayCurrentTrack() => !TakingOver;

        // Only called by the shuffle button's click handler.
        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "ClearTrackHistory")]
        private static void Shuffle()
        {
            if (!TakingOver) return;
            C.OnUserAction("playback.shuffle");
            C.OnShufflePressed();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "UpdateTrackName")]
        private static bool TrackName() => !TakingOver;

        [HarmonyPrefix, HarmonyPatch(typeof(MusicPanel), "UpdatePlayPauseButtonState")]
        private static bool PlayPauseVisual()
        {
            if (!TakingOver) return true;
            C.ApplyPlayVisual();
            return false;
        }

        // The play/pause button calls PauseMusic while the (muted) game track is "playing", so this is our toggle.
        [HarmonyPrefix, HarmonyPatch(typeof(AudioManager), "PauseMusic")]
        private static bool PauseMusic()
        {
            if (!TakingOver) return true;
            C.OnTogglePressed();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(AudioManager), "UnpauseMusic")]
        private static bool UnpauseMusic()
        {
            if (!TakingOver) return true;
            C.OnTogglePressed();
            return false;
        }

        // ---------- Game music logic held back while YT MUSIC plays ----------

        // The game's auto-advance: in-game events stop the main track, which would otherwise skip YouTube songs.
        // Leaving the club for the main menu: the game starts its menu theme, then loads the menu (a long freeze).
        // YouTube Music must let go right now, or the theme would play muted through that freeze (its start lost).
        [HarmonyPostfix, HarmonyPatch(typeof(AudioManager), "PlayMainTheme")]
        private static void PlayMainTheme() => C?.OnLeavingClub();

        [HarmonyPrefix, HarmonyPatch(typeof(AudioManager), "Update")]
        private static bool AudioManagerUpdate() => !TakingOver;

        // Saving the game's Options forces the music panel back to a game category.
        [HarmonyPrefix, HarmonyPatch(typeof(OptionsPanel), "CheckAndCallMusicPanel")]
        private static bool OptionsCallMusicPanel() => !TakingOver;

        [HarmonyPrefix, HarmonyPatch(typeof(OptionsPanel), "ResetMusic")]
        private static bool OptionsResetMusic() => !TakingOver;

        // ---------- Loading screen ----------

        // Keeps the loading screen up until the first songs of the playlist are listed.
        [HarmonyPrefix, HarmonyPatch(typeof(LoadingScreenLoader), "LoadGameMap")]
        private static bool LoadGameMap()
        {
            try
            {
                return C == null || !C.HoldLoadingScreen();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Loading screen hold skipped: " + e.Message);
                return true;
            }
        }

        // ---------- Options tab ----------

        [HarmonyPostfix, HarmonyPatch(typeof(OptionsPanel), "Start")]
        private static void OptionsStart(OptionsPanel __instance)
        {
            try
            {
                // The game's own slip: on the first opening, Start sets the volume sliders from the saved values
                // after listening to them, which counts as a change and leaves Save available with nothing changed.
                // Opened again (OnEnable), Save starts blocked as it should: the same from the first time.
                __instance.applyButton.BlockButton();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not block Save on the first opening of Options: " + e.Message);
            }
            try
            {
                OptionsTab.Attach(__instance);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Could not add the YT Music options tab: " + e);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(OptionsPanel), "ResetPageButtonsAndPages")]
        private static void OptionsResetPages(OptionsPanel __instance) => __instance.GetComponent<OptionsTab>()?.Hide();
    }
}
