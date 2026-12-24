using System;

namespace Slipline.Core
{
    /// <summary>
    /// Every tunable number of the drift vehicle model, in SI units.
    /// Plain serializable data: Unity shows it in the inspector through VehicleTuning,
    /// and the .NET test harness uses it directly.
    ///
    /// Values start from the tuning that was play-tested in the Three.js version
    /// (car "Kestrel S", RWD sports sedan).
    /// </summary>
    [Serializable]
    public class VehicleParams
    {
        // ---- body -------------------------------------------------------------------------
        /// <summary>Mass (kg).</summary>
        public float mass = 1730f;
        /// <summary>Yaw moment of inertia (kg·m²). Lower = rotates more eagerly.</summary>
        public float inertia = 2172f;
        /// <summary>Distance from the centre of gravity to the front axle (m).</summary>
        public float cgToFront = 1.4285f;
        /// <summary>Distance from the centre of gravity to the rear axle (m).</summary>
        public float cgToRear = 1.4285f;
        /// <summary>Centre of gravity height (m): sets longitudinal weight transfer.</summary>
        public float cgHeight = 0.5f;

        // ---- engine and brakes ------------------------------------------------------------
        /// <summary>Peak drive force (N).</summary>
        public float engineForce = 11418f;
        /// <summary>Top speed (m/s). Drive force tapers to near zero here.</summary>
        public float topSpeed = 31f;
        /// <summary>Brake force (N). Unused by the default automatic-throttle control scheme.</summary>
        public float brakeForce = 13494f;
        /// <summary>Handbrake force (N). Unused unless the optional drift assist is enabled.</summary>
        public float handbrakeForce = 3806f;
        /// <summary>Aerodynamic drag coefficient (N per (m/s)²).</summary>
        public float dragCoef = 1.354f;
        /// <summary>Rolling resistance (N per m/s).</summary>
        public float rollResist = 18.05f;
        /// <summary>Share of drive force on the front axle: 0 = RWD, 0.3–0.4 = rear-biased AWD.</summary>
        public float frontDrive = 0f;

        // ---- tyres --------------------------------------------------------------------------
        /// <summary>Peak friction coefficient on tarmac.</summary>
        public float grip = 1.6f;
        /// <summary>Rear grip relative to front. Below 1 = the car is loose at the rear.</summary>
        public float rearGripBias = 0.84f;
        /// <summary>Front slip angle (rad) at which the tyre gives peak force.</summary>
        public float peakSlipFront = 0.16f;
        /// <summary>Rear slip angle (rad) at peak. Small = the rear breaks away early.</summary>
        public float peakSlipRear = 0.09f;
        /// <summary>Front sliding force as a fraction of peak.</summary>
        public float slideRatioFront = 0.8f;
        /// <summary>Rear sliding force as a fraction of peak. Low = a slide is easy to hold.</summary>
        public float slideRatioRear = 0.68f;
        /// <summary>How strongly drive force eats rear lateral grip (friction circle). Power oversteer.</summary>
        public float powerOversteer = 0.75f;
        /// <summary>Rear grip multiplier with the handbrake fully on.</summary>
        public float handbrakeGrip = 0.45f;

        // ---- steering -------------------------------------------------------------------------
        /// <summary>Maximum front wheel angle at low speed (rad).</summary>
        public float maxSteer = 0.55f;
        /// <summary>Speed (m/s) over which steering lock is reduced. Speed-sensitive steering.</summary>
        public float steerSpeedRef = 22f;
        /// <summary>Maximum front wheel angular speed (rad/s).</summary>
        public float rackSpeed = 4.5f;
        /// <summary>Input smoothing rate when steering further from centre (1/s).</summary>
        public float steerAttack = 7f;
        /// <summary>Input smoothing rate when returning toward centre (1/s).</summary>
        public float steerRelease = 9f;
        /// <summary>Caster self-alignment: how much the front wheels follow the direction of travel. Makes counter-steer natural.</summary>
        public float counterAssist = 0.9f;
        /// <summary>Limit of the caster alignment angle (rad).</summary>
        public float maxCounter = 0.75f;

        // ---- momentum (Drifto: the car keeps gaining speed the longer you don't drift) -----------
        /// <summary>How fast the top speed grows while the car grips (fraction of top speed per second).</summary>
        public float gripSpeedGain = 0.02f;
        /// <summary>Most the top speed can grow on a long run without drifting (fraction: 0.5 = +50%).</summary>
        public float maxSpeedBoost = 0.5f;
        /// <summary>How fast the extra top speed goes while drifting (fraction per second).</summary>
        public float driftSpeedLoss = 0.25f;

