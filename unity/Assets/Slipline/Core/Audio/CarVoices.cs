using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>
    /// Casts a <see cref="CarSoundModel"/> with a car's recordings: how loud and how fast each engine loop runs, and
    /// which pop, bang or valve to start. Engine-free, so the tests and the renderer hear exactly what the game plays.
    /// </summary>
    public sealed class CarVoices
    {
        public struct Play
        {
            /// <summary>Index into <see cref="clips"/>.</summary>
            public int clip;
            public float volume, pitch, delay;
        }

        /// <summary>Loudness of the engine at full load: its loops are all equally loud, 16 dB below a bang's peak.</summary>
        const float EngineGain = 1.15f, TurboGain = 0.36f;
        /// <summary>Loudness of the loops made in code (SynthBank).</summary>
        public const float Screech = 0.4f, Gravel = 0.38f, Road = 0.22f, Scrape = 0.55f;
        static readonly string[] Names = { "pop ", "bang ", "shift ", "blowoff ", "flutter " };
        static readonly float[] Gains = { 0.95f, 2f, 1.5f, 0.75f, 0.75f };
        /// <summary>How far the pitch may stray, so that no two sound the same.</summary>
        static readonly float[] Spread = { 0.32f, 0.2f, 0.12f, 0.1f, 0.12f };

        /// <summary>Every recording, in the order of the file.</summary>
        public readonly IReadOnlyList<SoundBank.Clip> clips;
        /// <summary>The engine loops (indices into <see cref="clips"/>), in the order of <see cref="engine"/>'s volumes.</summary>
        public readonly int[] loops;
        public readonly EngineMix engine;
        /// <summary>The turbo's loop, or -1.</summary>
        public readonly int turbo;
        public float turboVol;
        /// <summary>What starts now.</summary>
        public readonly List<Play> plays = new List<Play>(8);

        readonly int[][] shots = new int[Names.Length][];
        readonly int[] last = new int[Names.Length];

        public CarVoices(SoundBank bank)
        {
            clips = bank.clips;
            var list = new List<int>(); var kinds = new List<(float, bool)>();
            foreach (string row in new[] { "load ", "lift " })
                foreach (int i in Find(row)) { list.Add(i); kinds.Add((clips[i].rpm, row == "load ")); }
            loops = list.ToArray();
            engine = new EngineMix(kinds);
            for (int k = 0; k < Names.Length; k++) { shots[k] = Find(Names[k]); last[k] = -1; }
            var spool = Find("spool");
            turbo = spool.Length > 0 ? spool[0] : -1;
        }

        int[] Find(string prefix)
        {
            var found = new List<int>();
            for (int i = 0; i < clips.Count; i++) if (clips[i].name.StartsWith(prefix, StringComparison.Ordinal)) found.Add(i);
            return found.ToArray();
        }

        /// <param name="m">The model, just updated.</param>
        /// <param name="level">Overall volume; 1 normally.</param>
        /// <param name="slow">Slow motion lowers everything a little; 1 normally.</param>
        public void Update(CarSoundModel m, float level = 1f, float slow = 1f)
        {
            engine.Set(m.rpm * slow, m.open, m.engineVol * EngineGain * level);
            turboVol = m.turboVol * TurboGain * level;
            plays.Clear();
            if (level <= 0f) return;
            foreach (var e in m.shots)
            {
                int k = (int)e.kind;
                var set = shots[k];
                if (set.Length == 0 || e.strength <= 0f) continue;
                int i = Math.Min(set.Length - 1, (int)(e.dice * set.Length));
                if (i == last[k]) i = (i + 1) % set.Length; // never the same one twice in a row
                last[k] = i;
                float other = e.dice * 977f; other -= MathF.Floor(other);
                plays.Add(new Play { clip = set[i], volume = e.strength * Gains[k] * level, pitch = (1f + (other - 0.5f) * Spread[k]) * slow, delay = e.delay });
            }
        }
    }
}
