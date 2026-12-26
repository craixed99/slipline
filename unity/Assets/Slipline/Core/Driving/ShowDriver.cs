using System;

namespace Slipline.Core
{
    /// <summary>
    /// Drives the car behind the menu: one long, steady drift per corner, and one smooth swing into the next.
    ///
    /// <see cref="SteerBot"/> looks for the quickest way round with many small corrections, which looks nervous.
    /// This driver works the drift out instead. It looks down the road and slows down in good time, with throttle and
    /// brake, to the speed at which a corner takes a good-looking drift. The handling law says how deep a drift must be to
    /// turn the car as fast as the road turns; it aims for that angle, moves to it without jerks (looking far enough
    /// ahead to be there in time), and drifts back to the middle of the road slowly.
    /// </summary>
    public sealed class ShowDriver
    {
        const float Quickness = 9f;    // 1/s: how fast it moves to a new drift angle
        const float Centring = 0.6f;   // 1/s: how firmly it keeps to the middle of the road
        const float NoseGain = 8f;     // 1/s: how firmly it holds the angle it wants
        const float Ease = 8f;         // 1/s: how fast the steering follows a change of the tyres' pull
        const float Deepest = 0.68f;   // rad (39°)
        const float Pretty = 0.56f;    // rad (32°): the drift it wants in a corner
        const float Fastest = 23f;     // m/s
        const float Slowing = 3f;      // m/s²: how gently it slows down for a corner
        const float Ready = 9f;        // m: it has slowed down this far before the corner needs it

        /// <summary>The angle it holds, and how fast that is changing (rad, rad/s; + = nose left of the travel).</summary>
        float angle, rate;
        /// <summary>How fast the direction of travel is turning, eased (rad/s).</summary>
        float turning;
        /// <summary>Throttle (positive) or brake (negative), eased.</summary>
        float pedal;

        public void Reset() { angle = 0f; rate = 0f; turning = 0f; pedal = 0.5f; }

        /// <summary>The speed at which it would pass the road at distance s.</summary>
        public static float SpeedAt(DriftVehicleSim car, TrackPath track, float s)
        {
            float best = Fastest * Fastest;
            for (float d = 0f; d < 90f; d += 2f)
            {
                float k = MathF.Abs(track.CurvatureAt(s + d));
                if (k > 1e-4f) best = MathF.Min(best, car.TurningForce(Pretty, 18f, 0.6f) / k + 2f * Slowing * MathF.Max(0f, d - Ready));
            }
            return MathF.Sqrt(best);
        }

        /// <summary>Call once per physics step.</summary>
        public VehicleInput Update(DriftVehicleSim car, TrackPath track, in TrackQuery q, float dt)
        {
            float v = MathF.Max(car.speed, 5f);
            float travel = car.speed > 0.5f ? MathF.Atan2(car.vy, car.vx) : car.theta;
            float nose = -car.slipAngle; // how far the nose points left of the travel
            track.Ensure(q.s + 100f);

            // speed
            float want = Math.Max(-1f, MathF.Min(1f, 0.3f + 0.6f * (SpeedAt(car, track, q.s) - car.speed)));
            pedal += (want - pedal) * MathF.Min(1f, 7f * dt);
            float throttle = MathF.Max(0f, pedal), brake = MathF.Max(0f, -pedal);

            // how fast the direction of travel should turn: with the road (as it will be when the new angle is
            // reached), and gently back to the middle of it
            float lead = 2f / Quickness;
            float back = 2f * Centring * SteerBot.Wrap(travel - q.heading) + Centring * Centring * q.lateral / v;
            float turnAhead = v * track.CurvatureAt(q.s + v * lead) - back;

            // the drift angle that turns the car that fast, approached like a damped spring: no jerks
            float target = MathF.Sign(turnAhead) * AngleFor(car, MathF.Abs(turnAhead) * v, v, throttle);
            float accel = Quickness * Quickness * (target - angle) - 2f * Quickness * rate;
            rate += accel * dt;
            angle += rate * dt;

            // steer the nose: with the travel, plus the change of angle, plus whatever is missing
            float grip = car.TurningForce(nose, v, throttle) / v; // the fastest the travel can turn right now
            float now = MathF.Abs(nose) > 0.01f ? MathF.Sign(nose) * grip
                      : MathF.Max(-grip, MathF.Min(grip, v * q.k - back));
            turning += (now - turning) * MathF.Min(1f, Ease * dt); // the tyres switch sides at once, the thumb doesn't
            float full = car.p.turnRate * MathF.Min(1f, v / car.p.turnFullSpeed);
            float steer = MathF.Max(-1f, MathF.Min(1f, (turning + rate + NoseGain * (angle - nose)) / full));
            return new VehicleInput { steer = steer, throttle = throttle, brake = brake };
        }

        /// <summary>The drift angle (rad) at which the tyres pull sideways with <paramref name="force"/> (m/s²).</summary>
        static float AngleFor(DriftVehicleSim car, float force, float v, float throttle)
        {
            if (force <= car.TurningForce(0f, v, throttle)) return 0f; // the car can do that without sliding
            float lo = 0f, hi = Deepest;
            for (int i = 0; i < 14; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (car.TurningForce(mid, v, throttle) < force) lo = mid; else hi = mid;
            }
            return 0.5f * (lo + hi);
        }
    }
}
