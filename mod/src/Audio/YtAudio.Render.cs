using System;

namespace DiscoYTMusic
{
    /// <summary>
    /// Turns the ring buffer into blocks for the output: fades (pause, track change, new device), playback speed nudged
    /// to keep the buffer at its target (PI controller), and cubic interpolation between samples.
    /// </summary>
    internal sealed partial class YtAudio
    {
        /// <summary>
        /// The buffer kept (latency) adapts like a jitter buffer: it grows each time playback runs dry, and after a
        /// calm minute shrinks back step by step towards the usual 0.25 s. Under <see cref="Sync"/>.
        /// </summary>
        private static void AdaptTarget()
        {
            if (targetBuffered <= PrimeBuffered) return;
            double now = Now;
            if (now - lastDryAt < CalmSeconds || now - lastTargetChangeAt < ShrinkEverySeconds) return;
            targetBuffered = Math.Max(PrimeBuffered, targetBuffered - TargetStep / 3);
            lastTargetChangeAt = now;
        }

        /// <summary>Fills one block (interleaved stereo) from the ring buffer: fades, speed nudging, interpolation.</summary>
        private static void Render(float[] mix)
        {
            lock (Sync)
            {
                AdaptTarget();
                if (!primed && count >= targetBuffered && !holding && !flushing)
                {
                    primed = true;
                    level = count;
                }
                double step = 1.0;
                if (primed && !holding)
                {
                    // Above the target: play a touch faster; below: a touch slower.
                    level += (count - level) * LevelSmoothing;
                    double error = (level - targetBuffered) / targetBuffered;
                    drift = Math.Max(-MaxDrift, Math.Min(MaxDrift, drift + error * Integral));
                    step = 1.0 + Math.Max(-MaxRateAdjust, Math.Min(MaxRateAdjust, error * Proportional + drift));
                }
                float target = holding || flushing || !primed ? 0f : 1f;

                for (int f = 0; f < BlockFrames; f++)
                {
                    float left = 0f, right = 0f;
                    // While holding, keep the position once silent (nothing is consumed).
                    bool consume = primed && count >= 3 && !(holding && gain <= 0f);
                    if (consume)
                    {
                        int prev = (readPos + Capacity - 1) % Capacity;
                        int next = (readPos + 1) % Capacity;
                        int next2 = (readPos + 2) % Capacity;
                        float t = (float)fraction;
                        left = CatmullRom(Left[prev], Left[readPos], Left[next], Left[next2], t);
                        right = CatmullRom(Right[prev], Right[readPos], Right[next], Right[next2], t);
                        fraction += step;
                        int advance = (int)fraction;
                        fraction -= advance;
                        readPos = (readPos + advance) % Capacity;
                        count -= advance;
                    }
                    else if (primed && !holding && !flushing)
                    {
                        primed = false; // ran dry: wait for a little buffer before playing again
                        underruns++;
                        // Audio arrives more unevenly than the buffer allows (a busy page, e.g. shuffling a long
                        // playlist): keep more from now on.
                        if (targetBuffered < MaxTargetBuffered)
                            targetBuffered = Math.Min(MaxTargetBuffered, targetBuffered + TargetStep);
                        lastDryAt = lastTargetChangeAt = Now;
                    }

                    if (gain < target) gain = Math.Min(target, gain + fadeInStep);
                    else if (gain > target) gain = Math.Max(target, gain - FadeStep);
                    if (gain >= 1f) fadeInStep = FadeStep; // the slow fade-in after a device change applies once
                    mix[2 * f] = left * gain;
                    mix[2 * f + 1] = right * gain;

                    if (flushing && gain <= 0f)
                    {
                        // Faded out: drop the rest of the old song and wait for the new one.
                        ClearLocked();
                        flushing = false;
                        target = 0f;
                    }
                }
            }
        }

        /// <summary>Value between <paramref name="p1"/> and <paramref name="p2"/> at <paramref name="t"/> (0-1).</summary>
        private static float CatmullRom(float p0, float p1, float p2, float p3, float t) =>
            p1 + 0.5f * t * (p2 - p0 + t * (2f * p0 - 5f * p1 + 4f * p2 - p3 + t * (3f * (p1 - p2) + p3 - p0)));
    }
}
