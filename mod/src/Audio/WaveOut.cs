using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// Minimal Windows audio output (winmm waveOut): a queue of 16-bit stereo blocks at 48 kHz on the default device.
    /// The queued blocks live in unmanaged memory, so Windows keeps playing them even while the game's C# code is
    /// paused (garbage collection during loads and saves).
    /// </summary>
    internal sealed class WaveOut : IDisposable
    {
        private const uint WAVE_MAPPER = unchecked((uint)-1);
        private const uint CALLBACK_EVENT = 0x00050000;
        private const ushort WAVE_FORMAT_PCM = 1;
        private const int WHDR_DONE = 0x1;
        private const int HeaderSize = 48;       // WAVEHDR on 64-bit
        private const int FlagsOffset = 24;      // WAVEHDR.dwFlags

        [StructLayout(LayoutKind.Sequential)]
        private struct WaveFormatEx
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr handle, uint device, ref WaveFormatEx format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr handle);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr handle);

        private readonly IntPtr handle;
        private readonly IntPtr[] headers;
        private readonly IntPtr[] data;
        private readonly bool[] queued;
        private readonly int blockBytes;

        /// <summary>Signalled by Windows whenever a block finishes playing.</summary>
        public readonly AutoResetEvent BlockDone = new AutoResetEvent(false);

        public int Blocks => headers.Length;

        public WaveOut(int rate, int blocks, int framesPerBlock)
        {
            var format = new WaveFormatEx
            {
                wFormatTag = WAVE_FORMAT_PCM,
                nChannels = 2,
                nSamplesPerSec = (uint)rate,
                wBitsPerSample = 16,
                nBlockAlign = 4,
                nAvgBytesPerSec = (uint)rate * 4,
            };
            int result = waveOutOpen(out handle, WAVE_MAPPER, ref format, BlockDone.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (result != 0) throw new InvalidOperationException("waveOutOpen failed (" + result + ")");

            blockBytes = framesPerBlock * 4;
            headers = new IntPtr[blocks];
            data = new IntPtr[blocks];
            queued = new bool[blocks];
            for (int i = 0; i < blocks; i++)
            {
                data[i] = Marshal.AllocHGlobal(blockBytes);
                headers[i] = Marshal.AllocHGlobal(HeaderSize);
                for (int b = 0; b < HeaderSize; b += 8) Marshal.WriteInt64(headers[i], b, 0);
                Marshal.WriteIntPtr(headers[i], 0, data[i]);   // lpData
                Marshal.WriteInt32(headers[i], 8, blockBytes); // dwBufferLength
                Check(waveOutPrepareHeader(handle, headers[i], HeaderSize), "waveOutPrepareHeader");
            }
        }

        /// <summary>True if block <paramref name="i"/> can be filled (never queued, or Windows finished playing it).</summary>
        public bool IsFree(int i) => !queued[i] || (Marshal.ReadInt32(headers[i], FlagsOffset) & WHDR_DONE) != 0;

        /// <summary>Number of blocks Windows still has to play.</summary>
        public int QueuedCount()
        {
            int n = 0;
            for (int i = 0; i < headers.Length; i++)
                if (!IsFree(i)) n++;
            return n;
        }

        /// <summary>Copies a block of interleaved 16-bit samples into block <paramref name="i"/> and queues it.</summary>
        public void Queue(int i, short[] samples)
        {
            Marshal.Copy(samples, 0, data[i], blockBytes / 2);
            Check(waveOutWrite(handle, headers[i], HeaderSize), "waveOutWrite");
            queued[i] = true;
        }

        private static void Check(int result, string what)
        {
            if (result != 0) throw new InvalidOperationException(what + " failed (" + result + ")");
        }

        public void Dispose()
        {
            try { waveOutReset(handle); } catch { }
            for (int i = 0; i < headers.Length; i++)
            {
                try { waveOutUnprepareHeader(handle, headers[i], HeaderSize); } catch { }
            }
            try { waveOutClose(handle); } catch { }
            for (int i = 0; i < headers.Length; i++)
            {
                Marshal.FreeHGlobal(headers[i]);
                Marshal.FreeHGlobal(data[i]);
            }
            BlockDone.Dispose();
        }
    }
}
