using System;

namespace Slipline.Core
{
    /// <summary>
    /// Procedural sound loops, generated at startup (no audio files to license or ship). Each loop is
    /// seamless and is played back at a varying pitch:
    ///  - Engine (two layers): firing pulses of a six-cylinder with exhaust resonances, a half-order
    ///    "burble" and per-firing variation, recorded at a low and a high firing frequency and
    ///    cross-faded by RPM, so neither layer is pitched far from where it was made.
    ///  - Tyre screech: a wavering tonal squeal over band-passed noise.
    ///  - Gravel: low rumble with stone crackle, for the grass and verge.
    ///  - Road: low-passed noise for tyre roar and wind at speed.
    /// Engine-free (float arrays), so the tests can render and check them.
    /// </summary>
    public static partial class SynthBank
    {
        public const int Rate = 44100;

        /// <summary>A car's engine loop, low (around 2300 rpm) or high (around 5600 rpm).</summary>
        public static float[] EngineLayer(EngineProfile e, bool high)
        {
            // the game's tone filter adds brightness with revs and throttle, so the loops stay warm:
            // a little rasp, resonances that rise only moderately in the high layer
            float k = high ? 1.15f : 1f;
            return Engine(high ? e.HighLayerHz : e.LowLayerHz, 2f, e.seed * 2 + (high ? 1 : 0),
                e.res1 * (high ? 1.35f : 1f), e.res2 * (high ? 1.3f : 1f),
                MathF.Min(0.3f, e.rasp * 0.6f * k), e.burble * (high ? 0.6f : 1f));
        }

        /// <summary>
        /// Periodic firing pulses: each firing excites two damped resonances (the exhaust), plus the
        /// firing fundamental and second harmonic, a half-order component (uneven cylinders) and a short
        /// noise burst. The loop holds a whole number of cycles of every component, so it repeats cleanly.
        /// </summary>
        static float[] Engine(float firingHz, float seconds, int seed, float res1, float res2, float noise, float burble)
        {
            int n = (int)(Rate * seconds);
            int period = (int)MathF.Round(Rate / firingHz);
            int cycles = n / period;
            n = cycles * period;
            if (cycles % 2 == 1) { cycles--; n = cycles * period; } // even, for the half-order component
            var rng = new Rng(seed);
            var amp = new float[cycles];
            var tone = new float[cycles];
            for (int i = 0; i < cycles; i++) { amp[i] = 0.75f + 0.5f * rng.Next(); tone[i] = 0.9f + 0.2f * rng.Next(); }
            var noiseBuf = new float[period * 2];
            var buf = new float[n];
            float T = period / (float)Rate;
            for (int i = 0; i < n; i++)
            {
                int k = i / period;
                float tau = (i - k * period) / (float)Rate;
                float v = 0f;
                // this firing and the tail of the previous one
                for (int back = 0; back < 2; back++)
                {
                    int c = ((k - back) % cycles + cycles) % cycles;
                    float t = tau + back * T;
                    float a = amp[c];
                    v += a * MathF.Exp(-t / (0.35f * T)) * MathF.Sin(2f * MathF.PI * res1 * tone[c] * t) * 0.55f;
                    v += a * MathF.Exp(-t / (0.22f * T)) * MathF.Sin(2f * MathF.PI * res2 * t) * 0.3f;
                    v += a * MathF.Exp(-t / (0.08f * T)) * (Hash(c * 7919 + (int)(t * Rate)) * 2f - 1f) * noise;
                }
                float ph = 2f * MathF.PI * (i / (float)period);
                v += 0.45f * MathF.Sin(ph) + 0.22f * MathF.Sin(2f * ph + 0.6f) + burble * MathF.Sin(0.5f * ph + 1.1f);
                buf[i] = v;
            }
            Normalize(buf, 0.85f);
            // start the loop half a cycle in, between firings, so the wrap point is a quiet stretch
            var rot = new float[n];
            int h = period / 2;
            for (int i = 0; i < n; i++) rot[i] = buf[(i + h) % n];
            return rot;
        }

