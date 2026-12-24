using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace DiscoYTMusic
{
    /// <summary>Windows helpers: keeping the game in the foreground, and finding the WebView2 runtime.</summary>
    internal static class Win32
    {
        /// <summary>Registry key name of the Evergreen WebView2 Runtime under EdgeUpdate\Clients.</summary>
        private const string WebView2ClientId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

        private const int SW_RESTORE = 9;
        private const uint LSFW_LOCK = 1;
        private const uint LSFW_UNLOCK = 2;

        private static IntPtr gameWindow;

        internal static IntPtr GameWindow => gameWindow;

        /// <summary>Remembers the game's window. Call from the game's main thread once the window exists.</summary>
        public static void RememberGameWindow()
        {
            try { gameWindow = Process.GetCurrentProcess().MainWindowHandle; } catch { }
        }

        /// <summary>Gives the foreground back to the game window, restoring it if it got minimized.</summary>
        public static void FocusGame()
        {
            try
            {
                IntPtr window = gameWindow != IntPtr.Zero ? gameWindow : Process.GetCurrentProcess().MainWindowHandle;
                if (window == IntPtr.Zero) return;
                if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
                SetForegroundWindow(window);
            }
            catch { }
        }

        public static bool GameMinimized()
        {
            try { return gameWindow != IntPtr.Zero && IsIconic(gameWindow); }
            catch { return false; }
        }

        /// <summary>
        /// Stops other programs from taking the foreground for a while (only works while the game has it). Used while
        /// the player process starts, so its window cannot push the game to the background.
        /// </summary>
        public static void LockForeground(int milliseconds)
        {
            try
            {
                LockSetForegroundWindow(LSFW_LOCK);
                new Thread(() =>
                {
                    Thread.Sleep(milliseconds);
                    LockSetForegroundWindow(LSFW_UNLOCK);
                }) { IsBackground = true }.Start();
            }
            catch { }
        }

        /// <summary>Lets another process (the player, for the sign-in window) bring its window to the front.</summary>
        public static void AllowForeground(int processId)
        {
            try { AllowSetForegroundWindow(processId); } catch { }
        }

        /// <summary>Version of the installed Evergreen WebView2 Runtime, or null if it is not installed.</summary>
        public static string WebView2Version()
        {
            var locations = new[]
            {
                new { Hive = Registry.LocalMachine, Path = @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + WebView2ClientId },
                new { Hive = Registry.LocalMachine, Path = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + WebView2ClientId },
                new { Hive = Registry.CurrentUser, Path = @"Software\Microsoft\EdgeUpdate\Clients\" + WebView2ClientId },
            };
            foreach (var location in locations)
            {
                try
                {
                    using (var key = location.Hive.OpenSubKey(location.Path))
                    {
                        var version = key?.GetValue("pv") as string;
                        if (!string.IsNullOrEmpty(version) && version != "0.0.0.0") return version;
                    }
                }
                catch { }
            }
            return null;
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool LockSetForegroundWindow(uint code);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    }
}
