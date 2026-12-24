using System;

namespace Slipline.Core
{
    /// <summary>
    /// Automated driver for the menu's demo drive, the run-out after a finish and the tests. It only has the
    /// player's one control, the steering slider.
    ///
    /// It plans the next couple of seconds as a curve of drift angles: it tries out variations of its last
    /// plan on a coarse copy of the car's motion, keeps what stays on the road and gets furthest, and steers
    /// the car's nose to follow the best one. Like a player, it has to slide early and deep to slow down for a
    /// tight corner, because nothing else brakes. Plans are seeded, so a drive is repeatable.
    /// </summary>
    public sealed class SteerBot
    {
        /// <summary>Steering output (-1..1, positive = left).</summary>
        public float steer;
        /// <summary>How much it goes for drifting beyond what the road needs (0 = the quickest clean drive).</summary>
        public float style;
        /// <summary>Metres it tries to keep between the middle of the car and the road edge.</summary>
        public float margin = 1.2f;
        /// <summary>Seconds between seeing and doing, as a human has (tests).</summary>
        public float reaction;

        const int Knots = 6, Samples = 28, Elites = 6, Rounds = 3;
        const float Horizon = 2.5f, KnotTime = Horizon / (Knots - 1), H = 1f / 30f;
        const float PlanEvery = 1f / 15f;
        const float MaxAngle = 0.93f;    // rad (53°): the deepest drift it plans
        const float NoseGain = 7f;       // 1/s: how firmly it holds the planned drift angle
        const float ThumbSpeed = 9f;     // 1/s: how fast the slider moves

        readonly Rng rng;
        readonly float[] mean = new float[Knots], sigma = new float[Knots];
        readonly float[][] samples = new float[Samples][];
        readonly float[] costs = new float[Samples];
        readonly int[] order = new int[Samples];
        readonly float[] late = new float[64]; // steering on its way from eye to thumb
        int lateAt;
        float planAge = 99f;

        public SteerBot(int seed = 1)
        {
            rng = new Rng(seed);
            for (int i = 0; i < Samples; i++) samples[i] = new float[Knots];
        }

        public static float Wrap(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>Call once per physics step. Returns the steering (-1..1).</summary>
        public float Update(DriftVehicleSim car, TrackPath track, float s, float dt)
        {
            planAge += dt;
            if (planAge >= PlanEvery) Plan(car, track, s);

            // turn the nose towards the planned drift angle (nose = how far it points left of the travel)
            float nose = -car.slipAngle;
            float turning = Turning(car, nose, car.speed, dt);
            float turn = turning + NoseGain * (At(mean, planAge) - nose);
            float full = car.p.turnRate * MathF.Min(1f, MathF.Max(0.15f, car.speed / car.p.turnFullSpeed));
            float want = Clamp(turn / full, -1f, 1f);

            if (reaction > 0f)
            {
                int n = Math.Min(late.Length - 1, (int)(reaction / dt));
                late[lateAt % late.Length] = want;
                want = late[((lateAt - n) % late.Length + late.Length) % late.Length];
                lateAt++;
            }
            steer += Clamp(want - steer, -ThumbSpeed * dt, ThumbSpeed * dt);
            return steer;
        }

        /// <summary>How fast the direction of travel turns towards the nose (rad/s); it cannot turn past it.</summary>
        static float Turning(DriftVehicleSim car, float nose, float v, float dt)
            => MathF.Sign(nose) * MathF.Min(MathF.Abs(nose) / dt, car.TurningForce(nose, v) / MathF.Max(v, 3f));

        static float At(float[] plan, float t)
        {
            float f = Clamp(t / KnotTime, 0f, Knots - 1.001f);
            int i = (int)f;
            return plan[i] + (plan[i + 1] - plan[i]) * (f - i);
        }

        void Plan(DriftVehicleSim car, TrackPath track, float s)
        {
            // start from the last plan, moved on by the time since
            for (int k = 0; k < Knots; k++) { mean[k] = planAge < Horizon ? At(mean, planAge + k * KnotTime) : 0f; sigma[k] = 0.45f; }
            planAge = 0f;
            track.Ensure(s + car.speed * Horizon + 60f);
            for (int round = 0; round < Rounds; round++)
            {
                for (int i = 0; i < Samples; i++)
                {
                    var c = samples[i];
                    for (int k = 0; k < Knots; k++)
                        c[k] = i == 0 ? mean[k] : Clamp(mean[k] + sigma[k] * Gauss(), -MaxAngle, MaxAngle);
                    costs[i] = Try(car, track, s, c);
                    order[i] = i;
                }
                Array.Sort(costs, order);
                for (int k = 0; k < Knots; k++)
                {
                    float m = 0f, v = 0f;
                    for (int e = 0; e < Elites; e++) m += samples[order[e]][k];
                    m /= Elites;
                    for (int e = 0; e < Elites; e++) { float d = samples[order[e]][k] - m; v += d * d; }
                    mean[k] = m; sigma[k] = MathF.Sqrt(v / Elites) + 0.03f;
                }
            }
        }

        float Gauss() // sum of uniforms: near enough to a bell curve
            => (rng.Next() + rng.Next() + rng.Next() + rng.Next() - 2f) * 1.73f;

        /// <summary>Drives the plan on a coarse copy of the car. Returns its cost (lower = better).</summary>
        float Try(DriftVehicleSim car, TrackPath track, float s, float[] plan)
        {
            float x = car.x, y = car.y, v = car.speed, nose = -car.slipAngle;
            float travel = v > 0.5f ? MathF.Atan2(car.vy, car.vx) : car.theta;
            int i = Math.Max(track.BaseIndex, (int)(s / TrackPath.Spacing)), first = i, last = track.EndIndex - 1;
            float cost = 0f;
            var road = track.Get(i);
            for (float t = 0f; t < Horizon; t += H)
            {
                float turning = Turning(car, nose, v, H);
                float full = car.p.turnRate * MathF.Min(1f, v / car.p.turnFullSpeed);
                float turn = Clamp(turning + NoseGain * (At(plan, t) - nose), -full, full);
                nose += (turn - turning) * H;
                travel += turning * H;
                v = MathF.Max(0.5f, v + car.SpeedChange(nose, v) * H);
                x += MathF.Cos(travel) * v * H; y += MathF.Sin(travel) * v * H;

                while (i < last && (x - road.x) * MathF.Cos(road.heading) + (y - road.y) * MathF.Sin(road.heading) > 0.5f * TrackPath.Spacing)
                    road = track.Get(++i);
                float lat = -(x - road.x) * MathF.Sin(road.heading) + (y - road.y) * MathF.Cos(road.heading);
                float over = MathF.Abs(lat) - (road.half - margin);
                if (over > 0f) cost += (over * over * 12f + over * 6f) * H;
                cost += lat * lat / (road.half * road.half) * 0.25f * H;
                cost -= style * MathF.Min(MathF.Abs(nose), 0.75f) * H;
            }
            for (int k = 1; k < Knots; k++) { float d = plan[k] - plan[k - 1]; cost += d * d * 0.05f; }
            float off = Wrap(travel - road.heading);
            return cost + off * off * 2f - (i - first) * 0.05f;
        }
    }
}
