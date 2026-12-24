using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DiscoYTMusicHost
{
    /// <summary>
    /// The mod's player: a WebView2 window kept off-screen (shown only for signing in) with one WebView2 per tab.
    /// Commands arrive as JSON lines on stdin; replies, events and captured audio leave as frames on stdout
    /// (1 type byte 'J' or 'A' + int32 little-endian length + payload). See HostProcess.cs in the mod.
    /// Running inside WebView2 (not a remote-debugging browser) is what lets Google sign-in work.
    /// </summary>
    internal sealed class HostForm : Form
    {
        /// <summary>Plays without a click and keeps playing while hidden (no throttling, sleeping tabs or efficiency mode).</summary>
        private const string BrowserArgs =
            "--autoplay-policy=no-user-gesture-required " +
            "--disable-features=msSleepingTabs,msEfficiencyMode,IntensiveWakeUpThrottling,CalculateNativeWinOcclusion," +
            // The page sends its audio to this program on 127.0.0.1 (see AudioSocket): no local-network blocking.
            "LocalNetworkAccessChecks,PrivateNetworkAccessSendPreflights,PrivateNetworkAccessRespectPreflightResults," +
            "BlockInsecurePrivateNetworkRequests " +
            "--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows";

        private const string MainTab = "main";
        private const byte FrameJson = (byte)'J';
        private const byte FrameAudio = (byte)'A';
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int GWL_EXSTYLE = -20;
        private static readonly Point Parked = new Point(-32000, -32000);

        private readonly string profileDir;
        private readonly int parentPid;
        private readonly Stream stdout = Console.OpenStandardOutput();
        private readonly object outLock = new object();
        private readonly Dictionary<string, WebView2> tabs = new Dictionary<string, WebView2>();
        private readonly System.Windows.Forms.Timer parentWatch = new System.Windows.Forms.Timer { Interval = 2000 };
        private CoreWebView2Environment environment;
        private AudioSocket audioSocket;
        private bool quitting;

        // Never steals the focus from the game, and stays out of Alt+Tab (tool window) while parked.
        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public HostForm(string profileDir, int parentPid)
        {
            this.profileDir = profileDir;
            this.parentPid = parentPid;
            Text = "Disco YT Music - YouTube Music";
            Icon = GameIcon(parentPid) ?? Icon; // the sign-in window shows the game's icon (taken from its exe, not shipped)
            ClientSize = new Size(1100, 800);
            StartPosition = FormStartPosition.Manual;
            Location = Parked;
            ShowInTaskbar = false;
            parentWatch.Tick += (s, e) =>
            {
                if (ParentGone()) Quit(); // the game closed or crashed
            };
            Load += async (s, e) => await Init();
            FormClosing += (s, e) =>
            {
                if (quitting) return;
                // The user closed the sign-in window: hide it again instead, and tell the mod.
                e.Cancel = true;
                Park();
                Event("{\"ev\":\"window-closed\"}");
            };
        }

        private async Task Init()
        {
            string version;
            try
            {
                version = CoreWebView2Environment.GetAvailableBrowserVersionString();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                Event("{\"ev\":\"runtime-missing\"}");
                Quit();
                return;
            }
            try
            {
                Directory.CreateDirectory(profileDir);
                environment = await CoreWebView2Environment.CreateAsync(null, profileDir, new CoreWebView2EnvironmentOptions(BrowserArgs));
                var main = await NewTab(MainTab);
                main.CoreWebView2.WebMessageReceived += OnPageMessage;
                await PresetCookieConsent(main.CoreWebView2);
                StartMemoryReports();
                try
                {
                    // The direct audio route: the page learns where to send its audio (each new document).
                    audioSocket = new AudioSocket(chunk => Write(FrameAudio, chunk));
                    await main.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                        "window.__dymAudioSocket = " + Quote(audioSocket.Url) + ";");
                }
                catch (Exception e)
                {
                    // Without it, the audio goes the page's own way (WebMessage), as before.
                    Log("Direct audio route unavailable: " + e.Message);
                }
                parentWatch.Start();
                new Thread(ReadCommands) { IsBackground = true, Name = "stdin" }.Start();
                Event("{\"ev\":\"ready\",\"version\":" + Quote(version) + "}");
            }
            catch (Exception e)
            {
                Event("{\"ev\":\"error\",\"message\":" + Quote(e.Message) + "}");
                Quit();
            }
        }

        private async Task<WebView2> NewTab(string name)
        {
            var view = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(view);
            view.SendToBack();
            await view.EnsureCoreWebView2Async(environment);
            var settings = view.CoreWebView2.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.IsStatusBarEnabled = false;
            // Nothing from the page reaches the speakers directly: the music only leaves through the audio capture
            // (into the game). Muting the tab silences its output, not the page's audio processing.
            view.CoreWebView2.IsMuted = true;
            view.CoreWebView2.NewWindowRequested += (s, e) =>
            {
                // Pop-ups (sign-in flows) open in the same view.
                e.Handled = true;
                view.CoreWebView2.Navigate(e.Uri);
            };
            view.CoreWebView2.SourceChanged += (s, e) =>
                Event("{\"ev\":\"nav\",\"tab\":" + Quote(name) + ",\"url\":" + Quote(view.CoreWebView2.Source) + "}");
            view.CoreWebView2.NavigationCompleted += (s, e) => DeclineCookieConsent(name, view.CoreWebView2);
            view.CoreWebView2.ProcessFailed += (s, e) =>
                Event("{\"ev\":\"process-failed\",\"tab\":" + Quote(name) + ",\"kind\":" + Quote(e.ProcessFailedKind.ToString()) + "}");
            tabs[name] = view;
            if (name == MainTab) view.BringToFront();
            return view;
        }

        // ---------- YouTube's cookie question (Europe and others) ----------
        // Before YouTube Music opens, YouTube may show a full page asking to accept or reject cookies. Nobody can
        // click it in this hidden browser, so: (1) the answer "reject all" (essential cookies only) is stored before
        // YouTube is first opened, so the page is not shown; (2) if it is shown anyway, it is declined by itself.
        // Only this program's own browser profile is concerned; sign-in and playback do not depend on it.

        // "SOCS" holds YouTube's consent answer; "CAI" is the "reject all" answer.
        private const string ConsentCookie = "SOCS";
        private const string ConsentRejectAll = "CAI";

        private async Task PresetCookieConsent(CoreWebView2 web)
        {
            try
            {
                var cookies = web.CookieManager;
                foreach (var existing in await cookies.GetCookiesAsync("https://music.youtube.com"))
                {
                    if (existing.Name == ConsentCookie || existing.Name == "CONSENT")
                    {
                        Log("Cookie consent: already answered in this profile (" + existing.Name + ").");
                        return;
                    }
                }
                var cookie = cookies.CreateCookie(ConsentCookie, ConsentRejectAll, ".youtube.com", "/");
                cookie.IsSecure = true;
                cookie.SameSite = CoreWebView2CookieSameSiteKind.Lax;
                cookie.Expires = DateTime.UtcNow.AddYears(1);
                cookies.AddOrUpdateCookie(cookie);
                Log("Cookie consent: answered in advance (essential cookies only).");
            }
            catch (Exception e)
            {
                Log("Cookie consent: could not answer in advance: " + e.Message);
            }
        }

        // The consent page has one form per answer; "reject all" is the one sending set_eom=true. Found by that,
        // not by its button text, so it works in every language.
        private const string DeclineConsentJs = @"(() => {
  const forms = Array.from(document.querySelectorAll('form'));
  const reject = forms.find(f => { const i = f.querySelector('input[name=""set_eom""]'); return i && i.value === 'true'; });
  if (!reject) return 'no reject-all form (' + forms.length + ' forms)';
  const button = reject.querySelector('button, input[type=""submit""]');
  if (button) button.click(); else reject.submit();
  return 'declined';
})()";

        private async void DeclineCookieConsent(string tab, CoreWebView2 web)
        {
            try
            {
                string url = web.Source ?? "";
                if (!url.StartsWith("https://consent.", StringComparison.OrdinalIgnoreCase)) return;
                string result = await web.ExecuteScriptAsync(DeclineConsentJs);
                Log("Cookie consent page on " + tab + " (" + url + "): " + result.Trim('"'));
            }
            catch (Exception e)
            {
                Log("Cookie consent page: could not decline: " + e.Message);
            }
        }

        // ---------- Memory use, for long sessions ----------
        // YouTube Music's page is known to grow over hours. Every few minutes the log gets how much memory this
        // browser uses (all its processes), so a long session shows whether it keeps growing.

        private const int FirstMemoryReportMs = 60 * 1000;
        private const int MemoryReportMs = 10 * 60 * 1000;
        private System.Windows.Forms.Timer memoryTimer;

        private void StartMemoryReports()
        {
            memoryTimer = new System.Windows.Forms.Timer { Interval = FirstMemoryReportMs };
            memoryTimer.Tick += (s, e) =>
            {
                memoryTimer.Interval = MemoryReportMs;
                ReportMemory();
            };
            memoryTimer.Start();
        }

        private void ReportMemory()
        {
            try
            {
                long total = 0, renderers = 0;
                int count = 0;
                var ids = new List<int> { Process.GetCurrentProcess().Id };
                var kinds = new Dictionary<int, CoreWebView2ProcessKind>();
                foreach (var info in environment.GetProcessInfos())
                {
                    ids.Add(info.ProcessId);
                    kinds[info.ProcessId] = info.Kind;
                }
                foreach (int id in ids)
                {
                    try
                    {
                        using (var process = Process.GetProcessById(id))
                        {
                            long bytes = process.PrivateMemorySize64;
                            total += bytes;
                            count++;
                            if (kinds.TryGetValue(id, out var kind) && kind == CoreWebView2ProcessKind.Renderer) renderers += bytes;
                        }
                    }
                    catch
                    {
                        // Gone in the meantime.
                    }
                }
                Log("Browser memory: " + total / (1024 * 1024) + " MB in " + count + " processes (pages: "
                    + renderers / (1024 * 1024) + " MB).");
            }
            catch (Exception e)
            {
                Log("Browser memory: could not be read: " + e.Message);
            }
        }

        private void Log(string message) => Event("{\"ev\":\"log\",\"message\":" + Quote(message) + "}");

        /// <summary>Captured audio from the page: "A" + base64 PCM, forwarded to the mod as an audio frame.</summary>
        private void OnPageMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message;
            try { message = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (message == null || message.Length < 2 || message[0] != 'A') return;
            try { Write(FrameAudio, Convert.FromBase64String(message.Substring(1))); }
            catch (FormatException) { }
        }

        // ---------- Commands ----------

        private void ReadCommands()
        {
            var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (MiniJson.Parse(line) is Dictionary<string, object> cmd)
                    BeginInvoke((Action)(async () => await HandleCommand(cmd)));
            }
            BeginInvoke(new Action(Quit)); // stdin closed: the game is gone
        }

        private async Task HandleCommand(Dictionary<string, object> cmd)
        {
            string Str(string key) => cmd.ContainsKey(key) ? cmd[key] as string : null;
            int id = cmd.ContainsKey("id") && cmd["id"] is double number ? (int)number : 0;
            string ok = "{\"id\":" + id + ",\"ok\":true,\"result\":{}}";
            try
            {
                switch (Str("cmd"))
                {
                    case "cdp": // Chrome DevTools Protocol call on a tab
                    {
                        if (!tabs.TryGetValue(Str("tab") ?? MainTab, out var view)) throw new InvalidOperationException("no such tab");
                        string parameters = cmd.ContainsKey("params") ? MiniJson.Write(cmd["params"]) : "{}";
                        string result = await view.CoreWebView2.CallDevToolsProtocolMethodAsync(Str("method"), parameters);
                        Event("{\"id\":" + id + ",\"ok\":true,\"result\":" + (string.IsNullOrEmpty(result) ? "{}" : result) + "}");
                        break;
                    }
                    case "open":
                    {
                        string name = Str("tab");
                        if (!tabs.TryGetValue(name, out var view)) view = await NewTab(name);
                        view.CoreWebView2.Navigate(Str("url") ?? "about:blank");
                        Event(ok);
                        break;
                    }
                    case "close":
                    {
                        string name = Str("tab");
                        if (name != MainTab && tabs.TryGetValue(name, out var view))
                        {
                            tabs.Remove(name);
                            Controls.Remove(view);
                            view.Dispose();
                        }
                        Event(ok);
                        break;
                    }
                    case "window":
                        if (Str("mode") == "show") ShowForUser();
                        else Park();
                        Event(ok);
                        break;
                    case "ping":
                    {
                        bool online = await Task.Run(() => CanReachYouTubeMusic());
                        Event("{\"id\":" + id + ",\"ok\":true,\"result\":{\"online\":" + (online ? "true" : "false") + "}}");
                        break;
                    }
                    case "quit":
                        Quit();
                        break;
                    default:
                        throw new InvalidOperationException("unknown command");
                }
            }
            catch (Exception e)
            {
                Event("{\"id\":" + id + ",\"ok\":false,\"error\":" + Quote(e.Message) + "}");
            }
        }

        /// <summary>True if music.youtube.com answers at all: any HTTP status counts, only no answer means offline.</summary>
        private static bool CanReachYouTubeMusic()
        {
            // No network at all (Wi-Fi off, cable out): known at once, no need to wait for a request to time out.
            try { if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return false; } catch { }
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                var request = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/");
                request.Method = "HEAD";
                request.Timeout = 5000;
                request.AllowAutoRedirect = false;
                using (request.GetResponse()) { }
                return true;
            }
            catch (WebException e)
            {
                return e.Response != null;
            }
            catch
            {
                return false;
            }
        }

        // ---------- Window ----------

        /// <summary>For signing in: maximized, so the page and the window's [X] are on screen whatever the size or DPI.</summary>
        private void ShowForUser()
        {
            SetToolWindow(false);
            ShowInTaskbar = true;
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            if (tabs.ContainsKey(MainTab)) tabs[MainTab].BringToFront();
            Show();
            WindowState = FormWindowState.Maximized;
            Activate();
        }

        /// <summary>Back off-screen, out of the taskbar, and the foreground handed back to the game.</summary>
        private void Park()
        {
            if (ShowInTaskbar && parentPid > 0) AllowSetForegroundWindow(parentPid);
            ShowInTaskbar = false;
            SetToolWindow(true);
            WindowState = FormWindowState.Normal; // a maximized window ignores Location
            Location = Parked;
        }

        private void SetToolWindow(bool tool)
        {
            int style = GetWindowLong(Handle, GWL_EXSTYLE);
            SetWindowLong(Handle, GWL_EXSTYLE, tool ? style | WS_EX_TOOLWINDOW : style & ~WS_EX_TOOLWINDOW);
        }

        private bool ParentGone()
        {
            if (parentPid <= 0) return false;
            try { return Process.GetProcessById(parentPid).HasExited; }
            catch { return true; }
        }

        private void Quit()
        {
            if (quitting) return;
            quitting = true;
            try
            {
                foreach (var view in tabs.Values) view.Dispose();
            }
            catch { }
            Application.Exit();
        }

        // ---------- Output ----------

        private void Write(byte type, byte[] payload)
        {
            lock (outLock)
            {
                try
                {
                    stdout.WriteByte(type);
                    stdout.Write(BitConverter.GetBytes(payload.Length), 0, 4);
                    stdout.Write(payload, 0, payload.Length);
                    stdout.Flush();
                }
                catch (IOException)
                {
                    BeginInvoke(new Action(Quit)); // the game is gone
                }
            }
        }

        private void Event(string json) => Write(FrameJson, Encoding.UTF8.GetBytes(json));

        private static string Quote(string s) => MiniJson.Write(s ?? "");

        /// <summary>The icon of the game's executable (the process that started this one), or null.</summary>
        private static Icon GameIcon(int processId)
        {
            if (processId <= 0) return null;
            IntPtr process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (process == IntPtr.Zero) return null;
            try
            {
                // Works whatever the bitness of the game and this process (Process.MainModule does not).
                var path = new StringBuilder(1024);
                int size = path.Capacity;
                if (!QueryFullProcessImageName(process, 0, path, ref size)) return null;
                return Icon.ExtractAssociatedIcon(path.ToString());
            }
            catch
            {
                return null;
            }
            finally
            {
                CloseHandle(process);
            }
        }

        private const int ProcessQueryLimitedInformation = 0x1000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    }
}
