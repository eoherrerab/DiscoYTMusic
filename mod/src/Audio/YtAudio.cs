using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using UnityEngine;

namespace DiscoYTMusic
{
    /// <summary>
    /// Plays the audio captured from the player (16-bit stereo PCM at 48 kHz) from the game's process, so it is part of
    /// the game's sound (Discord and the Windows volume mixer see it as the game), with the game's Music and Master
    /// volume applied.
    /// <para>
    /// Output goes straight to Windows (<see cref="WaveOut"/>) from a dedicated thread that keeps ~0.2 s queued in
    /// Windows. Earlier versions fed Unity's audio thread, which waits for the mod's C# code; when the game pauses all
    /// C# code (garbage collection, frequent during loads and saves) that held up all of the game's sound. Queued
    /// audio keeps playing through those pauses. When Windows' default output device changes, playback pauses until the
    /// new device is ready and then moves to it (YtAudio.Output.cs).
    /// </para>
    /// <para>
    /// A ring buffer absorbs the uneven arrival of audio (bursts through the browser, the player process and a pipe):
    /// playback starts once 0.25 s is buffered, and only if more than 2 s piles up does it skip ahead. The browser and
    /// the sound card each keep their own time, so playback speed is nudged (at most 0.3 %, inaudible) by a PI
    /// controller to keep 0.25 s buffered; its integral part learns the actual clock difference. Samples are
    /// interpolated with a cubic (Catmull-Rom) curve.
    /// </para>
    /// <para>
    /// Controls answer at once: pause holds what is buffered (resuming continues seamlessly); next / previous /
    /// picking a song fade out and drop the rest of the old song (each chunk carries a counter that changes when the
    /// page's video loads or seeks, so old audio still on its way is recognised and dropped).
    /// </para>
    /// </summary>
    internal sealed partial class YtAudio : MonoBehaviour
    {
        public const int Rate = 48000;
        private const int Capacity = Rate * 6;              // ring buffer, frames (6 s)
        private const int MaxBuffered = Rate * 2;           // above 2 s buffered...
        private const int TargetBuffered = Rate * 6 / 10;   // ...skip ahead to 0.6 s
        private const int PrimeBuffered = Rate / 4;         // start (or restart) playing once 0.25 s is buffered...
        private const int MaxTargetBuffered = Rate * 3 / 4; // ...more after running dry, up to 0.75 s...
        private const int TargetStep = Rate * 15 / 100;     // ...0.15 s more each time...
        private const double CalmSeconds = 60;              // ...and back down 0.05 s at a time after a calm minute
        private const double ShrinkEverySeconds = 20;
        private static int targetBuffered = PrimeBuffered;
        private static double lastDryAt, lastTargetChangeAt;
        private const int BlockFrames = Rate / 50;          // one Windows block: 20 ms
        private const int Blocks = 10;                      // queued in Windows: up to 0.2 s (garbage collection pauses last ~0.12 s)
        private const double Proportional = 0.002;          // speed change per "100 % away from the target"
        private const double Integral = 1.5e-6;             // per block (20 ms): learns the drift in ~30 s
        private const double MaxDrift = 0.002;              // largest clock difference learned (0.2 %)
        private const double MaxRateAdjust = 0.003;         // total speed change, at most 0.3 %
        private const double LevelSmoothing = 0.01;         // per block (20 ms): averages over ~2 s
        private const float FadeStep = 1f / (Rate / 100f);  // fades take 10 ms
        private const double HoldAcceptSeconds = 0.5;       // after pause: audio still arriving from before it
        private const double TrackChangeWaitSeconds = 2;  // after next/previous: wait this long at most for the new song
        private const double DeviceCheckSeconds = 0.05;     // how often to look at the default device (watched 5 times a second)
        private const double DeviceSettleSeconds = 2;     // a new device must stay the default this long before playing on it
        private const int WarmUpBlocks = 25;                // then 0.5 s of silence while it wakes up...
        private const float SlowFadeStep = 1f / (Rate * 0.5f); // ...and the music comes in over 0.5 s

        // Ring buffer of stereo frames.
        private static readonly float[] Left = new float[Capacity];
        private static readonly float[] Right = new float[Capacity];
        private static readonly object Sync = new object();
        private static int readPos;
        private static int count;
        private static bool primed;
        private static double fraction; // position between two input frames when resampling
        private static double level;    // buffered frames, averaged (arrival comes in bursts)
        private static double drift;    // learned clock difference (kept across songs and pauses: it is the hardware's)

        // Controls
        private static volatile bool holding; // paused: keep the buffer, output silence
        private static bool resumeOnSound;    // holding until the page's sound comes back (see ReleaseWhenSoundArrives)
        private static double holdAcceptUntil;
        private static bool flushing;         // track change: fade out, then drop the old song
        private static int lastSeq = -1;      // counter of the last chunk received
        private static int dropSeq = -1;      // chunks with this counter belong to the old song
        private static double dropUntil;
        private static float gain;            // current fade gain (0-1)
        private static float fadeInStep = FadeStep;

