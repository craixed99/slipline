using System;

namespace Slipline.Core
{
    /// <summary>Driver input for one physics step.</summary>
    public struct VehicleInput
    {
        /// <summary>-1..1, positive = steer left.</summary>
        public float steer;
        /// <summary>0..1.</summary>
        public float throttle;
        /// <summary>0..1. Only the driver behind the menu uses it: players slow down by drifting.</summary>
        public float brake;

        public static VehicleInput Auto(float steer) => new VehicleInput { steer = steer, throttle = 1f };
    }

    /// <summary>
    /// The car's motion. Engine-free: no UnityEngine types, so it runs identically in Unity and in the
    /// .NET tests.
    ///
    /// The world is the ground plane (x, y). Heading <see cref="theta"/> is counter-clockwise from +x,
    /// so a positive steer turns left. Unity maps (x, y) to (x, z); see VehicleController.
    ///
    /// The model is the handling law measured in screen recordings of Drifto (docs/drifto-reference.md,
    /// "Measured handling"). The nose and the direction of travel are separate, and the drift angle is what
    /// lies between them:
    ///  1. Steering turns the nose: the slider sets the turn rate directly.
    ///  2. The engine pushes along the nose.
    ///  3. The tyres pull the direction of travel towards the nose, harder the deeper the slide.
    ///  4. Sliding costs speed, hardly any in a medium drift and a lot in a deep one.
    /// Everything else follows from these: gentle steering just turns the car, more brings the tail round
    /// smoothly, holding the slider holds an angle, centring it lets the car straighten itself, and swinging
    /// it across flicks the car into the next corner. CoreTests replays the recorded thumb movements through this code and
    /// compares speed and drift angle with the recordings.
    ///
    /// Call <see cref="Step"/> at a fixed rate (120 Hz) and interpolate for rendering.
    /// </summary>
    public class DriftVehicleSim
    {
        public const float G = 9.81f;
        const float RadToDeg = 180f / MathF.PI;

        public VehicleParams p;

        // ---- state (world frame) ----
        public float x, y, theta = MathF.PI / 2f;
        public float vx, vy;
        /// <summary>Steering in effect (-1..1): the input after its rate limit.</summary>
        public float steerInput;
        /// <summary>Top speed multiplier built up by driving without drifting (1 = none).</summary>
        public float speedBoost = 1f;
        /// <summary>Seconds since the last drift.</summary>
        public float gripTime;

        // ---- outputs ----
        /// <summary>Turn rate of the car (rad/s), positive = turning left.</summary>
        public float r;
        /// <summary>Turning on top of that after hitting something (rad/s); wears off quickly.</summary>
        public float knock;
        public float speed, vLong, vLat;
        /// <summary>Drift angle (rad); positive = the car travels to the left of where its nose points.</summary>
        public float slipAngle;
        /// <summary>0..1: how much the rear tyres are sliding (smoke, squeal, wheel spin).</summary>
        public float rearSliding;
        /// <summary>Front wheel angle for the visuals (rad), positive = left: they point along the slide, as a driver counter-steers.</summary>
        public float steerAngle;
        /// <summary>Accelerations in the car's frame (forward, left), smoothed (m/s²): body pitch and roll.</summary>
        public float ax, ay;

        // ---- environment (set by the game each step) ----
        /// <summary>1 on tarmac, lower on grass.</summary>
        public float surfaceGrip = 1f;
        /// <summary>Extra drag from the surface (N per (m/s)²).</summary>
        public float surfaceDrag;

        public DriftVehicleSim(VehicleParams p) { this.p = p; }

        /// <summary>Absolute drift angle in degrees (0 when nearly stopped).</summary>
        public float DriftDeg => MathF.Abs(slipAngle) * RadToDeg;

