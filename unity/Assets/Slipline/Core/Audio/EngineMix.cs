using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>
    /// Plays an engine from loops recorded at several steady speeds, one row under load and one off the throttle.
    /// Every loop is made from whole working cycles that begin at the same crank angle, and each is played back at
    /// the current speed divided by its own. So all of them turn in step, and the mix only fades between neighbours:
    /// from one speed to the next, and from load to overrun.
    /// </summary>
    public sealed class EngineMix
    {
        /// <summary>How alike two neighbouring loops are (0: noise, 1: the same wave); sets the level half way through a fade.</summary>
        const float Alike = 0.55f;

        readonly float[] rpms;
        readonly int[] load, lift; // indices into rpms, by rising speed
        /// <summary>Volume and playback rate of every loop, in the order they were given.</summary>
        public readonly float[] volumes, pitches;

        /// <param name="loops">Speed of each loop (rpm), and whether it was recorded under load.</param>
        public EngineMix(IReadOnlyList<(float rpm, bool load)> loops)
        {
            rpms = new float[loops.Count]; volumes = new float[loops.Count]; pitches = new float[loops.Count];
            var a = new List<int>(); var b = new List<int>();
            for (int i = 0; i < loops.Count; i++) { rpms[i] = loops[i].rpm; pitches[i] = 1f; (loops[i].load ? a : b).Add(i); }
            a.Sort((i, k) => rpms[i].CompareTo(rpms[k])); b.Sort((i, k) => rpms[i].CompareTo(rpms[k]));
            if (a.Count == 0) throw new ArgumentException("an engine needs loops under load");
            load = a.ToArray(); lift = b.Count > 0 ? b.ToArray() : load;
        }

        /// <param name="rpm">Engine speed.</param>
        /// <param name="open">Throttle: 0 overrun, 1 full load.</param>
        /// <param name="level">Overall volume.</param>
        public void Set(float rpm, float open, float level)
        {
            for (int i = 0; i < rpms.Length; i++) { pitches[i] = rpm / rpms[i]; volumes[i] = 0f; }
            open = MathF.Max(0f, MathF.Min(1f, open));
            float both = Gain(open);
            Row(load, rpm, level * open * both);
            Row(lift, rpm, level * (1f - open) * both);
        }

        void Row(int[] row, float rpm, float level)
        {
            if (level <= 0f) return;
            int k = 0;
            while (k < row.Length - 2 && rpms[row[k + 1]] < rpm) k++;
            if (row.Length == 1) { volumes[row[0]] += level; return; }
            // fade over the middle of the gap only, so that most of the time a single recording is heard
            float x = (rpm - rpms[row[k]]) / (rpms[row[k + 1]] - rpms[row[k]]);
            x = MathF.Max(0f, MathF.Min(1f, (x - 0.15f) / 0.7f));
            float g = level * Gain(x);
            volumes[row[k]] += g * (1f - x);
            volumes[row[k + 1]] += g * x;
        }

        /// <summary>Makes up for what a fade loses half way, where the two sounds only partly add up.</summary>
        static float Gain(float x) => 1f / MathF.Sqrt(x * x + (1f - x) * (1f - x) + 2f * Alike * x * (1f - x));
    }
}