        /// <summary>
        /// True while the output device is changing (headphones turned on or off, unplugged, picked in Windows): the
        /// controller pauses the song meanwhile, so nothing is missed and nothing plays on a device still connecting.
        /// </summary>
        public static volatile bool DeviceSettling;

        private static volatile float volume = 1f;    // game Music x Master
        private static volatile bool muted;           // game not focused (and it does not run in the background)
        private static volatile bool playing;

        // Diagnostics
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static int underruns;
        private static int skips;
        private static int outputStarved;     // Windows ran out of queued audio
        private static double worstWaitMs;    // longest gap between two turns of the output thread
        private static long lastWriteTicks;
        private static double worstArrivalGapMs;

        private static Thread outputThread;
        private static volatile bool outputRunning;

        private float nextReport;

        private static double Now => Clock.ElapsedTicks / (double)Stopwatch.Frequency;

        // ---------- Input (reader thread) ----------

        /// <summary>
        /// Appends a captured chunk: a 4-byte header (16-bit song counter) then int16 little-endian interleaved stereo.
        /// Called from the reader thread.
        /// </summary>
        public static void Write(byte[] chunk, int length)
        {
            if (!playing || length < 4) return; // nothing is listening (menus, loading screen): no need to keep it
            if (inputSuspended) return;          // the page is being replaced: whatever still comes is the old one
            int seq = chunk[0] | (chunk[1] << 8);
            int frames = (length - 4) / 4;
            double now = Now;
            lock (Sync)
            {
                if (lastWriteTicks != 0)
                    worstArrivalGapMs = Math.Max(worstArrivalGapMs, (Clock.ElapsedTicks - lastWriteTicks) * 1000.0 / Stopwatch.Frequency);
                lastWriteTicks = Clock.ElapsedTicks;
                lastSeq = seq;

                if (dropSeq >= 0)
                {
                    if (seq == dropSeq && now < dropUntil) return; // still the old song
                    dropSeq = -1;
                }
                if (holding && resumeOnSound)
                {
                    // Resuming after a pause: the paused page still sends silence; the first sound is the song going on.
                    if (IsSilent(chunk, length)) return;
                    TrimTrailingSilence();
                    holding = false;
                    resumeOnSound = false;
                }
                else if (holding && now > holdAcceptUntil) return;  // paused: the page sends silence now

                for (int i = 0; i < frames; i++)
                {
                    int o = 4 + 4 * i;
                    int write = (readPos + count) % Capacity;
                    Left[write] = (short)(chunk[o] | (chunk[o + 1] << 8)) / 32768f;
                    Right[write] = (short)(chunk[o + 2] | (chunk[o + 3] << 8)) / 32768f;
                    if (count < Capacity) count++;
                    else readPos = (readPos + 1) % Capacity; // full: drop the oldest frame
                }
                if (count > MaxBuffered && !holding)
                {
                    int skip = count - TargetBuffered;
                    readPos = (readPos + skip) % Capacity;
                    count -= skip;
                    skips++;
                }
            }
        }

        private static void ClearLocked()
        {
            readPos = 0;
            count = 0;
            primed = false;
            fraction = 0;
            level = 0;
        }

        // ---------- Controls (game thread) ----------

        /// <summary>YouTube Music starts sounding in the club.</summary>
        public void Play()
        {
            lock (Sync)
            {
                ClearLocked();
                holding = flushing = resumeOnSound = false;
                dropSeq = -1;
                gain = 0f;
                lastWriteTicks = 0;
            }
            ReadGameVolume();
            inputSuspended = false;
            playing = true;
            StartOutput();
        }

        /// <summary>Back to the game's music: stop and close the output.</summary>
        public void Stop()
        {
            if (!playing) return;
            LogReport("until it stopped");
            playing = false;
            StopOutput();
            DeviceSettling = false;
            OutputFailing = false;
            lock (Sync) ClearLocked();
        }

        /// <summary>Pause pressed: silent at once, keeping what is buffered so resuming continues seamlessly.</summary>
        public static void Hold()
        {
            lock (Sync)
            {
                holding = true;
                holdAcceptUntil = Now + HoldAcceptSeconds;
            }
        }

        internal static bool Holding => holding;

        /// <summary>YouTube Music is meant to be heard now: playing in the club, not paused (by the user or the mod).</summary>
        public static bool Wanted => playing && !holding;

        /// <summary>Music is coming out (buffered, playing, faded in at least partly).</summary>
        public static bool Sounding => playing && primed && !holding && !flushing && gain > 0f;

