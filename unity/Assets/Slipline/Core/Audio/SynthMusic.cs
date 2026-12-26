using System;

namespace Slipline.Core
{
    /// <summary>
    /// Original music for the menus, sequenced and synthesised in code: a calm loop in A minor over the
    /// progression Am, F, C, G. Every note's tail wraps round to the start, so it repeats without a seam.
    /// Mono at <see cref="MusicRate"/> to keep generation and memory small. There is no music while driving.
    /// Also the UI click sounds.
    /// </summary>
    public static partial class SynthBank
    {
        public const int MusicRate = 22050;

        static readonly int[] Roots = { 45, 41, 48, 43 };                 // A2 F2 C3 G2
        static readonly int[][] Triads = { new[] { 57, 60, 64 }, new[] { 57, 60, 65 }, new[] { 55, 60, 64 }, new[] { 55, 59, 62 } };

        static float Midi(int m) => 440f * MathF.Pow(2f, (m - 69) / 12f);

        /// <summary>Calm loop for the menus: pads, a soft bass, an echoing arpeggio and a light shaker. 8 bars at 92 BPM.</summary>
        public static float[] MenuMusic()
        {
            const int Bars = 8;
            int step = (int)MathF.Round(MusicRate * 60f / 92f / 4f); // a sixteenth, in samples
            int L = step * 16 * Bars;
            var mix = new float[L];
            var arp = new float[L];
            var rng = new Rng(78);

            for (int bar = 0; bar < Bars; bar++)
            {
                int ch = (bar / 2) % 4;                       // two bars per chord
                int barStart = bar * 16 * step;
                int[] t = Triads[ch];
                if (bar % 2 == 0)                             // pads and bass: held for both bars
                {
                    foreach (int m in t) Pad(mix, barStart, 32 * step, Midi(m), 0.22f);
                    Bass(mix, barStart, 30 * step, Midi(Roots[ch]), 0.34f);
                }
                // arpeggio over the chord, an octave up
                int[] pattern = { t[0], t[1], t[2], t[0] + 12, t[2], t[1], t[0] + 12, t[1] + 12 };
                for (int e = 0; e < pattern.Length; e++)
                    Pluck(arp, barStart + 2 * e * step, (int)(step * 3.2f), Midi(pattern[e] + 12), 0.17f);
                for (int s = 2; s < 16; s += 4) Hat(mix, barStart + s * step, 0.07f, 0.06f, rng);
            }

            // echo on the arpeggio (dotted eighth), wrapping round the loop
            int d = step * 3;
            for (int i = 0; i < L; i++)
                mix[i] += arp[i] + arp[(i - d + L) % L] * 0.4f + arp[(i - 2 * d + L) % L] * 0.16f;
            for (int i = 0; i < L; i++) mix[i] = MathF.Tanh(mix[i] * 1.2f);
            Normalize(mix, 0.8f);
            return mix;
        }

        // ---- instruments (each writes into the loop with wrap-around) ----

        /// <summary>Warm pad: three detuned saws, low-passed, slow attack and release.</summary>
        static void Pad(float[] buf, int start, int len, float hz, float amp)
        {
            int R = MusicRate, L = buf.Length, rel = R / 2;
            float[] det = { 0.995f, 1f, 1.006f };
            double p0 = 0.1, p1 = 0.4, p2 = 0.7;
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < len + rel; i++)
            {
                float t = i / (float)R;
                float env = MathF.Min(1f, t / 0.6f) * (i < len ? 1f : 1f - (i - len) / (float)rel);
                p0 += hz * det[0] / R; p1 += hz * det[1] / R; p2 += hz * det[2] / R;
                float saw = (float)((p0 - Math.Floor(p0)) + (p1 - Math.Floor(p1)) + (p2 - Math.Floor(p2))) * 2f / 3f - 1f;
                float cut = 0.07f + 0.03f * MathF.Sin(2f * MathF.PI * 0.25f * t);
                lp += (saw - lp) * cut; lp2 += (lp - lp2) * cut;
                buf[(start + i) % L] += lp2 * env * amp;
            }
        }

        /// <summary>Bass: saw plus sine sub, plucky filter.</summary>
        static void Bass(float[] buf, int start, int len, float hz, float amp)
        {
            int R = MusicRate, L = buf.Length, rel = R / 50;
            double ph = 0;
            float lp = 0f;
            for (int i = 0; i < len + rel; i++)
            {
                float t = i / (float)R;
                ph += hz / R;
                float frac = (float)(ph - Math.Floor(ph));
                float saw = frac * 2f - 1f, sub = MathF.Sin(2f * MathF.PI * frac);
                float cut = 0.05f + 0.25f * MathF.Exp(-t / 0.08f);
                lp += (saw - lp) * cut;
                float env = MathF.Min(1f, t / 0.005f) * (i < len ? 1f : 1f - (i - len) / (float)rel);
                buf[(start + i) % L] += (lp * 0.7f + sub * 0.6f) * env * amp;
            }
        }

        /// <summary>Arpeggio pluck: a square with a quick decay.</summary>
        static void Pluck(float[] buf, int start, int len, float hz, float amp)
        {
            int R = MusicRate, L = buf.Length;
            double ph = 0;
            float lp = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)R;
                ph += hz / R;
                float sq = (ph - Math.Floor(ph)) < 0.5 ? 1f : -1f;
                lp += (sq - lp) * (0.12f + 0.3f * MathF.Exp(-t / 0.03f));
                float env = MathF.Min(1f, t / 0.003f) * MathF.Exp(-t / 0.09f) * MathF.Min(1f, (len - i) / (R * 0.01f));
                buf[(start + i) % L] += lp * env * amp;
            }
        }

        static void Hat(float[] buf, int start, float amp, float decay, Rng rng)
        {
            int R = MusicRate, L = buf.Length, n = (int)(R * decay * 5f);
            float hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                float w = rng.Next() * 2f - 1f;
                hp = 0.4f * (hp + w - prev); prev = w;
                buf[(start + i) % L] += hp * MathF.Exp(-t / decay) * amp;
            }
        }

        // ---- UI ----

        /// <summary>Menu button click: a short soft tick (kind 0), a confirm (1, two quick notes up) or back (2, one lower note).</summary>
        public static float[] UiClick(int kind)
        {
            int n = (int)(Rate * (kind == 1 ? 0.22f : 0.08f));
            var buf = new float[n];
            var rng = new Rng(31 + kind);
            float[] notes = kind == 1 ? new[] { 1046.5f, 1568f } : kind == 2 ? new[] { 698.5f } : new[] { 1318.5f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float tk = t - k * 0.06f;
                    if (tk < 0f) continue;
                    v += MathF.Sin(2f * MathF.PI * notes[k] * tk) * MathF.Exp(-tk / 0.035f) * MathF.Min(1f, tk / 0.002f);
                }
                v += (rng.Next() * 2f - 1f) * MathF.Exp(-t / 0.003f) * 0.4f; // the "tick" of the press
                buf[i] = v;
            }
            FadeTail(buf, 0.01f);
            Normalize(buf, 0.5f);
            return buf;
        }
    }
}
