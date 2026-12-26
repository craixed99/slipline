namespace Slipline.Core
{
    /// <summary>
    /// The sound character of one car's engine: its rev range, how loud its turbo is, how much its exhaust pops, and
    /// where its recordings are (see SoundBank and tools/build-sound).
    /// </summary>
    public sealed class EngineProfile
    {
        public string name;
        /// <summary>The car's recordings: a resource under Slipline/Sound.</summary>
        public string sounds;
        /// <summary>Who made them; has to be shown in the game.</summary>
        public string credits;
        public float idleRpm = 850f, redlineRpm = 7400f;
        /// <summary>0..1: how loud the turbo is: whistle, blow-off, flutter when the driver lifts.</summary>
        public float turbo;
        /// <summary>0..1: how much the exhaust pops when the driver lifts and bangs on upshifts (0: never).</summary>
        public float pops;

        // Audi A4 B5: tuned twin-turbo V6, with bigger turbos and a map that pops and bangs
        public static readonly EngineProfile Default = new EngineProfile
        {
            name = "Tuned twin-turbo V6", sounds = "biturbo-v6",
            credits = "Sounds made from recordings by RAUDI TT Racing (Audi RS4) and nick7100 (blow-off valve), CC BY 3.0, changed",
            idleRpm = 780, redlineRpm = 6800, turbo = 1f, pops = 1f,
        };

        /// <summary>The engine of a car in the garage. So far there is one.</summary>
        public static EngineProfile For(string carId) => Default;
    }
}