        /// <summary>
        /// How far what is heard trails the page: the buffered audio plus about half of Windows' queue.
        /// </summary>
        public static double DelaySeconds => playing ? (double)count / Rate + Blocks * BlockFrames / 2.0 / Rate : 0;

        /// <summary>Play pressed after a pause.</summary>
        public static void Release()
        {
            lock (Sync)
            {
                if (!holding) return;
                holding = false;
                resumeOnSound = false;
                TrimTrailingSilence();
            }
        }

        /// <summary>
        /// Resume asked of a paused page: keep silent until its sound actually arrives, then go on seamlessly from
        /// what was held (instead of playing the held part now and waiting, silent, for the page in the middle).
        /// </summary>
        public static void ReleaseWhenSoundArrives()
        {
            lock (Sync)
            {
                if (holding) resumeOnSound = true;
            }
        }

        /// <summary>
        /// Drops the silence the paused page sent before the hold stopped taking audio, so the song continues right
        /// where it stopped. Under <see cref="Sync"/>.
        /// </summary>
        private static void TrimTrailingSilence()
        {
            while (count > 0)
            {
                int last = (readPos + count - 1) % Capacity;
                if (Left[last] != 0f || Right[last] != 0f) break;
                count--;
            }
        }

        private static bool IsSilent(byte[] chunk, int length)
        {
            for (int i = 4; i < length; i++)
                if (chunk[i] != 0) return false;
            return true;
        }

        /// <summary>Next / previous / a song picked: fade out and drop what is left of the current song.</summary>
        private static volatile bool inputSuspended;

        /// <summary>
        /// The player page is about to be opened again (a song further down a long playlist, a renewed queue...): the
        /// old page keeps playing for a moment while it goes, so fade out now and take nothing until
        /// <see cref="ResumeInput"/> (the new page plays).
        /// </summary>
        public static void SuspendInput()
        {
            if (!playing) return;
            FlushForTrackChange();
            inputSuspended = true;
        }

        public static void ResumeInput()
        {
            if (!inputSuspended) return;
            lock (Sync) dropSeq = -1; // counters start again on the new page
            inputSuspended = false;
        }

        /// <summary>Changes with every track change asked for (next, previous, a song picked).</summary>
        public static volatile int TrackChanges;

        public static void FlushForTrackChange()
        {
            TrackChanges++;
            lock (Sync)
            {
                holding = resumeOnSound = false;
                flushing = true;
                dropSeq = lastSeq;
                dropUntil = Now + TrackChangeWaitSeconds;
            }
        }

        // ---------- Game side (volume, focus, reports) ----------

        private float nextVolumeRead;

        private void Update()
        {
            if (!playing) return;
            if (Time.unscaledTime >= nextVolumeRead)
            {
                nextVolumeRead = Time.unscaledTime + 0.1f;
                ReadGameVolume();
            }
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + 60f;
            LogReport("last minute");
        }

        /// <summary>The game's Music and Master sliders (mixer values in dB).</summary>
        private static void ReadGameVolume()
        {
            var am = AudioManager.Instance;
            if (am == null || am.mixer == null) return;
            float music = 0f, master = 0f;
            bool ok = am.mixer.GetFloat("MusicVolume", out music) & am.mixer.GetFloat("MasterVolume", out master);
            if (ok) volume = Mathf.Clamp01(Mathf.Pow(10f, music / 20f) * Mathf.Pow(10f, master / 20f));
        }

        /// <summary>Like the game's own sound: silent while unfocused if the game does not run in the background.</summary>
        private void OnApplicationFocus(bool focused) => muted = !focused && !Application.runInBackground;

        /// <summary>
        /// Logs (only if something happened) how often playback ran dry or skipped, whether Windows ran out of audio,
        /// the longest wait of the output thread, and the longest wait for audio from the player.
        /// </summary>
        internal static void LogReport(string period)
        {
            int dry, skipped, starved;
            double worstWait, worstArrival;
            lock (Sync)
            {
                dry = underruns;
                skipped = skips;
                starved = outputStarved;
                worstWait = worstWaitMs;
                worstArrival = worstArrivalGapMs;
                underruns = skips = outputStarved = 0;
                worstWaitMs = worstArrivalGapMs = 0;
            }
            if (dry == 0 && skipped == 0 && starved == 0 && worstWait < 150 && worstArrival < 300) return;
            Plugin.LogInfo("Audio " + period + ": ran dry " + dry + ", skipped ahead " + skipped
                + ", Windows ran out of audio " + starved + " time(s), longest output wait " + worstWait.ToString("0") + " ms"
                + ", longest wait for audio from the player " + worstArrival.ToString("0") + " ms (buffer kept "
                + (targetBuffered * 1000 / Rate) + " ms, clock difference "
                + (drift * 100).ToString("+0.000;-0.000", CultureInfo.InvariantCulture) + " %).");
        }
    }
}