        public void Reset(float x, float y, float theta, float speed)
        {
            this.x = x; this.y = y; this.theta = theta;
            vx = MathF.Cos(theta) * speed; vy = MathF.Sin(theta) * speed;
            steerInput = 0; speedBoost = 1f; gripTime = 0;
            r = 0; knock = 0; slipAngle = 0; rearSliding = 0; steerAngle = 0; ax = 0; ay = 0;
            this.speed = speed; vLong = speed; vLat = 0;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static float Wrap(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }

        /// <summary>Sideways pull (m/s²) that turns the direction of travel, at a drift angle (rad) and speed.</summary>
        public float TurningForce(float driftAngle, float spd, float throttle = 1f) => Across(MathF.Abs(MathF.Sin(driftAngle)), Pull(spd, throttle));

        /// <summary>How fast the speed changes (m/s²) at a drift angle (rad) and speed, on full throttle.</summary>
        public float SpeedChange(float driftAngle, float spd) => Gain(Along(driftAngle, Pull(spd, 1f)));

        /// <summary>Gaining speed is toned down by <see cref="VehicleParams.acceleration"/>, losing it is not.</summary>
        float Gain(float along) => along > 0f ? along * p.acceleration : along;

        float Across(float depth, float pull) => MathF.Max(0f, pull) * depth
            + (p.baseGrip + p.slideGrip * MathF.Pow(depth, p.slideGripCurve)) * surfaceGrip;

        float Along(float slip, float pull) => (pull > 0f ? pull * MathF.Cos(slip) : pull)
            - p.scrub * MathF.Pow(MathF.Abs(MathF.Sin(slip)), p.scrubCurve);

        /// <summary>Engine pull along the nose (m/s²); negative above the top speed.</summary>
        float Pull(float spd, float throttle)
        {
            float top = p.topSpeed * speedBoost;
            return Clamp01(throttle) * p.thrust * (1f - MathF.Pow(spd / top, p.thrustCurve));
        }

        public void Step(in VehicleInput inp, float dt)
        {
            var s = p;
            // read the motion back from vx/vy every step: slopes add to them from outside
            float spd = MathF.Sqrt(vx * vx + vy * vy);
            float travel = spd > 0.1f ? MathF.Atan2(vy, vx) : theta;
            float slip = Wrap(travel - theta);

            // ---- 1. steering turns the nose ----
            steerInput += Clamp(Clamp(inp.steer, -1f, 1f) - steerInput, -s.inputRate * dt, s.inputRate * dt);
            r = steerInput * s.turnRate * Clamp01(spd / s.turnFullSpeed);
            if (r * slip < 0f)
            {
                // spin guard: turning still further into a very deep slide fades out
                float f = Clamp01((MathF.Abs(slip) - s.spinStart) / (s.spinLimit - s.spinStart));
                r *= 1f - f * f * (3f - 2f * f);
            }
            theta += (r + knock) * dt;
            knock -= knock * MathF.Min(1f, 6f * dt);
            slip = Wrap(travel - theta);
            float depth = MathF.Abs(MathF.Sin(slip));

            // ---- momentum: a long stretch without drifting raises the top speed, drifting takes it away ----
            float slipDeg = MathF.Abs(slip) * RadToDeg;
            if (slipDeg < 8f) gripTime += dt;
            else if (slipDeg > 14f) { gripTime = 0f; speedBoost -= s.driftSpeedLoss * dt; }
            if (gripTime > s.boostDelay && spd > 5f) speedBoost += s.gripSpeedGain * dt;
            speedBoost = Clamp(speedBoost, 1f, 1f + s.maxSpeedBoost);

            // ---- 2–4. engine along the nose, tyres pulling the travel round to it, sliding scrubs speed ----
            float pull = Pull(spd, inp.throttle);
            float across = Across(depth, pull);
            float along = Gain(Along(slip, pull)
                - surfaceDrag * spd * spd / s.mass
                - (1f - Clamp01(inp.throttle)) * CoastDrag * Clamp01(spd)
                - Clamp01(inp.brake) * Braking * Clamp01(spd));

            // ---- integrate; the direction of travel never turns past the nose (that is gripping) ----
            float turn = MathF.Min(MathF.Abs(slip), across / MathF.Max(spd, 3f) * dt);
            float side = slip > 0f ? -1f : 1f; // towards the nose: left (+) or right (−)
            travel += side * turn;
            float newSpeed = MathF.Max(0f, spd + along * dt);
            vx = MathF.Cos(travel) * newSpeed; vy = MathF.Sin(travel) * newSpeed;
            x += vx * dt; y += vy * dt;

            // ---- outputs ----
            slip = Wrap(travel - theta);
            float c = MathF.Cos(slip), sn = MathF.Sin(slip);
            speed = newSpeed; vLong = newSpeed * c; vLat = newSpeed * sn;
            slipAngle = newSpeed > 1.5f ? slip : 0f;
            rearSliding = Clamp01((MathF.Abs(slipAngle) * RadToDeg - 4f) / 10f) * Clamp01(newSpeed / 5f);
            float turned = turn / dt * MathF.Max(spd, 3f) * side; // sideways acceleration actually applied, + = left of travel
            float k = MathF.Min(1f, dt * 10f);
            ax += (along * c - turned * sn - ax) * k;
            ay += (along * sn + turned * c - ay) * k;
            // front wheels: the angle that would roll round this turn, plus the counter-steer into the slide
            float wheel = MathF.Atan(s.Wheelbase * r / MathF.Max(newSpeed, 3f)) + 0.9f * slipAngle;
            steerAngle += (Clamp(wheel, -MaxWheelAngle, MaxWheelAngle) - steerAngle) * MathF.Min(1f, dt * 25f);
        }

        /// <summary>Slowing down off the throttle (m/s²).</summary>
        const float CoastDrag = 0.8f;
        /// <summary>Slowing down with the brakes full on (m/s²).</summary>
        const float Braking = 8f;
        /// <summary>Most the front wheels are shown turned (rad).</summary>
        const float MaxWheelAngle = 0.75f;
    }
}
