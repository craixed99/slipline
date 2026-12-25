using System;

namespace Slipline.Core
{
    /// <summary>
    /// Every tunable number of the car, in SI units. Plain serializable data: Unity shows it in the
    /// inspector through VehicleTuning, and the .NET tests use it directly.
    ///
    /// Two groups:
    ///  - the car's data sheet, from the catalogue (mass, engine force, grip...);
    ///  - the handling law, which is what <see cref="DriftVehicleSim"/> runs on. Its defaults were measured
    ///    frame by frame in screen recordings of Drifto (docs/drifto-reference.md, "Measured handling").
    /// <see cref="WithGameTune"/> turns the first group into the second: the reference car (the web game's Kestrel S) gets
    /// exactly the measured numbers and the others differ from it by what their data sheet says. One thing is
    /// different on purpose: every car gains speed a quarter slower than in Drifto (<see cref="acceleration"/>).
    /// </summary>
    [Serializable]
    public class VehicleParams
    {
        // ---- data sheet -----------------------------------------------------------------------
        /// <summary>Mass (kg).</summary>
        public float mass = RefMass;
        /// <summary>Yaw moment of inertia (kg·m²). Lower = turns in a little quicker.</summary>
        public float inertia = RefInertia;
        /// <summary>Distance from the centre of gravity to the front axle (m).</summary>
        public float cgToFront = 1.4285f;
        /// <summary>Distance from the centre of gravity to the rear axle (m).</summary>
        public float cgToRear = 1.4285f;
        /// <summary>Peak drive force (N).</summary>
        public float engineForce = RefEngineForce;
        /// <summary>Top speed (m/s) before the build-up from driving without drifting.</summary>
        public float topSpeed = RefTopSpeed;
        /// <summary>Share of drive force on the front axle: 0 = RWD, 0.3–0.4 = rear-biased AWD.</summary>
        public float frontDrive = 0f;
        /// <summary>Tyre grip.</summary>
        public float grip = RefGrip;
        /// <summary>Rear grip relative to the front. Lower = slides wider.</summary>
        public float rearGripBias = RefRearGripBias;
        /// <summary>Steering lock (rad).</summary>
        public float maxSteer = RefMaxSteer;

        // ---- steering ---------------------------------------------------------------------------
        /// <summary>
        /// How fast the car turns at full slider (rad/s; 2.49 = 143°/s). The slider sets the turn rate
        /// directly and in proportion, whatever the speed and the drift angle.
        /// </summary>
        public float turnRate = 2.49f;
        /// <summary>Speed (m/s) from which the steering has its full effect; below it, proportionally less.</summary>
        public float turnFullSpeed = 10f;
        /// <summary>How fast the steering input may change (1/s). Only takes the edge off one-frame jumps.</summary>
        public float inputRate = 25f;

        // ---- engine ---------------------------------------------------------------------------------
        /// <summary>Engine pull along the car's nose at low speed (m/s²).</summary>
        public float thrust = 9.0f;
        /// <summary>How the pull fades towards the top speed: pull × (1 − (speed / top speed)^this).</summary>
        public float thrustCurve = 3.1f;
        /// <summary>
        /// Share of the measured acceleration the car has when it gains speed (1 = as in Drifto). The top speed, the
        /// drift angles and the speed lost in deep drifts do not depend on it.
        /// </summary>
        public float acceleration = 1f;

        // ---- sliding -----------------------------------------------------------------------------------
        /// <summary>
        /// Grip before the car slides (m/s²). In turns that need less than this the car goes exactly where its
        /// nose points; past it, the tail starts to come round.
        /// </summary>
        public float baseGrip = 4.3f;
        /// <summary>
        /// Extra grip from sliding (m/s² at a 90° slide): it turns the direction of travel towards the nose and
        /// grows with the drift angle, so the deeper the drift, the tighter the line. The two parts join
        /// without a step, which is what makes drifts start and end smoothly.
        /// </summary>
        public float slideGrip = 17.3f;
        /// <summary>Shape of the extra grip against the drift angle: grip × sin(angle)^this.</summary>
        public float slideGripCurve = 1.5f;
        /// <summary>
        /// Speed lost to sliding (m/s² at a 90° slide). Hardly anything below 25°, strong from 40° on: a deep
        /// drift is the brake.
        /// </summary>
        public float scrub = 22.5f;
        /// <summary>Shape of the speed loss against the drift angle: scrub × sin(angle)^this.</summary>
        public float scrubCurve = 3.15f;

        // ---- spin guard (our own: the recordings never go past 53°) -----------------------------------------
        /// <summary>Drift angle (rad) from which steering further into the slide starts to fade.</summary>
        public float spinStart = 1.0f;
        /// <summary>Drift angle (rad) the car cannot be steered past.</summary>
        public float spinLimit = 1.45f;

        // ---- momentum: the car keeps gaining speed the longer you don't drift -------------------------------
        /// <summary>Seconds without drifting before the top speed starts to grow.</summary>
        public float boostDelay = 2f;
        /// <summary>How fast the top speed then grows (fraction of top speed per second).</summary>
        public float gripSpeedGain = 0.02f;
        /// <summary>Most the top speed can grow (fraction: 0.35 = +35%).</summary>
        public float maxSpeedBoost = 0.35f;
        /// <summary>How fast the extra top speed goes while drifting (fraction per second).</summary>
        public float driftSpeedLoss = 0.25f;

        public float Wheelbase => cgToFront + cgToRear;

        public VehicleParams Clone() => (VehicleParams)MemberwiseClone();

        // The reference car's data sheet. A car with these values handles exactly as measured.
        const float RefMass = 1730f, RefInertia = 2172f, RefEngineForce = 11418f, RefTopSpeed = 31f;
        const float RefGrip = 1.6f, RefRearGripBias = 0.84f, RefMaxSteer = 0.55f;
        /// <summary>Measured top speed: 29.9 m/s (108 km/h).</summary>
        const float MeasuredTopSpeed = 29.9f;
        /// <summary>The game's cars gain speed 25% slower than Drifto's (the owner's choice, 24 Dec 2026).</summary>
        const float GameAcceleration = 0.75f;

        /// <summary>
        /// The handling for a catalogue car: the measured law, scaled by how the car's data sheet compares
        /// with the reference car. Call once, on the catalogue values.
        /// </summary>
        public VehicleParams WithGameTune()
        {
            var c = Clone();
            c.thrust *= engineForce / mass / (RefEngineForce / RefMass);
            c.topSpeed *= MeasuredTopSpeed / RefTopSpeed;
            c.acceleration *= GameAcceleration;
            c.gripSpeedGain *= GameAcceleration;
            float tyres = grip * rearGripBias / (RefGrip * RefRearGripBias);
            c.baseGrip *= tyres;
            c.slideGrip *= tyres;
            // quicker steering and a lower yaw inertia per kg make a car a little more eager to turn
            c.turnRate *= MathF.Sqrt(maxSteer / RefMaxSteer) * MathF.Pow(RefInertia / RefMass / (inertia / mass), 0.25f);
            // driven front wheels pull the car through a slide
            c.scrub *= 1f - 0.25f * frontDrive;
            return c;
        }
    }
}
