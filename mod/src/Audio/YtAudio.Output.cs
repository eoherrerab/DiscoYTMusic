using System;
using System.Threading;

namespace DiscoYTMusic
{
    /// <summary>
    /// The output thread: keeps Windows' queue (<see cref="WaveOut"/>) filled with rendered blocks, and follows
    /// Windows' default output device (waits for a new one to settle, wakes it with silence, then fades in).
    /// </summary>
    internal sealed partial class YtAudio
    {
        private static void StartOutput()
        {
            if (outputRunning) return;
            outputRunning = true;
            outputThread = new Thread(OutputLoop) { IsBackground = true, Name = "DiscoYTMusic-audio", Priority = ThreadPriority.Highest };
            outputThread.Start();
        }

        private static void StopOutput()
        {
            outputRunning = false;
            outputThread?.Join(1000);
            outputThread = null;
        }

        private const int FailuresBeforeSlowRetry = 3;
        private static int failures;

        /// <summary>The output device keeps failing to open (e.g. held in exclusive mode by another program).</summary>
        public static volatile bool OutputFailing;

        private static void OutputLoop()
        {
            var mix = new float[BlockFrames * 2];
            var pcm = new short[BlockFrames * 2];
            bool settle = false; // the device changed or failed: wait for the new one before playing on it
            while (outputRunning)
            {
                WaveOut device = null;
                try
                {
                    if (settle && !WaitForSettledDevice()) break;
                    string openedOn = DefaultAudioDevice.Id;
                    device = new WaveOut(Rate, Blocks, BlockFrames);
                    if (failures > 0)
                    {
                        if (failures >= FailuresBeforeSlowRetry) Plugin.LogInfo("Audio output: the device can be used again.");
                        failures = 0;
                        OutputFailing = false;
                    }
                    if (settle)
                    {
                        WarmUp(device);
                        settle = false;
                        DeviceSettling = false;
                        Plugin.LogInfo("Audio output: playing on " + (DefaultAudioDevice.Name ?? "the default device") + ".");
                    }
                    if (PlayUntilDeviceChanges(device, openedOn, mix, pcm))
                    {
                        Plugin.LogInfo("Audio output: Windows' default device changed; waiting for it to settle.");
                        DeviceSettling = true;
                        settle = true;
                    }
                }
                catch (Exception e)
                {
                    // The device went away (unplugged, turned off), or cannot be opened (another program holds it in
                    // exclusive mode): wait for a device; after a few failures, try every few seconds and say so.
                    failures++;
                    if (failures == 1) Plugin.Log.LogWarning("Audio output: " + e.Message + "; waiting for a device.");
                    if (failures == FailuresBeforeSlowRetry)
                        Plugin.Log.LogWarning("Audio output: the device still cannot be used; trying again every few seconds.");
                    OutputFailing = failures >= FailuresBeforeSlowRetry;
                    DeviceSettling = true;
                    settle = true;
                    Thread.Sleep(OutputFailing ? 5000 : 200);
                }
                finally
                {
                    device?.Dispose();
                }
            }
        }

        /// <summary>
        /// Keeps the device's queue full until the output stops (false) or Windows' default device is no longer the one
        /// it was opened on (true): then the output moves to it rather than relying on Windows to move it.
        /// </summary>
        private static bool PlayUntilDeviceChanges(WaveOut device, string openedOn, float[] mix, short[] pcm)
        {
            double lastTurn = 0, nextDeviceCheck = Now + DeviceCheckSeconds;
            while (outputRunning)
            {
                double now = Now;
                if (now >= nextDeviceCheck)
                {
                    nextDeviceCheck = now + DeviceCheckSeconds;
                    string current = DefaultAudioDevice.Id;
                    if (openedOn == null) openedOn = current; // not known yet when opened
                    else if (current != null && current != openedOn) return true;
                }
                if (lastTurn > 0) worstWaitMs = Math.Max(worstWaitMs, (now - lastTurn) * 1000.0);
                lastTurn = now;
                if (device.QueuedCount() == 0 && primed) outputStarved++;

                for (int i = 0; i < device.Blocks; i++)
                {
                    if (!device.IsFree(i)) continue;
                    Render(mix);
                    ToPcm(mix, pcm, muted ? 0f : volume);
                    device.Queue(i, pcm);
                }
                device.BlockDone.WaitOne(30);
            }
            return false;
        }

        /// <summary>Float samples to 16-bit, with the game's volume applied.</summary>
        private static void ToPcm(float[] mix, short[] pcm, float gainNow)
        {
            for (int s = 0; s < pcm.Length; s++)
            {
                float x = mix[s] * gainNow;
                pcm[s] = (short)(x >= 1f ? 32767 : x <= -1f ? -32767 : x * 32767f);
            }
        }

        /// <summary>
        /// A new device gets 0.5 s of silence first (Bluetooth headphones often swallow the first moment, and set their
        /// volume meanwhile); then the music fades in slowly.
        /// </summary>
        private static void WarmUp(WaveOut device)
        {
            var silence = new short[BlockFrames * 2];
            for (int queued = 0; queued < WarmUpBlocks && outputRunning;)
            {
                for (int i = 0; i < device.Blocks && queued < WarmUpBlocks; i++)
                    if (device.IsFree(i)) { device.Queue(i, silence); queued++; }
                device.BlockDone.WaitOne(30);
            }
            lock (Sync)
            {
                gain = 0f;
                fadeInStep = SlowFadeStep;
            }
        }

        /// <summary>
        /// Waits until Windows' default output device has stayed the same for <see cref="DeviceSettleSeconds"/>.
        /// False if the output was stopped meanwhile.
        /// </summary>
        private static bool WaitForSettledDevice()
        {
            string seen = DefaultAudioDevice.Id;
            double since = Now;
            while (outputRunning)
            {
                string id = DefaultAudioDevice.Id;
                if (id != seen)
                {
                    seen = id;
                    since = Now;
                }
                else if (id != null && Now - since >= DeviceSettleSeconds)
                {
                    return true;
                }
                Thread.Sleep(50);
            }
            return false;
        }
    }
}
