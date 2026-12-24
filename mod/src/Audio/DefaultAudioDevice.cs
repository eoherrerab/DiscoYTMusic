using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// Watches which output device Windows has as default (IMMDeviceEnumerator), on its own thread, five times a second: the
    /// audio output moves to it when it changes, and the game's Sound options show its name. The COM objects are called
    /// through their vtables directly, which does not depend on Mono's COM interop.
    /// </summary>
    internal sealed class DefaultAudioDevice : IDisposable
    {
        /// <summary>Id of Windows' default output device (null: none, or not known yet).</summary>
        public static volatile string Id;
        /// <summary>Its name as Windows shows it, e.g. "Headphones (WH-1000XM4)" (null: none, or not known yet).</summary>
        public static volatile string Name;
        /// <summary>True once the first check has finished.</summary>
        public static volatile bool Known;

        private static long changedAt; // Stopwatch ticks of the last change after the first check (0: none yet)
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        /// <summary>Seconds since Windows' default output device last changed (infinity if it has not changed).</summary>
        public static double SecondsSinceChange
        {
            get
            {
                long at = Interlocked.Read(ref changedAt);
                return at == 0 ? double.PositiveInfinity : (Clock.ElapsedTicks - at) / (double)Stopwatch.Frequency;
            }
        }

        private static bool watching;
        private const int PollMs = 200; // a fraction of a millisecond of work each time

        /// <summary>Starts watching (once).</summary>
        public static void Watch()
        {
            if (watching) return;
            watching = true;
            new Thread(() =>
            {
                DefaultAudioDevice reader = null;
                try { reader = new DefaultAudioDevice(); }
                catch (Exception e) { Plugin.Log.LogWarning("Cannot read the audio output device: " + e.Message); return; }
                while (true)
                {
                    string id = reader.CurrentId();
                    if (id != Id || !Known)
                    {
                        string name = id != null ? reader.CurrentName() : null;
                        Name = name;
                        Id = id;
                        if (Known) Interlocked.Exchange(ref changedAt, Math.Max(1, Clock.ElapsedTicks));
                        Known = true;
                        Plugin.LogInfo("Audio output device: " + (name ?? (id == null ? "none" : "(unnamed)")) + ".");
                    }
                    Thread.Sleep(PollMs);
                }
            }) { IsBackground = true, Name = "DiscoYTMusic-device" }.Start();
        }

        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid IID_IMMDeviceEnumerator = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
        private const uint CLSCTX_ALL = 0x17;
        private const uint COINIT_MULTITHREADED = 0;
        private const int eRender = 0, eConsole = 0;

        // vtable slots (IUnknown 0-2; IMMDeviceEnumerator.GetDefaultAudioEndpoint 4; IMMDevice.GetId 5)
        private const int SlotRelease = 2;
        private const int SlotGetDefaultAudioEndpoint = 4;
        private const int SlotGetId = 5;
        private const int SlotOpenPropertyStore = 4;   // IMMDevice
        private const int SlotGetValue = 5;            // IPropertyStore
        private const ushort VT_LPWSTR = 31;
        // PKEY_Device_FriendlyName
        private static readonly Guid FriendlyNameFormat = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0");
        private const uint FriendlyNameId = 14;

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid fmtid;
            public uint pid;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDefaultFn(IntPtr self, int flow, int role, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetIdFn(IntPtr self, out IntPtr id);

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint coInit);
        [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr obj);
        [DllImport("ole32.dll")] private static extern void CoTaskMemFree(IntPtr p);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(IntPtr pv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OpenStoreFn(IntPtr self, int access, out IntPtr store);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetValueFn(IntPtr self, ref PropertyKey key, IntPtr value);

        private IntPtr enumerator;

        public DefaultAudioDevice()
        {
            CoInitializeEx(IntPtr.Zero, COINIT_MULTITHREADED); // already initialised is fine
            Guid clsid = CLSID_MMDeviceEnumerator, iid = IID_IMMDeviceEnumerator;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_ALL, ref iid, out enumerator);
            if (hr != 0) enumerator = IntPtr.Zero;
        }

        /// <summary>Id of the default output device, or null if there is none (or it cannot be read).</summary>
        public string CurrentId()
        {
            if (enumerator == IntPtr.Zero) return null;
            IntPtr device = IntPtr.Zero, id = IntPtr.Zero;
            try
            {
                if (Method<GetDefaultFn>(enumerator, SlotGetDefaultAudioEndpoint)(enumerator, eRender, eConsole, out device) != 0) return null;
                if (Method<GetIdFn>(device, SlotGetId)(device, out id) != 0) return null;
                return Marshal.PtrToStringUni(id);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (id != IntPtr.Zero) CoTaskMemFree(id);
                if (device != IntPtr.Zero) Method<ReleaseFn>(device, SlotRelease)(device);
            }
        }

        /// <summary>Name of the default output device as Windows shows it, or null.</summary>
        public string CurrentName()
        {
            if (enumerator == IntPtr.Zero) return null;
            IntPtr device = IntPtr.Zero, store = IntPtr.Zero, value = Marshal.AllocHGlobal(32);
            try
            {
                for (int i = 0; i < 32; i += 8) Marshal.WriteInt64(value, i, 0);
                if (Method<GetDefaultFn>(enumerator, SlotGetDefaultAudioEndpoint)(enumerator, eRender, eConsole, out device) != 0) return null;
                if (Method<OpenStoreFn>(device, SlotOpenPropertyStore)(device, 0 /* STGM_READ */, out store) != 0) return null;
                var key = new PropertyKey { fmtid = FriendlyNameFormat, pid = FriendlyNameId };
                if (Method<GetValueFn>(store, SlotGetValue)(store, ref key, value) != 0) return null;
                if ((ushort)Marshal.ReadInt16(value) != VT_LPWSTR) return null;
                return Marshal.PtrToStringUni(Marshal.ReadIntPtr(value, 8));
            }
            catch
            {
                return null;
            }
            finally
            {
                try { PropVariantClear(value); } catch { }
                Marshal.FreeHGlobal(value);
                if (store != IntPtr.Zero) Method<ReleaseFn>(store, SlotRelease)(store);
                if (device != IntPtr.Zero) Method<ReleaseFn>(device, SlotRelease)(device);
            }
        }

        private static T Method<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(obj);
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtable, slot * IntPtr.Size), typeof(T)) as T;
        }

        public void Dispose()
        {
            if (enumerator == IntPtr.Zero) return;
            try { Method<ReleaseFn>(enumerator, SlotRelease)(enumerator); } catch { }
            enumerator = IntPtr.Zero;
        }
    }
}
