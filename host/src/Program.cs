using System;
using System.Windows.Forms;

namespace DiscoYTMusicHost
{
    /// <summary>
    /// The hidden YouTube Music player started by the mod: a WebView2 window (<see cref="HostForm"/>) driven by the
    /// mod over standard input and output.
    /// </summary>
    internal static class Program
    {
        /// <summary>Usage: DiscoYTMusicHost.exe --profile "folder" --parent processId (started by the mod, not by hand).</summary>
        [STAThread]
        private static int Main(string[] args)
        {
            string profileDir = null;
            int parentPid = 0;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--profile") profileDir = args[i + 1];
                if (args[i] == "--parent") int.TryParse(args[i + 1], out parentPid);
            }
            if (profileDir == null)
            {
                MessageBox.Show("This program is part of the Disco YT Music mod and is started by the game.", "Disco YT Music");
                return 1;
            }
            Application.EnableVisualStyles();
            Application.Run(new HostForm(profileDir, parentPid));
            return 0;
        }
    }
}
