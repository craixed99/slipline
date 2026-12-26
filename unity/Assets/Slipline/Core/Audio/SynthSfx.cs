using System;

namespace Slipline.Core
{
    /// <summary>
    /// Turbo and exhaust sounds and one-shot effects: score chimes, the multiplier tick, fail, close call,
    /// countdown, finish and crash. Generated in code like the loops; all mono at <see cref="Rate"/>.
    /// </summary>
    public static partial class SynthBank
    {
        /// <summary>
        /// Turbo whistle loop at 1000 Hz (played back pitched to the boost): two close tones, as two turbos never
        /// spin quite alike, a narrow band of air noise around them and a soft rush below.
        /// </summary>
        public static float[] TurboWhistle(int seed = 21)
        {
            int n = Rate, fade = Rate / 8; // 1 s: whole cycles of every tone below
            var rng = new Rng(seed);
            var near = Biquad.BandPass(1000f, 9f); var air = Biquad.BandPass(520f, 0.8f);
            var raw = new float[n + fade];
            for (int i = 0; i < raw.Length; i++) { float w = rng.Next() * 2f - 1f; raw[i] = near.Process(w) * 1.5f + air.Process(w) * 0.5f; }
            var buf = Loop(raw, n, fade);
            for (int i = 0; i < n; i++)
            {
                float t = 2f * MathF.PI * i / Rate;
                float sway = 0.8f + 0.12f * MathF.Sin(3f * t) + 0.08f * MathF.Sin(7f * t + 1.9f);
                buf[i] += (0.38f * MathF.Sin(1000f * t) + 0.24f * MathF.Sin(1009f * t + 0.7f) + 0.07f * MathF.Sin(2004f * t + 0.4f)) * sway;
            }
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Blow-off valve: a sharp hiss falling in pitch, with a fluttering tail.</summary>
        public static float[] BlowOff(int seed = 22)
        {
            int n = (int)(Rate * 0.55f);
            var rng = new Rng(seed);
            var buf = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = MathF.Min(1f, t / 0.008f) * MathF.Exp(-t / 0.13f);
                float flutter = 0.65f + 0.35f * MathF.Sin(2f * MathF.PI * (38f - 30f * t) * t);
                float w = rng.Next() * 2f - 1f;
                float cut = 0.55f * MathF.Exp(-t / 0.2f) + 0.06f; // brighter at the start
                lp += (w - lp) * cut;
                buf[i] = (w - lp * 0.6f) * env * (t > 0.06f ? flutter : 1f);
            }
            FadeTail(buf);
            Normalize(buf, 0.7f);
            return buf;
        }

        /// <summary>Compressor surge when the driver lifts on boost, "stu-tu-tu-tu": puffs of air, ever slower and softer.</summary>
        public static float[] Flutter(int seed = 25)
        {
            int n = (int)(Rate * 0.75f);
            var rng = new Rng(seed);
            var puffs = new float[n];
            for (float at = 0.004f, gap = 0.042f; at < 0.62f; at += gap, gap *= 1.075f)
            {
                float level = MathF.Exp(-at / 0.27f) * (0.85f + 0.3f * rng.Next());
                int first = (int)(at * Rate);
                for (int i = first; i < Math.Min(n, first + Rate / 10); i++)
                {
                    float t = (i - first) / (float)Rate;
                    puffs[i] += level * MathF.Min(1f, t / 0.0015f) * MathF.Exp(-t / 0.013f);
                }
            }
            var low = Biquad.BandPass(820f, 1.1f); var high = Biquad.BandPass(2300f, 1.3f);
            var buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = rng.Next() * 2f - 1f;
                buf[i] = (low.Process(w) * 1.3f + high.Process(w) * MathF.Exp(-i / (0.2f * Rate))) * puffs[i];
            }
            FadeTail(buf);
            Normalize(buf, 0.75f);
            return buf;
        }

        /// <summary>The exhaust's pops, ordered from crackles to bangs; <see cref="PopFor"/> picks one.</summary>
        public static float[][] Pops()
        {
            var all = new float[9][];
            for (int i = 0; i < all.Length; i++) all[i] = Pop(i / (all.Length - 1f), 31 + i);
            return all;
        }

        /// <summary>Which of the <see cref="Pops"/> suits a bang of this strength; random (0..1) varies it a little.</summary>
        public static int PopFor(float strength, float random) =>
            Math.Clamp((int)MathF.Round(strength * 8f + (random - 0.5f) * 2f), 0, 8);

