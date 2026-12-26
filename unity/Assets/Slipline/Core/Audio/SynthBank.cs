using System;

namespace Slipline.Core
{
    /// <summary>
    /// Procedural sounds, generated at startup: all but the engine, which is recorded (see SoundBank). The loops
    /// are seamless and are played back at a varying pitch:
    ///  - Tyre screech: a wavering tonal squeal over band-passed noise.
    ///  - Gravel: low rumble with stone crackle, for the grass and verge.
    ///  - Road: low-passed noise for tyre roar and wind at speed.
    /// Engine-free (float arrays), so the tests can render and check them.
    /// </summary>
    public static partial class SynthBank
    {
        public const int Rate = 44100;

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
