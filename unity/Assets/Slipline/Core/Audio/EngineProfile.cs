namespace Slipline.Core
{
    /// <summary>
    /// The sound character of one car's engine: cylinder count (sets the firing frequency, rpm·cyl/120),
    /// exhaust resonances, roughness, the uneven "burble" of V engines, the rev range, the turbo, and pops
    /// and bangs. SynthBank makes that car's loops from it; CarSoundModel uses the rest.
    /// </summary>
    public sealed class EngineProfile
    {
        public string name;
        public int cylinders = 6;
        public float idleRpm = 850f, redlineRpm = 7400f;
        /// <summary>Exhaust resonances (Hz): low body and upper rasp.</summary>
        public float res1 = 380f, res2 = 820f;
        /// <summary>0..1: combustion noise in each firing (raspy, rough).</summary>
        public float rasp = 0.12f;
        /// <summary>0..1: half-order component, the lumpy beat of V6 and V8 engines.</summary>
        public float burble = 0.4f;
        /// <summary>0..1: how loud the turbo is: whistle, blow-off on upshifts, flutter when the driver lifts.</summary>
        public float turbo;
        /// <summary>Pitch of the turbo whistle at full boost (Hz).</summary>
        public float turboHz = 2900f;
        /// <summary>0..1: how much the exhaust pops when the driver lifts and bangs on upshifts (0: never).</summary>
        public float pops;
        public int seed = 1;

        /// <summary>Firing frequency (Hz) the low and high loops are generated at.</summary>
        public float LowLayerHz => 2300f * cylinders / 120f;
        public float HighLayerHz => 5600f * cylinders / 120f;

        public static readonly EngineProfile Default = new EngineProfile { name = "Straight six" };

        /// <summary>The engine of a car in the garage; original sounds, chosen to suit the car.</summary>
        public static EngineProfile For(string carId)
        {
            switch (carId)
            {
                // Audi A4 B5: tuned twin-turbo V6, with bigger turbos and a map that pops and bangs
                case "osprey-95":
                    return new EngineProfile
                    {
                        name = "Tuned twin-turbo V6", cylinders = 6, idleRpm = 780, redlineRpm = 6800,
                        res1 = 285, res2 = 630, rasp = 0.13f, burble = 0.55f, turbo = 1f, turboHz = 3900, pops = 1f, seed = 17,
                    };
                default: return Default;
            }
        }
    }
}
