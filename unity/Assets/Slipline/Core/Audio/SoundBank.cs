using System;
using System.Collections.Generic;
using System.Text;

namespace Slipline.Core
{
    /// <summary>
    /// Reads a car's recorded sounds: one file with many short mono clips, made by tools/build-sound. Samples are
    /// stored in blocks of 32 with a common scale, 8 bits each, which is half the size of plain 16-bit sound and
    /// keeps the noise about 48 dB below the loudest sample nearby, for a bang as for a quiet hiss.
    /// </summary>
    public sealed class SoundBank
    {
        public const int BlockLength = 32;

        public sealed class Clip
        {
            public string name;
            public int rate;
            /// <summary>Engine loops: the speed (rpm) the loop turns at when it is played as it is, else 0.</summary>
            public float rpm;
            /// <summary>Engine loops: working cycles (two turns of the crankshaft) in the loop, else 0.</summary>
            public int cycles;
            /// <summary>-1..1; whoever has handed them on to a player may drop them.</summary>
            public float[] samples;
            public float seconds;
        }

        readonly Dictionary<string, Clip> byName = new Dictionary<string, Clip>();
        public readonly List<Clip> clips = new List<Clip>();

        public Clip this[string name] => byName.TryGetValue(name, out var c) ? c : null;

        /// <summary>All clips whose name starts with <paramref name="prefix"/>, in the order of the file.</summary>
        public Clip[] All(string prefix) => clips.FindAll(c => c.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();

        public static SoundBank Read(byte[] data)
        {
            if (data == null || data.Length < 8 || Encoding.ASCII.GetString(data, 0, 4) != "SLS1") throw new FormatException("not a sound bank");
            var bank = new SoundBank();
            int at = 4, count = Int(data, ref at);
            for (int i = 0; i < count; i++)
            {
                int letters = data[at++];
                var c = new Clip { name = Encoding.ASCII.GetString(data, at, letters) };
                at += letters;
                c.rate = Int(data, ref at);
                c.rpm = Int(data, ref at) / 100f;
                c.cycles = Int(data, ref at);
                int n = Int(data, ref at);
                c.seconds = n / (float)c.rate;
                // the file rounds the speed; loops that are to stay in step for minutes need it exactly
                if (c.cycles > 0) c.rpm = (float)(120.0 * c.rate * c.cycles / n);
                var s = c.samples = new float[n];
                for (int k = 0; k < n; )
                {
                    float scale = Scale(data[at++]);
                    for (int end = Math.Min(n, k + BlockLength); k < end; k++) s[k] = (sbyte)data[at++] * scale;
                }
                bank.clips.Add(c);
                bank.byName[c.name] = c;
            }
            if (at != data.Length) throw new FormatException("sound bank has a wrong length");
            return bank;
        }

        /// <summary>A block's scale: 255 is full volume, each step down is 0.4 dB quieter.</summary>
        static float Scale(byte code) => MathF.Pow(10f, (code - 255) * 0.02f) / 127f;

        static int Int(byte[] d, ref int at)
        {
            int v = d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24;
            at += 4;
            return v;
        }
    }
}
