using System;

namespace Slipline.Core
{
    /// <summary>
    /// Automated drivers used by the physics tests, the menu attract mode and the debug "bot
    /// drive". They steer and pull the handbrake before corners that are too fast; throttle is automatic, as in the real control scheme.
    /// </summary>
    public class SteerBot
    {
        /// <summary>True = analog slider-style steering; false = full-lock left/off/right.</summary>
        public bool analog;
        public float look, threshold, kd, kr, gain;
        public float steer;
        /// <summary>Gain of early drift initiation before corners that are too fast to grip through (0 = off).</summary>
        public float anticipate = 0.06f;
        /// <summary>Pull the handbrake when the corner ahead is this much (m/s) too fast to drift through (0 = never).</summary>
        public float handbrakeExcess = 2.5f;
        /// <summary>Deceleration (m/s²) the bot plans on when slowing for a corner by drifting.</summary>
        public float planDecel = 5f;
        /// <summary>Handbrake output (0..1), set alongside the steering.</summary>
        public float handbrake;

        float timer, lastVelDir, scrubCommit;
        bool hasLast;

        public SteerBot(bool analog, float look = 1.05f, float threshold = 0.08f, float kd = 0.18f, float kr = 0.12f, float gain = 2.2f)
        {
            this.analog = analog; this.look = look; this.threshold = threshold; this.kd = kd; this.kr = kr; this.gain = gain;
        }

        /// <summary>A driver tuned to drift hard: looks further ahead and reacts later.</summary>
        public static SteerBot Aggressive(bool analog) => new SteerBot(analog, 1.0f, 0.07f, 0.18f, 0.12f, 2.8f);

        public static float Wrap(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }

        /// <summary>Returns steering (-1..1). Updates its decision every 50 ms, like a human thumb.</summary>
        public float Update(DriftVehicleSim car, TrackPath track, float s, float dt)
        {
            timer -= dt;
            if (timer > 0f) return steer;
            const float tick = 0.05f;
            timer = tick;
            float L = 8f + car.speed * look;
            var target = track.PointAt(s + L);
            float velDir = MathF.Atan2(car.vy, car.vx);
            float err = Wrap(MathF.Atan2(target.y - car.y, target.x - car.x) - velDir);
            float pathRate = hasLast ? Wrap(velDir - lastVelDir) / tick : 0f;
            lastVelDir = velDir; hasLast = true;
            float e = err - kd * pathRate - kr * (car.r - pathRate);
            // with no brakes, a good driver starts the slide early when the corner ahead is
            // faster than the car can take on grip: drifting scrubs speed
            if (anticipate > 0f)
            {
                // scan ahead; for every point whose curvature can't be taken on grip, work out the
                // distance needed to scrub the excess, and react only once inside it
                float best = 0f, sign = 0f;
                for (float d = 6f; d <= 20f + car.speed * 2.5f; d += 3f)
                {
                    var pt = track.PointAt(s + d);
                    float kk = track.Query(pt.x, pt.y, (int)(s + d)).k;
                    if (MathF.Abs(kk) < 1e-4f) continue;
                    float vGrip = MathF.Sqrt(car.p.grip * 9.81f / MathF.Abs(kk)) * 1.05f;
                    if (car.speed <= vGrip) continue;
                    float needD = (car.speed * car.speed - vGrip * vGrip) / (2f * planDecel);
                    if (d > needD + 6f) continue;
                    float excess = car.speed - vGrip;
                    if (excess > best) { best = excess; sign = MathF.Sign(kk); }
                }
                if (best > 0f) e += sign * MathF.Min(0.5f, best * anticipate);
                scrubCommit = best > 0f ? sign * MathF.Min(1f, 0.45f + best * anticipate * 3f) : 0f;
                // only while already turning into the corner, as a player would (a straight-line pull kicks the tail out at random)
                handbrake = handbrakeExcess > 0f && best > handbrakeExcess && steer * sign > 0.5f ? 1f : 0f;
            }
            if (analog)
            {
                float want = MathF.Max(-1f, MathF.Min(1f, e * gain));
                // too fast for the corner ahead: commit to a deep slide to scrub speed
                if (scrubCommit != 0f && want * scrubCommit >= 0f && MathF.Abs(scrubCommit) > MathF.Abs(want)) want = scrubCommit;
                steer += (want - steer) * 0.6f; // a thumb can't jump instantly
            }
            else
            {
                if (steer == 0f) steer = e > threshold ? 1f : e < -threshold ? -1f : 0f;
                else if (e * steer < -0.02f) steer = 0f;
            }
            return steer;
        }
    }
}
