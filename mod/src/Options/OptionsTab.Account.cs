using System;
using System.Diagnostics;
using System.IO;
using Enums;
using TMPro;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>The Player and Account rows: the WebView2 runtime, and signing in and out of YouTube Music.</summary>
    internal sealed partial class OptionsTab
    {
        // ---------- Player (WebView2 runtime) ----------

        private void RefreshRuntime()
        {
            if (Time.unscaledTime >= nextRuntimeCheck)
            {
                runtimeVersion = Win32.WebView2Version(); // picks up an install that just finished
                nextRuntimeCheck = Time.unscaledTime + 3f;
            }
            string text = Text.RowWebView2 + ":  " + (runtimeVersion != null
                ? Colored(Good, Text.WebView2Installed) + "  " + string.Format(Text.WebView2InstalledNote, runtimeVersion)
                : Colored(Bad, Text.WebView2NotInstalled) + "  " + Text.WebView2NotInstalledNote);
            if (runtimeLabel.text != text) runtimeLabel.text = text;
            bool showInstall = runtimeVersion == null;
            var slot = installButton.transform.parent.gameObject;
            if (slot.activeSelf != showInstall) slot.SetActive(showInstall);
        }

        /// <summary>Runs Microsoft's WebView2 installer if it is shipped with the mod, or opens the official download page.</summary>
        private void InstallWebView2()
        {
            PlaySound(Sounds.MainUIBaseButton);
            string setup = Path.Combine(Plugin.DataDir, Path.Combine("Host", "MicrosoftEdgeWebview2Setup.exe"));
            try
            {
                if (File.Exists(setup))
                {
                    Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
                    Flash(Text.InstallStarted);
                    Plugin.LogInfo("Started the WebView2 installer.");
                    return;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not start the WebView2 installer: " + e.Message);
            }
            Application.OpenURL("https://developer.microsoft.com/microsoft-edge/webview2/");
            Flash(Text.InstallerMissing);
        }

        // ---------- Account ----------

        private void RefreshAccount()
        {
            var player = Plugin.Player;
            bool? signedIn = player.LoggedIn;
            bool busy = player.SigningIn || player.CheckingAccount;
            if (!signedIn.HasValue && !busy && Plugin.SignedIn.Value != "unknown") signedIn = Plugin.SignedIn.Value == "yes";

            string state = player.SigningIn ? Text.AccountWaiting
                : busy ? Text.AccountChecking
                : !signedIn.HasValue ? Text.AccountUnknown
                : signedIn.Value ? Colored(Good, Text.AccountSignedIn)
                : Colored(Warning, Text.AccountSignedOut) + "  " + Text.AccountSignedOutNote;
            // Like the link's state: the state (with its note) on the first line; below, smaller, when Google last
            // confirmed it.
            string below = "";
            if (!busy && signedIn.HasValue
                && System.DateTime.TryParse(Plugin.SignedInCheckedAt.Value, null, System.Globalization.DateTimeStyles.RoundtripKind, out var checkedAt))
                below = SecondLine(string.Format(NoConnectionNow() ? Text.LastSuccessfulCheck : Text.AccountLastChecked,
                    Text.DateTime(checkedAt.ToLocalTime())));
            string label = Text.RowAccount + ":";
            if (accountLabel.text != label)
            {
                accountLabel.text = label;
                // The state starts right after the label, whatever its length in this language.
                var corners = new Vector3[4];
                var panel = (RectTransform)accountBoxRect.parent;
                float labelLeft;
                accountLabel.rectTransform.GetWorldCorners(corners);
                labelLeft = panel.InverseTransformPoint(corners[0]).x - panel.rect.xMin;
                float labelWidth = accountLabel.GetPreferredValues(label).x * (accountLabel.rectTransform.lossyScale.x / panel.lossyScale.x);
                accountBoxRect.offsetMin = new Vector2(labelLeft + labelWidth + 14f, accountBoxRect.offsetMin.y);
            }
            string text = state + below;
            if (accountState.text != text) accountState.text = text;

            showsSignedIn = signedIn == true;
            string buttonText = showsSignedIn ? Text.SignOutButton : Text.SignInButton;
            if (buttonText == signInButtonText) return;
            signInButtonText = buttonText;
            foreach (var t in signInButton.GetComponentsInChildren<TMP_Text>(true)) t.text = buttonText;
        }

        private void SignIn()
        {
            PlaySound(Sounds.MainUIBaseButton);
            Plugin.SignedIn.Value = "unknown";
            Plugin.Player.SignIn();
            Flash(Text.SigningIn);
        }

        private void SignOut()
        {
            PlaySound(Sounds.MainUIBaseButton);
            Plugin.Player.SignOut();
            Plugin.SignedIn.Value = "no";
            Flash(Text.SignedOut);
        }
    }
}
