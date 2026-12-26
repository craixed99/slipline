namespace Slipline.Core
{
    /// <summary>Small deterministic random generator (mulberry32): the same seed gives the same numbers on every device.</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = seed == 0 ? 1u : (uint)seed; }

        public float Next()
        {
            uint t = s += 0x6D2B79F5u;
            t = (t ^ (t >> 15)) * (t | 1u);
            t ^= t + (t ^ (t >> 7)) * (t | 61u);
            return ((t ^ (t >> 14)) >> 8) / 16777216f;
        }

        public float Range(float a, float b) => a + (b - a) * Next();
    }
}
