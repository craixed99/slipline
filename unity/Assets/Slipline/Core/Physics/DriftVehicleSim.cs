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
        /// <summary>0..1.</summary>
        public float brake;
        /// <summary>0..1.</summary>
        public float handbrake;

        public static VehicleInput Auto(float steer) => new VehicleInput { steer = steer, throttle = 1f };
    }

    /// <summary>
    /// Custom 2D vehicle dynamics (bicycle model) tuned for controllable drifting.
    /// Engine-free: no UnityEngine types, so it runs identically in Unity and in the .NET tests.
    ///
    /// The world is the ground plane (x, y). Heading <see cref="theta"/> is counter-clockwise from +x,
    /// so a positive steer turns left. Unity maps (x, y) to (x, z); see VehicleController.
    ///
    /// Forces are computed in the car frame and integrated in the world frame, so momentum is
    /// preserved when the body rotates. Call <see cref="Step"/> at a fixed rate (120 Hz is the tuned
    /// rate) and interpolate for rendering.
    ///
    /// Ingredients:
    ///  - Nonlinear tyre curve: linear, peak, then falling to a sliding level. The falloff makes the
    ///    rear break loose and stay loose until the slip angle comes back down.
    ///  - Friction circle on the driven axle: throttle eats rear lateral grip (power oversteer).
    ///  - Longitudinal weight transfer.
    ///  - Speed-sensitive steering lock and a steering rack with finite speed.
    ///  - Caster self-alignment: the front wheels follow the front axle's direction of travel, so
    ///    player input is relative to the slide. Releasing steering self-straightens, holding keeps
    ///    the angle, and opposite input counter-steers into a transition.
    ///  - Drift stabiliser and drift-angle damping so long slides settle instead of spinning.
    /// </summary>
    public class DriftVehicleSim
    {
        public const float G = 9.81f;

        public VehicleParams p;

        // ---- state (world frame) ----
        public float x, y, theta = MathF.PI / 2f;
        public float vx, vy;
        /// <summary>Yaw rate (rad/s), positive = turning left.</summary>
        public float r;
        /// <summary>Actual front wheel angle (rad).</summary>
        public float steerAngle;
        /// <summary>Smoothed player steering (-1..1).</summary>
        public float steerInput;
        /// <summary>Body-frame accelerations, filtered (m/s²). Used for weight transfer and visuals.</summary>
        public float ax, ay;

        // ---- outputs ----
        public float speed, vLong, vLat;
        /// <summary>Body slip angle (rad); positive = velocity points left of the heading.</summary>
        public float slipAngle;
        public float frontSlip, rearSlip;
        /// <summary>0..1: how far beyond peak grip the rear tyres are.</summary>
        public float rearSliding;
        public float frontSliding;
        public float driveForce;
        /// <summary>Current drift-angle limit (rad) set by the analog steering (debug output).</summary>
        public float driftLimit;

        // ---- environment (set by the game each step) ----
        /// <summary>1 on tarmac, lower on grass. Also the hook for difficulty grip drop-off.</summary>
        public float surfaceGrip = 1f;
        /// <summary>Top speed multiplier built up by driving without drifting (1 = none).</summary>
        public float speedBoost = 1f;
        /// <summary>Extra drag from the surface (grass).</summary>
        public float surfaceDrag;

        float prevBeta;

        public DriftVehicleSim(VehicleParams p) { this.p = p; }

        /// <summary>Absolute drift angle in degrees (0 when nearly stopped).</summary>
        public float DriftDeg => MathF.Abs(slipAngle) * 180f / MathF.PI;

        public void Reset(float x, float y, float theta, float speed)
        {
            this.x = x; this.y = y; this.theta = theta;
            vx = MathF.Cos(theta) * speed; vy = MathF.Sin(theta) * speed;
            r = 0; steerAngle = 0; steerInput = 0; ax = 0; ay = 0;
            slipAngle = 0; prevBeta = 0; rearSliding = 0; frontSliding = 0;
            this.speed = speed; vLong = speed; vLat = 0;
            speedBoost = 1f;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>Normalised lateral force (0..1) as a function of slip angle.</summary>
        public static float TireCurve(float alpha, float peak, float slide)
        {
            float x = MathF.Abs(alpha) / peak;
            float f;
            if (x <= 1f) f = MathF.Sin(x * MathF.PI * 0.5f);
            else
            {
                float t = MathF.Min(1f, (x - 1f) / 3f);
                float s = t * t * (3f - 2f * t);
                f = 1f - (1f - slide) * s;
            }
            return alpha >= 0 ? f : -f;
        }

        public void Step(in VehicleInput inp, float dt)
        {
            var s = p;
            float L = s.cgToFront + s.cgToRear;
            float c = MathF.Cos(theta), sn = MathF.Sin(theta);

            // body-frame velocity
            float vl = vx * c + vy * sn;   // forward
            float vt = -vx * sn + vy * c;  // left
            float spd = MathF.Sqrt(vl * vl + vt * vt);
            float vxs = MathF.Max(MathF.Abs(vl), 2f);

            // ---- steering ----
            float target = Clamp(inp.steer, -1f, 1f);
            float signRef = steerInput != 0 ? MathF.Sign(steerInput) : MathF.Sign(target);
            float rate = (MathF.Abs(target) > MathF.Abs(steerInput) && MathF.Sign(target) == signRef)
                ? s.steerAttack : s.steerRelease;
            steerInput += Clamp(target - steerInput, -rate * dt, rate * dt);

            float speedFactor = 1f / (1f + MathF.Max(0f, spd - 5f) / s.steerSpeedRef);
            float lockAngle = s.maxSteer * speedFactor;
            // caster alignment: angle of the front axle's velocity relative to the heading
            float frontVelAngle = MathF.Atan2(vt + s.cgToFront * r, vxs);
            float assistGate = Clamp01((spd - 3f) / 6f);
            float caster = Clamp(frontVelAngle, -s.maxCounter, s.maxCounter) * s.counterAssist * assistGate;
            float desired = caster + steerInput * lockAngle;
            steerAngle += Clamp(desired - steerAngle, -s.rackSpeed * dt, s.rackSpeed * dt);
            float delta = steerAngle;

            // ---- axle loads (longitudinal weight transfer) ----
            float wt = s.cgHeight / L * s.mass * ax * 0.6f;
            float fzF = MathF.Max(0.2f * s.mass * G, s.mass * G * s.cgToRear / L - wt);
            float fzR = MathF.Max(0.2f * s.mass * G, s.mass * G * s.cgToFront / L + wt);

            // ---- slip angles ----
            float dir = vl >= -0.5f ? 1f : -1f;
            float alphaF = MathF.Atan2(vt + s.cgToFront * r, vxs) - delta * dir;
            float alphaR = MathF.Atan2(vt - s.cgToRear * r, vxs);
            frontSlip = alphaF; rearSlip = alphaR;

            float mu = s.grip * surfaceGrip;
            float hb = Clamp01(inp.handbrake);
            float muR = mu * s.rearGripBias * (1f - hb * (1f - s.handbrakeGrip));

            // ---- longitudinal ----
            // momentum: gripping raises the top speed bit by bit, drifting (or the handbrake) takes it away
            float slipDeg = MathF.Abs(slipAngle) * 57.2958f;
            if (slipDeg < 8f && hb < 0.1f && vl > 5f) speedBoost += s.gripSpeedGain * dt;
            else if (slipDeg > 14f || hb > 0.1f) speedBoost -= s.driftSpeedLoss * dt;
            speedBoost = MathF.Max(1f, MathF.Min(1f + s.maxSpeedBoost, speedBoost));
            float top = s.topSpeed * speedBoost;
            float topRatio = Clamp01(vl / top);
            float drive = Clamp01(inp.throttle) * s.engineForce * (1f - topRatio * topRatio * 0.92f) * (1f - hb * 0.7f);
            if (vl > top) drive = 0f;
            float brakeF = 0f;
            if (inp.brake > 0f && MathF.Abs(vl) > 0.3f) brakeF = -MathF.Sign(vl) * Clamp01(inp.brake) * s.brakeForce;
            if (hb > 0f && MathF.Abs(vl) > 0.3f) brakeF += -MathF.Sign(vl) * hb * s.handbrakeForce;
            float fd = s.frontDrive;
            float fxR = drive * (1f - fd) + brakeF;
            float fxF = drive * fd;
            float maxF = mu * fzF;
            if (MathF.Abs(fxF) > maxF * 0.9f) fxF = MathF.Sign(fxF) * maxF * 0.9f;
            float maxR = muR * fzR;
            if (MathF.Abs(fxR) > maxR) fxR = MathF.Sign(fxR) * maxR;
            driveForce = drive;

            // ---- lateral tyre forces ----
            float usageF = MathF.Min(0.95f, MathF.Abs(fxF) / MathF.Max(1f, maxF));
            float fyF = -TireCurve(alphaF, s.peakSlipFront, s.slideRatioFront) * mu * fzF * MathF.Sqrt(1f - usageF * usageF * 0.6f);
            // friction circle: longitudinal usage reduces rear lateral capacity
            float usage = MathF.Min(0.98f, MathF.Abs(fxR) / MathF.Max(1f, maxR));
            float latCap = MathF.Sqrt(MathF.Max(0f, 1f - usage * usage * s.powerOversteer));
            float fyR = -TireCurve(alphaR, s.peakSlipRear, s.slideRatioRear) * muR * fzR * latCap;

            frontSliding = Clamp01(MathF.Abs(alphaF) / s.peakSlipFront - 1f);
            rearSliding = Clamp01((MathF.Abs(alphaR) / s.peakSlipRear - 1f) * 0.8f);

            // ---- drag, rolling resistance ----
            float drag = s.dragCoef + surfaceDrag;
            float fLong = fxR + fxF * MathF.Cos(delta) - fyF * MathF.Sin(delta) - drag * vl * spd - s.rollResist * vl;
            float fLat = fyR + fxF * MathF.Sin(delta) + fyF * MathF.Cos(delta) - drag * vt * spd;
            // sliding scrubs speed: the deeper the slide, the more energy bleeds off,
            // so a drift is the player's brake (speed-dependent difficulty).
            if (spd > 2f)
            {
                float sb = MathF.Abs(MathF.Sin(MathF.Atan2(vt, MathF.Abs(vl) + 0.01f)));
                float scrub = s.scrubCurve > 0f
                    ? s.slideScrub * s.mass * MathF.Pow(sb / 0.7071f, s.scrubCurve)
                    : s.slideScrub * s.mass * sb * (0.4f + 0.6f * MathF.Max(rearSliding, sb));
                if (s.scrubSpeedRef > 0f) { float sr = spd / s.scrubSpeedRef; scrub *= sr * sr; }
                fLong -= scrub * vl / spd; fLat -= scrub * vt / spd;
                // drift drive assist: turn part of the rear push from the nose to the direction of travel
                if (s.slideDriveAssist > 0f && fxR > 0f && vl > 0f)
                {
                    float a = s.slideDriveAssist * Clamp01(sb / 0.42f) * fxR;
                    fLong += a * (vl / spd - 1f);
                    fLat += a * vt / spd;
                }
            }
            float torque = s.cgToFront * (fyF * MathF.Cos(delta) + fxF * MathF.Sin(delta)) - s.cgToRear * fyR;

            // ---- body slip, stabiliser, damping ----
            float beta = spd > 1f ? MathF.Atan2(vt, MathF.Abs(vl) + 0.01f) : 0f;
            slipAngle = spd > 1.5f ? MathF.Atan2(vt, vl) : 0f;
            // soft spring from 70% of the max angle, stiffening quadratically: holding a direction
            // settles into a stable deep slide instead of spinning
            // analog: steering *into* the slide sets how deep it may go; counter-steering or
            // releasing lowers the limit so the car comes back progressively
            float limit = s.maxDriftAngle;
            if (s.analogAngle > 0f)
            {
                bool into = steerInput * beta < 0f;
                float u = into ? MathF.Pow(MathF.Abs(steerInput), s.analogCurve) : 0f;
                float f = s.minDriftFraction + (1f - s.minDriftFraction) * u;
                limit *= 1f + (f - 1f) * s.analogAngle;
            }
            driftLimit = limit;
            float start = limit * 0.7f;
            float overCap = s.analogAngle > 0f && limit < s.maxDriftAngle * 0.999f ? s.analogPull : 2.5f;
            float over = MathF.Min(overCap, (MathF.Abs(beta) - start) / (limit - start));
            if (over > 0f && spd > 4f)
            {
                float yawToward = MathF.Sign(beta);
                torque += yawToward * (over * over + over * 0.5f) * s.antiSpin * s.inertia * 0.25f;
                if (MathF.Sign(r) != yawToward) torque -= r * over * 3f * s.inertia;
            }
            // drift-angle damping: resists rapid changes of body slip while sliding, like a driver
            // modulating throttle. Gated so normal grip driving is untouched.
            float betaRate = (beta - prevBeta) / dt;
            prevBeta = beta;
            float gate = Clamp01((MathF.Abs(beta) - 0.08f) / 0.15f) * MathF.Min(1f, spd / 8f);
            torque += s.driftDamping * Clamp(betaRate, -3f, 3f) * gate * s.inertia;
            torque -= r * s.yawDamping * s.inertia;

            // ---- integrate (semi-implicit Euler, world frame) ----
            float accL = fLong / s.mass, accT = fLat / s.mass;
            float k = MathF.Min(1f, dt * 10f);
            ax += (accL - ax) * k;
            ay += (accT - ay) * k;
            vx += (accL * c - accT * sn) * dt;
            vy += (accL * sn + accT * c) * dt;
            if (s.driftCarve > 0f && spd > 5f)
            {
                // carve: while sliding, turn the whole car (direction of travel and nose together) further into
                // the corner. The line tightens, the drift angle and the speed stay as they are.
                float carve = -s.driftCarve * Clamp01((MathF.Abs(beta) - 0.15f) / 0.2f) * beta * dt;
                float cr = MathF.Cos(carve), sr = MathF.Sin(carve);
                float nvx = vx * cr - vy * sr, nvy = vx * sr + vy * cr;
                vx = nvx; vy = nvy;
                theta += carve;
            }
            r += torque / s.inertia * dt;
            if (spd < 1.5f) r *= 1f - MathF.Min(1f, dt * 6f);
            theta += r * dt;
            x += vx * dt; y += vy * dt;

            // ---- outputs ----
            float c2 = MathF.Cos(theta), s2 = MathF.Sin(theta);
            vLong = vx * c2 + vy * s2; vLat = -vx * s2 + vy * c2;
            speed = MathF.Sqrt(vLong * vLong + vLat * vLat);
        }
    }
}