        // ---- drift stability ------------------------------------------------------------------
        /// <summary>Body slip angle (rad) the stabiliser holds the car under.</summary>
        public float maxDriftAngle = 0.85f;
        /// <summary>Strength of the anti-spin spring near the max drift angle.</summary>
        public float antiSpin = 14f;
        /// <summary>
        /// Extra speed scrub while sliding (N per kg at a 45° slide). With <see cref="scrubCurve"/> 6 a
        /// balanced drift (about 30°) keeps its speed and only full-lock slides near the angle limit brake
        /// hard, so a deep drift is how you slow for a hairpin. (Was 5.5 with curve 3, which slowed every drift.)
        /// </summary>
        public float slideScrub = 6f;
        /// <summary>
        /// Shape of scrub versus slide angle. 1 = proportional to sin(angle); higher = medium slides keep
        /// their speed and deep slides brake much harder. 0 = the original Three.js formula.
        /// </summary>
        public float scrubCurve = 6f;
        /// <summary>
        /// Speed (m/s) at which the scrub is exactly <see cref="slideScrub"/>; it scales with (speed / this)²,
        /// so fast drifts bleed speed down towards a steady drifting pace while slower ones keep their
        /// momentum. 0 = no speed dependence.
        /// </summary>
        public float scrubSpeedRef = 0f;
        /// <summary>
        /// 0..1: while sliding, how much of the rear drive force pushes along the direction of travel
        /// instead of along the car's nose. Throttle then carries the car through a held drift.
        /// </summary>
        public float slideDriveAssist = 0.6f;
        /// <summary>
        /// Drift carve (1/s): while sliding, the whole car turns further into the corner in proportion to the
        /// drift angle, so a held drift tightens its line instead of washing wide. Drift angle and speed are
        /// kept. 0 = pure tyre physics.
        /// </summary>
        public float driftCarve = 1.0f;
        /// <summary>Yaw damping (1/s).</summary>
        public float yawDamping = 0.35f;
        /// <summary>Damping of the drift-angle rate. Stops held slides from see-sawing.</summary>
        public float driftDamping = 2.5f;
        /// <summary>
        /// 0..1: how much the steering amount sets the drift angle. With a slider, a driver needs
        /// half input to mean a medium slide, not an on/off switch. 0 = the angle is limited only by
        /// <see cref="maxDriftAngle"/> (the full-lock tuning of the original game).
        /// </summary>
        public float analogAngle = 1f;
        /// <summary>Drift-angle limit, as a fraction of maxDriftAngle, at the smallest sliding input.</summary>
        public float minDriftFraction = 0.3f;
        /// <summary>Curve of the input-to-angle mapping: 1 = linear, above 1 = finer control at small inputs.</summary>
        public float analogCurve = 1.3f;
        /// <summary>How hard the analog limit pulls a too-deep slide back (caps the stabiliser). Lower = gentler exits.</summary>
        public float analogPull = 1.0f;

        public float Wheelbase => cgToFront + cgToRear;

        public VehicleParams Clone() => (VehicleParams)MemberwiseClone();

        /// <summary>
        /// Builds a car from the per-kg baseline used in the Three.js version, so cars stay
        /// consistent when mass and wheelbase change.
        /// </summary>
        /// <summary>
        /// Game-wide handling tune applied on top of every car's catalogue values (cars keep their
        /// differences). Matched to the Drifto recording in docs/drifto-reference.md: a bit more pull
        /// from 40–80 km/h and a top speed around 100 km/h.
        /// </summary>
        public const float GamePowerScale = 1.18f, GameTopSpeedScale = 0.92f;
        /// <summary>
        /// Owner feedback (Dec 2026): drifts started too easily and went too deep. More rear grip (+0.1) moves
        /// the start of a drift from 40% to 50% of steering and makes it build more gradually; the drift angle
        /// is capped lower (×0.8: about 22–36°, Drifto 25–35°).
        /// </summary>
        public const float GameRearGripAdd = 0.1f, GameDriftAngleScale = 0.8f;

        public VehicleParams WithGameTune()
        {
            var c = Clone();
            c.engineForce *= GamePowerScale;
            c.topSpeed *= GameTopSpeedScale;
            c.rearGripBias += GameRearGripAdd;
            c.maxDriftAngle *= GameDriftAngleScale;
            return c;
        }

        public static VehicleParams FromBaseline(float mass, float wheelbase, float topSpeed,
            float power = 1f, float frontWeight = 0.5f, float frontDrive = 0f, float inertiaScale = 1f)
        {
            float wbScale = (wheelbase / 2.55f) * (wheelbase / 2.55f);
            return new VehicleParams
            {
                mass = mass,
                inertia = mass * 1.0f * wbScale * inertiaScale,
                cgToFront = wheelbase * (1f - frontWeight),
                cgToRear = wheelbase * frontWeight,
                engineForce = mass * 6.6f * power,
                topSpeed = topSpeed,
                brakeForce = mass * 7.8f,
                handbrakeForce = mass * 2.2f,
                dragCoef = mass * 0.9f / 1150f,
                rollResist = mass * 12f / 1150f,
                frontDrive = frontDrive,
            };
        }
    }
}