        /// <summary>Tyre squeal: three wavering partials over band-passed noise.</summary>
        public static float[] Screech(int seed = 3)
        {
            int n = Rate * 2, fade = Rate / 4;
            var raw = new float[n + fade];
            var rng = new Rng(seed);
            var bp1 = Biquad.BandPass(1050f, 4f); var bp2 = Biquad.BandPass(1900f, 6f);
            double p1 = 0, p2 = 0, p3 = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float wob = 70f * MathF.Sin(2f * MathF.PI * 3.3f * t) + 40f * MathF.Sin(2f * MathF.PI * 7.1f * t + 1.3f) + 25f * MathF.Sin(2f * MathF.PI * 0.7f * t);
                p1 += 2 * Math.PI * (860f + wob) / Rate;
                p2 += 2 * Math.PI * (1690f + wob * 1.7f) / Rate;
                p3 += 2 * Math.PI * (2540f + wob * 2.4f) / Rate;
                float am = 0.75f + 0.25f * MathF.Sin(2f * MathF.PI * 11.5f * t);
                float tonal = (float)(0.5 * Math.Sin(p1) + 0.28 * Math.Sin(p2) + 0.12 * Math.Sin(p3)) * am;
                float w = rng.Next() * 2f - 1f;
                float nz = bp1.Process(w) * 1.6f + bp2.Process(w) * 1.1f;
                raw[i] = tonal * 0.38f + nz * 0.8f;
            }
            var buf = Loop(raw, n, fade);
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Gravel and grass: low rumble (brown noise, band-passed) with crackle from stones.</summary>
        public static float[] Gravel(int seed = 4)
        {
            int n = Rate * 2, fade = Rate / 4;
            var raw = new float[n + fade];
            var rng = new Rng(seed);
            var bp = Biquad.BandPass(170f, 1.2f); var hp = Biquad.BandPass(2200f, 1.5f);
            float brown = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float w = rng.Next() * 2f - 1f;
                brown = brown * 0.985f + w * 0.12f;
                float crackle = rng.Next() < 0.0035f ? (rng.Next() * 2f - 1f) * 3f : 0f;
                raw[i] = bp.Process(brown) * 2.2f + hp.Process(crackle + w * 0.05f) * 0.9f;
            }
            var buf = Loop(raw, n, fade);
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Bodywork along a wall: rough noise that makes the panels ring, in uneven gusts.</summary>
        public static float[] Scrape(int seed = 6)
        {
            int n = Rate * 2, fade = Rate / 4;
            var raw = new float[n + fade];
            var rng = new Rng(seed);
            float[] hz = { 340f, 610f, 1130f, 1870f, 2950f }, gain = { 1.2f, 1f, 0.9f, 0.6f, 0.35f };
            var ring = new Biquad[hz.Length];
            for (int k = 0; k < hz.Length; k++) ring[k] = Biquad.BandPass(hz[k], 5f + k);
            float gust = 0.6f, aim = 0.6f, lp = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                if (i % (Rate / 45) == 0) aim = 0.25f + 0.75f * rng.Next();
                gust += (aim - gust) * 0.004f;
                float w = rng.Next() * 2f - 1f;
                lp += (w - lp) * 0.35f;
                float rough = lp * gust, sum = rough * 0.5f;
                for (int k = 0; k < ring.Length; k++) sum += ring[k].Process(rough) * gain[k];
                raw[i] = sum;
            }
            var buf = Loop(raw, n, fade);
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Tyre roar and wind: low-passed noise with a slow swell.</summary>
        public static float[] Road(int seed = 5)
        {
            int n = Rate * 3, fade = Rate / 3;
            var raw = new float[n + fade];
            var rng = new Rng(seed);
            float lp1 = 0f, lp2 = 0f;
            var bp = Biquad.BandPass(420f, 0.9f);
            for (int i = 0; i < raw.Length; i++)
            {
                float w = rng.Next() * 2f - 1f;
                lp1 += (w - lp1) * 0.06f;
                lp2 += (lp1 - lp2) * 0.06f;
                float swell = 0.8f + 0.2f * MathF.Sin(2f * MathF.PI * 0.4f * i / Rate);
                raw[i] = (lp2 * 3f + bp.Process(w) * 0.5f) * swell;
            }
            var buf = Loop(raw, n, fade);
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Folds the extra <paramref name="fade"/> samples at the end over the start (equal power), so the loop has no seam.</summary>
        static float[] Loop(float[] raw, int n, int fade)
        {
            var buf = new float[n];
            Array.Copy(raw, buf, n);
            for (int i = 0; i < fade; i++)
            {
                float x = i / (float)fade;
                buf[i] = buf[i] * MathF.Sin(x * MathF.PI / 2f) + raw[n + i] * MathF.Cos(x * MathF.PI / 2f);
            }
            return buf;
        }

        /// <summary>Fades the last <paramref name="seconds"/> to silence, so a one-shot never ends with a click.</summary>
        static void FadeTail(float[] buf, float seconds = 0.06f)
        {
            int f = Math.Min(buf.Length, (int)(seconds * Rate));
            for (int i = 0; i < f; i++) buf[buf.Length - 1 - i] *= i / (float)f;
        }

        static void Normalize(float[] buf, float peak)
        {
            float m = 1e-6f;
            foreach (var v in buf) m = MathF.Max(m, MathF.Abs(v));
            float g = peak / m;
            for (int i = 0; i < buf.Length; i++) buf[i] *= g;
        }

        static float Hash(int x)
        {
            uint h = (uint)x * 2654435761u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>RBJ biquad band-pass (constant 0 dB peak gain).</summary>
        sealed class Biquad
        {
            float b0, b2, a1, a2, x1, x2, y1, y2;

            public static Biquad BandPass(float f, float q)
            {
                float w = 2f * MathF.PI * f / Rate, alpha = MathF.Sin(w) / (2f * q), a0 = 1f + alpha;
                return new Biquad { b0 = alpha / a0, b2 = -alpha / a0, a1 = -2f * MathF.Cos(w) / a0, a2 = (1f - alpha) / a0 };
            }

            public float Process(float x)
            {
                float y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }
    }
}
