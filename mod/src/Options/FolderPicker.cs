using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// Windows' own "Select folder" dialog (IFileOpenDialog), shown on its own thread so the game keeps running.
    /// The COM object is called through its vtable directly, which does not depend on Mono's COM interop.
    /// </summary>
    internal static class FolderPicker
    {
        public static volatile bool Open;
        private static volatile string result;
        private static volatile bool done;

        /// <summary>Opens the dialog (if not already open). Poll <see cref="TryTake"/> for the answer.</summary>
        public static void Show(string title, string initialFolder)
        {
            if (Open) return;
            Open = true;
            done = false;
            result = null;
            IntPtr owner = Win32.GameWindow;
            var thread = new Thread(() =>
            {
                try { result = Run(owner, title, initialFolder); }
                catch (Exception e) { Plugin.Log.LogWarning("Folder dialog failed: " + e.Message); }
                finally
                {
                    done = true;
                    Open = false;
                }
            }) { IsBackground = true, Name = "DiscoYTMusic-folder" };
            try { thread.SetApartmentState(ApartmentState.STA); } catch { }
            thread.Start();
        }

        /// <summary>True once the dialog has closed; <paramref name="folder"/> is null if it was cancelled.</summary>
        public static bool TryTake(out string folder)
        {
            folder = null;
            if (!done) return false;
            done = false;
            folder = result;
            return true;
        }

        // ---------- COM plumbing ----------

        private static readonly Guid CLSID_FileOpenDialog = new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
        private static readonly Guid IID_IFileOpenDialog = new Guid("d57c7288-d4ad-4768-be02-9d969532d960");
        private static readonly Guid IID_IShellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");

        private const uint COINIT_APARTMENTTHREADED = 2;
        private const uint CLSCTX_INPROC_SERVER = 1;
        private const uint FOS_PICKFOLDERS = 0x20;
        private const uint FOS_FORCEFILESYSTEM = 0x40;
        private const uint FOS_PATHMUSTEXIST = 0x800;
        private const uint SIGDN_FILESYSPATH = 0x80058000;

        // vtable slots (IUnknown 0-2, IModalWindow 3, IFileDialog 4-26, IShellItem 3-7)
        private const int SlotRelease = 2;
        private const int SlotShow = 3;
        private const int SlotSetOptions = 9;
        private const int SlotGetOptions = 10;
        private const int SlotSetFolder = 12;
        private const int SlotSetTitle = 17;
        private const int SlotGetResult = 20;
        private const int SlotGetDisplayName = 5;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseFn(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ShowFn(IntPtr self, IntPtr owner);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetUIntFn(IntPtr self, uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetUIntFn(IntPtr self, out uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetPtrFn(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetPtrFn(IntPtr self, out IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate int SetStrFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetNameFn(IntPtr self, uint sigdn, out IntPtr name);

        [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved, uint coinit);
        [DllImport("ole32.dll")] private static extern void CoUninitialize();
        [DllImport("ole32.dll")] private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr instance);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IntPtr item);

        private static T Slot<T>(IntPtr obj, int index) where T : class
        {
            IntPtr vtable = Marshal.ReadIntPtr(obj);
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtable, index * IntPtr.Size), typeof(T)) as T;
        }

        private static void Release(IntPtr obj)
        {
            if (obj != IntPtr.Zero) Slot<ReleaseFn>(obj, SlotRelease)(obj);
        }

        private static string Run(IntPtr owner, string title, string initialFolder)
        {
            int init = CoInitializeEx(IntPtr.Zero, COINIT_APARTMENTTHREADED);
            IntPtr dialog = IntPtr.Zero, startFolder = IntPtr.Zero, picked = IntPtr.Zero;
            try
            {
                var clsid = CLSID_FileOpenDialog;
                var iid = IID_IFileOpenDialog;
                Check(CoCreateInstance(ref clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, ref iid, out dialog), "CoCreateInstance");
                Check(Slot<GetUIntFn>(dialog, SlotGetOptions)(dialog, out uint options), "GetOptions");
                Check(Slot<SetUIntFn>(dialog, SlotSetOptions)(dialog, options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST), "SetOptions");
                Slot<SetStrFn>(dialog, SlotSetTitle)(dialog, title);
                if (!string.IsNullOrEmpty(initialFolder) && Directory.Exists(initialFolder))
                {
                    var itemIid = IID_IShellItem;
                    if (SHCreateItemFromParsingName(initialFolder, IntPtr.Zero, ref itemIid, out startFolder) == 0)
                        Slot<SetPtrFn>(dialog, SlotSetFolder)(dialog, startFolder);
                }
                if (Slot<ShowFn>(dialog, SlotShow)(dialog, owner) != 0) return null; // cancelled (0x800704C7) or failed
                Check(Slot<GetPtrFn>(dialog, SlotGetResult)(dialog, out picked), "GetResult");
                Check(Slot<GetNameFn>(picked, SlotGetDisplayName)(picked, SIGDN_FILESYSPATH, out IntPtr name), "GetDisplayName");
                try { return Marshal.PtrToStringUni(name); }
                finally { Marshal.FreeCoTaskMem(name); }
            }
            finally
            {
                Release(picked);
                Release(startFolder);
                Release(dialog);
                if (init >= 0) CoUninitialize();
            }
        }

        private static void Check(int hresult, string what)
        {
            if (hresult < 0) throw new Exception(what + " failed (0x" + hresult.ToString("X8") + ")");
        }
    }
}