        /// <summary>
        /// Unburnt fuel going off in the exhaust, from a dry crackle (size 0) to a bang (size 1): the pressure
        /// wave, a burst of noise, and the pipe and silencer ringing for a moment.
        /// </summary>
        public static float[] Pop(float size, int seed)
        {
            int n = (int)(Rate * (0.11f + 0.33f * size));
            var rng = new Rng(seed);
            float wave = 0.0011f + 0.0021f * size;           // length of the pressure wave (s)
            float pipe = (225f - 110f * size) * (0.9f + 0.2f * rng.Next()); // lowest tone of the pipe (Hz)
            float bright = 0.62f - 0.34f * size;             // one-pole low-pass on the noise
            float lp = 0f, rumble = 0f;
            var buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = rng.Next() * 2f - 1f;
                lp += (w - lp) * bright;
                rumble += (w - rumble) * 0.035f;
                float v = 1.5f * (1f - t / wave) * MathF.Exp(-1.6f * t / wave);
                v += 1.5f * lp * MathF.Exp(-t / (0.005f + 0.011f * size));
                v += 0.75f * MathF.Sin(2f * MathF.PI * pipe * t) * MathF.Exp(-t / (0.022f + 0.045f * size));
                v += 0.55f * MathF.Sin(2f * MathF.PI * pipe * 2.43f * t + 0.5f) * MathF.Exp(-t / (0.016f + 0.022f * size));
                v += 0.40f * MathF.Sin(2f * MathF.PI * pipe * 5.2f * t + 1.1f) * MathF.Exp(-t / (0.009f + 0.012f * size));
                v += 2.2f * size * rumble * MathF.Exp(-t / 0.11f);
                buf[i] = MathF.Tanh(1.7f * v) * MathF.Min(1f, i / 6f);
            }
            FadeTail(buf, 0.04f);
            Normalize(buf, 0.85f);
            return buf;
        }

        /// <summary>A soft mallet note: a few partials with fast-decaying upper ones.</summary>
        static void Note(float[] buf, float startSec, float hz, float amp, float decay = 0.35f)
        {
            int s0 = (int)(startSec * Rate);
            for (int i = s0; i < buf.Length; i++)
            {
                float t = (i - s0) / (float)Rate;
                float a = MathF.Min(1f, t / 0.004f);
                float v = MathF.Sin(2f * MathF.PI * hz * t) * MathF.Exp(-t / decay)
                        + 0.35f * MathF.Sin(2f * MathF.PI * hz * 2f * t) * MathF.Exp(-t / (decay * 0.5f))
                        + 0.12f * MathF.Sin(2f * MathF.PI * hz * 3.01f * t) * MathF.Exp(-t / (decay * 0.25f));
                buf[i] += v * a * amp;
            }
        }

        static float Hz(int semitonesFromA4) => 440f * MathF.Pow(2f, semitonesFromA4 / 12f);

        /// <summary>Multiplier tick: one bright note (played back higher for each level).</summary>
        public static float[] MultTick()
        {
            var buf = new float[(int)(Rate * 0.45f)];
            Note(buf, 0f, Hz(3), 1f, 0.18f);     // C5
            Note(buf, 0f, Hz(15), 0.25f, 0.08f); // sparkle an octave up
            FadeTail(buf);
            Normalize(buf, 0.7f);
            return buf;
        }

        /// <summary>Drift banked: a rising major arpeggio; the big one adds the octave and a held chord.</summary>
        public static float[] BankChime(bool big)
        {
            var buf = new float[(int)(Rate * (big ? 1.3f : 0.8f))];
            int[] notes = big ? new[] { 3, 7, 10, 15 } : new[] { 3, 7, 10 }; // C E G (C)
            for (int k = 0; k < notes.Length; k++) Note(buf, k * 0.07f, Hz(notes[k]), 0.8f, big ? 0.5f : 0.32f);
            if (big) { Note(buf, 0.3f, Hz(3) / 2f, 0.4f, 0.6f); Note(buf, 0.3f, Hz(22), 0.25f, 0.25f); }
            FadeTail(buf);
            Normalize(buf, 0.75f);
            return buf;
        }

        /// <summary>Pot lost: two falling soft notes over a low buzz.</summary>
        public static float[] FailTone()
        {
            int n = (int)(Rate * 0.7f);
            var buf = new float[n];
            Note(buf, 0f, Hz(-2), 0.7f, 0.25f);   // G4
            Note(buf, 0.12f, Hz(-9), 0.8f, 0.3f); // C4
            float ph = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                ph += (110f - 40f * t) / Rate;
                float saw = 2f * (ph - MathF.Floor(ph)) - 1f;
                lp += (saw - lp) * 0.08f;
                buf[i] += lp * 0.35f * MathF.Exp(-t / 0.25f) * MathF.Min(1f, t / 0.01f);
            }
            FadeTail(buf);
            Normalize(buf, 0.65f);
            return buf;
        }

        /// <summary>Close call: a quick airy whoosh.</summary>
        public static float[] Whoosh(int seed = 23)
        {
            int n = (int)(Rate * 0.4f);
            var rng = new Rng(seed);
            var buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                buf[i] = (rng.Next() * 2f - 1f) * MathF.Sin(MathF.PI * t / 0.4f);
            }
            var bp = Biquad.BandPass(1500f, 1.2f);
            for (int i = 0; i < n; i++) buf[i] = bp.Process(buf[i]);
            FadeTail(buf);
            Normalize(buf, 0.6f);
            return buf;
        }

        /// <summary>Countdown beep (high: the GO beep, longer).</summary>
        public static float[] Beep(bool go)
        {
            float len = go ? 0.6f : 0.22f, hz = go ? 1318.5f : 659.3f;
            int n = (int)(Rate * len);
            var buf = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = MathF.Min(1f, t / 0.005f) * MathF.Min(1f, (len - t) / 0.04f) * (go ? MathF.Exp(-t / 0.5f) : 1f);
                buf[i] = (MathF.Sin(2f * MathF.PI * hz * t) + 0.2f * MathF.Sin(2f * MathF.PI * hz * 2f * t)) * env;
            }
            FadeTail(buf);
            Normalize(buf, 0.55f);
            return buf;
        }

        /// <summary>Finish line: a short fanfare.</summary>
        public static float[] Fanfare()
        {
            var buf = new float[(int)(Rate * 1.8f)];
            int[] seq = { 3, 7, 10, 15, 10, 15 };
            float[] at = { 0f, 0.1f, 0.2f, 0.3f, 0.55f, 0.65f };
            for (int k = 0; k < seq.Length; k++) Note(buf, at[k], Hz(seq[k]), 0.7f, k >= 4 ? 0.7f : 0.25f);
            Note(buf, 0.65f, Hz(7), 0.5f, 0.7f); Note(buf, 0.65f, Hz(-9), 0.5f, 0.8f);
            FadeTail(buf);
            Normalize(buf, 0.75f);
            return buf;
        }

        /// <summary>A wheel over a kerb, or the car nudging a wall: a short thump with a rattle.</summary>
        public static float[] Thud(int seed = 27)
        {
            int n = (int)(Rate * 0.26f);
            var rng = new Rng(seed);
            var buf = new float[n];
            var rattle = Biquad.BandPass(780f, 1.5f);
            float ph = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, w = rng.Next() * 2f - 1f;
                ph += (62f + 70f * MathF.Exp(-t / 0.018f)) / Rate;
                lp += (w - lp) * 0.12f;
                buf[i] = MathF.Sin(2f * MathF.PI * ph) * MathF.Exp(-t / 0.05f)
                       + lp * MathF.Exp(-t / 0.02f) * 1.6f
                       + rattle.Process(w) * MathF.Exp(-t / 0.045f) * 0.35f;
            }
            FadeTail(buf);
            Normalize(buf, 0.8f);
            return buf;
        }

        /// <summary>Crash: a deep body thump, a crunch of noise, metal ringing, and debris settling.</summary>
        public static float[] Crash(int seed = 24)
        {
            int n = (int)(Rate * 1.6f);
            var rng = new Rng(seed);
            var buf = new float[n];
            float[] metal = { 410f, 1131f, 2215f, 3570f };
            float lp = 0f, ph = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = rng.Next() * 2f - 1f;
                // thump: a falling sine
                ph += (75f * MathF.Exp(-t / 0.12f) + 38f) / Rate;
                float thump = MathF.Sin(2f * MathF.PI * ph) * MathF.Exp(-t / 0.18f) * 1.3f;
                // crunch: noise, darker as it decays
                lp += (w - lp) * (0.15f + 0.6f * MathF.Exp(-t / 0.05f));
                float crunch = lp * MathF.Exp(-t / 0.09f) * 1.1f;
                // panels ringing
                float ring = 0f;
                for (int k = 0; k < metal.Length; k++) ring += MathF.Sin(2f * MathF.PI * metal[k] * t + k) * MathF.Exp(-t / (0.25f - k * 0.04f)) / (k + 1.5f);
                // debris: sparse ticks for a second
                float debris = rng.Next() < 0.004f * MathF.Exp(-t / 0.5f) ? (rng.Next() * 2f - 1f) * 0.8f : 0f;
                buf[i] = thump + crunch + ring * 0.5f + debris;
            }
            // debris ticks ring briefly
            var bp = Biquad.BandPass(2600f, 4f);
            for (int i = 0; i < n; i++) buf[i] += bp.Process(buf[i]) * 0.3f;
            FadeTail(buf);
            Normalize(buf, 0.85f);
            return buf;
        }
    }
}
