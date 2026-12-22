using System;

namespace Slipline.Core
{
    /// <summary>
    /// Original music, sequenced and synthesised in code: a calm menu loop and a driving race loop, both
    /// in A minor over the progression Am, F, C, G. Every note's tail wraps round to the start, so the
    /// loops repeat without a seam. Mono at <see cref="MusicRate"/> to keep generation and memory small.
    /// Also the UI click sounds.
    /// </summary>
    public static partial class SynthBank
    {
        public const int MusicRate = 22050;

        static readonly int[] Roots = { 45, 41, 48, 43 };                 // A2 F2 C3 G2
        static readonly int[][] Triads = { new[] { 57, 60, 64 }, new[] { 57, 60, 65 }, new[] { 55, 60, 64 }, new[] { 55, 59, 62 } };
        static readonly int[][] Melody =
        {
            new[] { 76, 74, 72, 74, 76, 72, 69 },
            new[] { 77, 76, 72, 74, 72, 69, 72 },
            new[] { 79, 76, 72, 74, 76, 79, 76 },
            new[] { 74, 71, 67, 71, 74, 79, 74 },
        };
        static readonly float[] MelodyAt = { 0f, 1.5f, 2f, 3f, 4f, 6f, 7f };
        static readonly float[] MelodyLen = { 1.5f, 0.5f, 1f, 1f, 2f, 1f, 1f };

        static float Midi(int m) => 440f * MathF.Pow(2f, (m - 69) / 12f);

        /// <summary>Calm loop for the menus: pads, a soft bass, an echoing arpeggio and a light shaker. 8 bars at 92 BPM.</summary>
        public static float[] MenuMusic() => Song(92f, 8, false);

        /// <summary>Race loop: four-on-the-floor drums, pumping pads, an eighth-note bass, a sixteenth arpeggio and, in the second half, a lead melody. 16 bars at 122 BPM.</summary>
        public static float[] RaceMusic() => Song(122f, 16, true);

        static float[] Song(float bpm, int bars, bool race)
        {
            int R = MusicRate;
            int step = (int)MathF.Round(R * 60f / bpm / 4f); // a sixteenth, in samples
            int L = step * 16 * bars;
            float beat = step * 4f / R;                       // seconds per beat
            var pads = new float[L];
            var mix = new float[L];
            var arp = new float[L];
            var rng = new Rng(race ? 77 : 78);

            for (int bar = 0; bar < bars; bar++)
            {
                int ch = (bar / 2) % 4;                       // two bars per chord
                int barStart = bar * 16 * step;
                // pads: each chord held for its two bars
                if (bar % 2 == 0)
                    foreach (int m in Triads[ch]) Pad(pads, barStart, 32 * step, Midi(m), race ? 0.16f : 0.22f);
                // bass
                if (race)
                    for (int e = 0; e < 8; e++) Bass(mix, barStart + e * 2 * step, (int)(step * 1.7f), Midi(Roots[ch] + (e % 4 == 3 ? 12 : 0)), 0.5f);
                else if (bar % 2 == 0)
                    Bass(mix, barStart, 30 * step, Midi(Roots[ch]), 0.34f);
                // arpeggio over the chord, an octave up
                int[] t = Triads[ch];
                int[] pattern = { t[0], t[1], t[2], t[0] + 12, t[2], t[1], t[0] + 12, t[1] + 12 };
                int every = race ? 1 : 2;
                for (int s = 0; s < 16; s += every)
                {
                    int m = pattern[(s / every) % pattern.Length] + 12;
                    Pluck(arp, barStart + s * step, (int)(step * (race ? 1.6f : 3.2f)), Midi(m), race ? 0.2f : 0.17f);
                }
                if (race)
                {
                    for (int b = 0; b < 4; b++) Kick(mix, barStart + b * 4 * step, 0.95f);
                    Snare(mix, barStart + 4 * step, 0.5f, rng); Snare(mix, barStart + 12 * step, 0.5f, rng);
                    for (int s = 0; s < 16; s++)
                        Hat(mix, barStart + s * step, s % 4 == 2 ? 0.28f : s % 2 == 1 ? 0.1f : 0.06f, s % 4 == 2 ? 0.05f : 0.02f, rng);
                    if (bar == bars - 1) for (int s = 8; s < 16; s += 2) Snare(mix, barStart + s * step, 0.25f + s * 0.02f, rng); // fill into the loop
                    // melody in the second half
                    if (bar >= bars / 2 && bar % 2 == 0)
                        for (int k = 0; k < Melody[ch].Length; k++)
                            Lead(mix, barStart + (int)(MelodyAt[k] * 4 * step), (int)(MelodyLen[k] * 4 * step * 0.92f), Midi(Melody[ch][k]), 0.22f);
                }
                else
                {
                    for (int s = 2; s < 16; s += 4) Hat(mix, barStart + s * step, 0.07f, 0.06f, rng);
                }
            }

            // echo on the arpeggio (dotted eighth), wrapping round the loop
            int d = step * 3;
            var dry = (float[])arp.Clone();
            float fb = race ? 0.3f : 0.4f;
            for (int i = 0; i < L; i++) arp[(i + d) % L] += dry[i] * fb + dry[(i - d + L) % L] * fb * fb;

            // race: pads duck on every beat (the "pumping" of synth music)
            for (int i = 0; i < L; i++)
            {
                float duck = 1f;
                if (race)
                {
                    float since = (i % (step * 4)) / (float)R;
                    duck = 1f - 0.6f * MathF.Exp(-since / (beat * 0.25f));
                }
                mix[i] += pads[i] * duck + arp[i];
            }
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

        /// <summary>Lead: saw and square with a little vibrato after the attack.</summary>
        static void Lead(float[] buf, int start, int len, float hz, float amp)
        {
            int R = MusicRate, L = buf.Length, rel = R / 12;
            double ph = 0;
            float lp = 0f;
            for (int i = 0; i < len + rel; i++)
            {
                float t = i / (float)R;
                float vib = 1f + 0.006f * MathF.Sin(2f * MathF.PI * 5.5f * t) * MathF.Min(1f, MathF.Max(0f, t - 0.15f) / 0.2f);
                ph += hz * vib / R;
                float frac = (float)(ph - Math.Floor(ph));
                float v = (frac * 2f - 1f) * 0.6f + (frac < 0.5f ? 0.4f : -0.4f);
                lp += (v - lp) * 0.22f;
                float env = MathF.Min(1f, t / 0.012f) * (i < len ? 0.85f + 0.15f * MathF.Exp(-t / 0.1f) : 0.85f * (1f - (i - len) / (float)rel));
                buf[(start + i) % L] += lp * env * amp;
            }
        }

        static void Kick(float[] buf, int start, float amp)
        {
            int R = MusicRate, L = buf.Length, n = (int)(R * 0.35f);
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                ph += (48f + 110f * MathF.Exp(-t / 0.035f)) / R;
                buf[(start + i) % L] += MathF.Sin(2f * MathF.PI * (float)ph) * MathF.Exp(-t / 0.12f) * amp;
            }
        }

        static void Snare(float[] buf, int start, float amp, Rng rng)
        {
            int R = MusicRate, L = buf.Length, n = (int)(R * 0.22f);
            float hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                float w = rng.Next() * 2f - 1f;
                hp = 0.7f * (hp + w - prev); prev = w;
                float tone = MathF.Sin(2f * MathF.PI * 190f * t) * MathF.Exp(-t / 0.04f);
                buf[(start + i) % L] += (hp * MathF.Exp(-t / 0.07f) * 0.8f + tone * 0.5f) * amp;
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
