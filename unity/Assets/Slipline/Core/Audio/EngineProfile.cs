namespace Slipline.Core
{
    /// <summary>
    /// The sound character of one car's engine: cylinder count (sets the firing frequency, rpm·cyl/120),
    /// exhaust resonances, roughness, the uneven "burble" of V engines, the rev range, and turbo whistle
    /// and blow-off. SynthBank makes that car's loops from it; CarSoundModel uses the rev range.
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
        /// <summary>0..1: turbo whistle level, and whether it blows off on lift and shifts.</summary>
        public float turbo;
        /// <summary>Pitch of the turbo whistle at full boost (Hz).</summary>
        public float turboHz = 2900f;
        public int seed = 1;

        /// <summary>Firing frequency (Hz) the low and high loops are generated at.</summary>
        public float LowLayerHz => 2300f * cylinders / 120f;
        public float HighLayerHz => 5600f * cylinders / 120f;

        public static readonly EngineProfile Default = new EngineProfile { name = "Straight six" };

        /// <summary>One per car in the garage; original sounds, chosen to suit each car's category.</summary>
        public static EngineProfile For(string carId)
        {
            switch (carId)
            {
                // sports sedan: smooth turbo straight six
                case "kestrel-s": return new EngineProfile { name = "Turbo straight six", cylinders = 6, idleRpm = 850, redlineRpm = 7200, res1 = 370, res2 = 800, rasp = 0.12f, burble = 0.25f, turbo = 0.3f, turboHz = 2700, seed = 11 };
                // coupe: the same six, louder and sharper exhaust
                case "kestrel-c": return new EngineProfile { name = "Turbo straight six, sport exhaust", cylinders = 6, idleRpm = 900, redlineRpm = 7500, res1 = 430, res2 = 960, rasp = 0.2f, burble = 0.3f, turbo = 0.35f, turboHz = 3000, seed = 12 };
                // super wagon: deep twin-turbo V8
                case "osprey-t": return new EngineProfile { name = "Twin-turbo V8", cylinders = 8, idleRpm = 700, redlineRpm = 6800, res1 = 250, res2 = 560, rasp = 0.14f, burble = 0.9f, turbo = 0.3f, turboHz = 2400, seed = 13 };
                // fastback: twin-turbo V6
                case "osprey-f": return new EngineProfile { name = "Twin-turbo V6", cylinders = 6, idleRpm = 800, redlineRpm = 7000, res1 = 320, res2 = 740, rasp = 0.16f, burble = 0.65f, turbo = 0.45f, turboHz = 3100, seed = 14 };
                // nineties sedan: small twin-turbo V6, softer and deeper than the fastback's
                case "osprey-95": return new EngineProfile { name = "Twin-turbo V6, nineties", cylinders = 6, idleRpm = 780, redlineRpm = 6800, res1 = 285, res2 = 630, rasp = 0.13f, burble = 0.55f, turbo = 0.55f, turboHz = 2550, seed = 17 };
                // drift coupe: high-revving turbo four, big whistle and blow-off
                case "kaze-s": return new EngineProfile { name = "Turbo four", cylinders = 4, idleRpm = 950, redlineRpm = 8000, res1 = 540, res2 = 1350, rasp = 0.24f, burble = 0.12f, turbo = 0.9f, turboHz = 3300, seed = 15 };
                // supercar: twin-turbo V6, hard and metallic
                case "raijin-gt": return new EngineProfile { name = "Twin-turbo V6, race tuned", cylinders = 6, idleRpm = 900, redlineRpm = 7100, res1 = 460, res2 = 1150, rasp = 0.2f, burble = 0.45f, turbo = 0.75f, turboHz = 3600, seed = 16 };
                default: return Default;
            }
        }
    }
}
