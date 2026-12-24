using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// Runs and talks to DiscoYTMusicHost.exe, the hidden WebView2 window that plays YouTube Music.
    /// <para>Protocol. To the host (stdin): one JSON command per line, <c>{"id", "cmd": "cdp|open|close|window|ping|quit", ...}</c>.
    /// From the host (stdout): frames of 1 type byte ('J' JSON, 'A' audio) + int32 little-endian length + payload.
    /// JSON frames are replies (with the command's id) or events (<c>ev</c>: ready, runtime-missing, error,
    /// window-closed, process-failed). Audio frames are 16-bit stereo PCM at 48 kHz.</para>
    /// </summary>
    internal sealed class HostProcess : IDisposable
    {
        private const byte FrameJson = (byte)'J';
        private const byte FrameAudio = (byte)'A';
        private const int MaxFrame = 64 * 1024 * 1024;

        private sealed class Pending
        {
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
            public object Result;
            public string Error;
        }

        /// <summary>A named WebView2 tab of the host, driven through the Chrome DevTools Protocol.</summary>
        private sealed class HostTab : IPage
        {
            private readonly HostProcess host;
            private readonly string name;

            public HostTab(HostProcess host, string name)
            {
                this.host = host;
                this.name = name;
            }

            public object Send(string method, string paramsJson = "{}", int timeoutMs = 10000) =>
                host.Call("{\"cmd\":\"cdp\",\"tab\":" + Json.Quote(name) + ",\"method\":" + Json.Quote(method) + ",\"params\":" + paramsJson + "}", timeoutMs);

            /// <summary>Runs JavaScript in the page and returns its value as text (scripts return JSON strings).</summary>
            public string Evaluate(string expression, bool awaitPromise = false, int timeoutMs = 10000)
            {
                string parameters = "{\"expression\":" + Json.Quote(expression) + ",\"returnByValue\":true,\"awaitPromise\":" + (awaitPromise ? "true" : "false") + "}";
                object response = Send("Runtime.evaluate", parameters, timeoutMs);
                object exception = Json.Get(response, "exceptionDetails");
                if (exception != null)
                    throw new InvalidOperationException("JS error: " + (Json.Str(Json.Get(exception, "exception"), "description") ?? Json.Str(exception, "text")));
                object value = Json.Get(Json.Get(response, "result"), "value");
                if (value is string text) return text;
                return value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
            }
        }

        private readonly Process process;
        private readonly Stream stdout;
        private readonly StreamWriter stdin;
        private readonly object writeLock = new object();
        private readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
        private readonly Action<string> log;
        private readonly Action<byte[], int> onAudio;
        private readonly ManualResetEvent readyOrFailed = new ManualResetEvent(false);
        private int nextId = 1;
        private volatile bool exited;

        public volatile string RuntimeVersion;
        public volatile bool RuntimeMissing;
        public volatile string StartError;

        /// <summary>The user closed the (sign-in) window. The host hides it instead of closing.</summary>
        public volatile bool WindowClosedByUser;

        public bool IsAlive => !exited && !process.HasExited;

        private HostProcess(Process process, Action<string> log, Action<byte[], int> onAudio)
        {
            this.process = process;
            this.log = log;
            this.onAudio = onAudio;
            stdout = process.StandardOutput.BaseStream;
            stdin = process.StandardInput;
            stdin.AutoFlush = true;
            new Thread(ReadLoop) { IsBackground = true, Name = "DiscoYTMusic-host" }.Start();
        }

        /// <summary>
        /// Starts the host and waits until its WebView2 is ready. If the WebView2 Runtime is missing, the returned
        /// host has <see cref="RuntimeMissing"/> set and has already exited.
        /// </summary>
        public static HostProcess Start(string exe, string profileDir, Action<string> log, Action<byte[], int> onAudio)
        {
            if (!File.Exists(exe)) throw new FileNotFoundException("Player program not found: " + exe);
            var startInfo = new ProcessStartInfo(exe, "--profile \"" + profileDir + "\" --parent " + Process.GetCurrentProcess().Id)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe),
                StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            };
            Win32.LockForeground(4000); // the new process must not take the foreground from the game
            var host = new HostProcess(Process.Start(startInfo), log, onAudio);
            if (!host.readyOrFailed.WaitOne(30000))
            {
                host.Dispose();
                throw new TimeoutException("The player program did not start.");
            }
            if (host.RuntimeMissing)
            {
                host.Dispose();
                return host;
            }
            if (host.StartError != null)
            {
                host.Dispose();
                throw new InvalidOperationException(host.StartError);
            }
            return host;
        }

        private void ReadLoop()
        {
            var header = new byte[5];
            var payload = new byte[64 * 1024]; // reused: audio arrives ~50 times a second
            try
            {
                while (ReadExactly(header, 5))
                {
                    int length = BitConverter.ToInt32(header, 1);
                    if (length < 0 || length > MaxFrame) break;
                    if (payload.Length < length) payload = new byte[length];
                    if (!ReadExactly(payload, length)) break;
                    if (header[0] == FrameAudio) onAudio?.Invoke(payload, length);
                    else if (header[0] == FrameJson) OnJson(Encoding.UTF8.GetString(payload, 0, length));
                }
            }
            catch (Exception e)
            {
                log("Player program connection error: " + e.Message);
            }
            exited = true;
            readyOrFailed.Set();
            lock (pending)
            {
                foreach (var call in pending.Values)
                {
                    call.Error = "player program exited";
                    call.Done.Set();
                }
                pending.Clear();
            }
        }

        private bool ReadExactly(byte[] buffer, int count)
        {
            for (int offset = 0; offset < count;)
            {
                int read = stdout.Read(buffer, offset, count - offset);
                if (read <= 0) return false;
                offset += read;
            }
            return true;
        }

        private void OnJson(string text)
        {
            object message;
            try { message = Json.Parse(text); }
            catch { return; }

            if (Json.Get(message, "id") is double id)
            {
                Pending call;
                lock (pending)
                {
                    if (pending.TryGetValue((int)id, out call)) pending.Remove((int)id);
                }
                if (call == null) return;
                if (Json.Bool(message, "ok")) call.Result = Json.Get(message, "result");
                else call.Error = Json.Str(message, "error") ?? "error";
                call.Done.Set();
                return;
            }

            switch (Json.Str(message, "ev"))
            {
                case "ready":
                    RuntimeVersion = Json.Str(message, "version");
                    readyOrFailed.Set();
                    break;
                case "runtime-missing":
                    RuntimeMissing = true;
                    readyOrFailed.Set();
                    break;
                case "error":
                    StartError = Json.Str(message, "message");
                    readyOrFailed.Set();
                    break;
                case "window-closed":
                    WindowClosedByUser = true;
                    break;
                case "log":
                    log(Json.Str(message, "message"));
                    break;
                case "process-failed":
                    log("WebView2 page process failed (" + Json.Str(message, "kind") + ")");
                    break;
            }
        }

        /// <summary>Sends a command (JSON object without "id") and waits for its reply.</summary>
        public object Call(string commandJsonWithoutId, int timeoutMs)
        {
            if (!IsAlive) throw new IOException("player program exited");
            var call = new Pending();
            int id;
            lock (pending)
            {
                id = nextId++;
                pending[id] = call;
            }
            string line = "{\"id\":" + id + "," + commandJsonWithoutId.Substring(1);
            lock (writeLock) stdin.WriteLine(line);
            if (!call.Done.WaitOne(timeoutMs))
            {
                lock (pending) pending.Remove(id);
                throw new TimeoutException("player program did not answer");
            }
            if (call.Error != null) throw new InvalidOperationException(call.Error);
            return call.Result;
        }

        public IPage Tab(string name) => new HostTab(this, name);

        public IPage OpenTab(string name, string url)
        {
            Call("{\"cmd\":\"open\",\"tab\":" + Json.Quote(name) + ",\"url\":" + Json.Quote(url) + "}", 20000);
            return Tab(name);
        }

        public void CloseTab(string name)
        {
            try { Call("{\"cmd\":\"close\",\"tab\":" + Json.Quote(name) + "}", 5000); } catch { }
        }

        /// <summary>
        /// Asks the host whether music.youtube.com can be reached. A host too old to know, or one that has exited,
        /// counts as online (a missing connection is not what failed then).
        /// </summary>
        public bool Ping()
        {
            try
            {
                return Json.Bool(Call("{\"cmd\":\"ping\"}", 12000), "online", def: true);
            }
            catch (Exception e)
            {
                return e.Message.Contains("unknown command") || !IsAlive;
            }
        }

        /// <summary>"show": the window comes up for the user (sign-in). "park": hidden again, off-screen.</summary>
        public void Window(string mode)
        {
            if (mode == "show") Win32.AllowForeground(process.Id);
            try { Call("{\"cmd\":\"window\",\"mode\":" + Json.Quote(mode) + "}", 5000); } catch { }
        }

        public void Dispose()
        {
            try
            {
                lock (writeLock) stdin.WriteLine("{\"cmd\":\"quit\"}");
            }
            catch { }
            try
            {
                if (!process.WaitForExit(3000)) process.Kill();
            }
            catch { }
        }
    }
}
