using System;
using System.IO;
using Enums;

namespace DiscoYTMusic
{
    /// <summary>The Activity log rows: the CSV log on or off, and its folder.</summary>
    internal sealed partial class OptionsTab
    {
        private void ToggleLog()
        {
            pendingLogOn = !pendingLogOn;
            RefreshLog();
            UpdateSaveButton();
        }

        private void RefreshLog()
        {
            logEnabledLabel.text = pendingLogOn ? Text.On : Text.Off;
            string folder = pendingLogFolder.Length == 0 ? string.Format(Text.LogDefaultFolder, ActivityLog.DefaultFolder) : pendingLogFolder;
            string text = Text.RowLogFolder + ":  " + folder;
            if (logFolderLabel.text != text) logFolderLabel.text = text;
        }

        private void PickLogFolder()
        {
            PlaySound(Sounds.MainUIBaseButton);
            FolderPicker.Show(Text.PickFolderTitle, ActivityLog.FolderOrDefault(pendingLogFolder));
        }

        private void DefaultLogFolder()
        {
            PlaySound(Sounds.MainUIBaseButton);
            pendingLogFolder = "";
            RefreshLog();
            UpdateSaveButton();
        }

        /// <summary>Takes the folder picked in Windows' dialog, once it closes, if the mod can write there.</summary>
        private void TakePickedFolder()
        {
            if (!FolderPicker.TryTake(out string folder) || string.IsNullOrEmpty(folder)) return;
            try
            {
                string probe = Path.Combine(folder, ".discoytmusic-write-test");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Log folder not writable (" + folder + "): " + e.Message);
                Flash(Text.FolderNotWritable);
                return;
            }
            bool isDefault = string.Equals(Path.GetFullPath(folder).TrimEnd('\\', '/'),
                Path.GetFullPath(ActivityLog.DefaultFolder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            pendingLogFolder = isDefault ? "" : folder;
            RefreshLog();
            UpdateSaveButton();
        }
    }
}
