using System;

namespace Slipline.Core
{
    /// <summary>
    /// Runs the vehicle on a track at a fixed timestep, independent of the render frame rate:
    /// feed it real frame times, and it steps the simulation in whole 1/120 s steps and reports
    /// an interpolation factor for rendering. Also applies the road surface (tarmac or grass)
    /// and detects leaving the road.
    ///
    /// Used by the Unity VehicleController and by the .NET tests, so both run identical code.
    /// </summary>
    public class DriveSession
    {
        public const float Dt = 1f / 120f;
        /// <summary>Never run more than this many steps per frame (avoids a spiral of death after a hitch).</summary>
        public const int MaxStepsPerFrame = 12;

        /// <summary>Grass starts this far beyond the road edge (the kerb).</summary>
        public float grassMargin = 0.35f;
        public float grassGrip = 0.62f;
        public float grassDrag = 1.8f;
        /// <summary>Lateral distance beyond the edge at which the car counts as off the road.</summary>
        public float offRoadLimit = 4.2f;
        /// <summary>Multiplies all grip. Hook for a difficulty grip drop-off (1 = none).</summary>
        public float gripScale = 1f;
        /// <summary>Size of the car body (m): walls beside the road stop it, not the middle of the car.</summary>
        public float bodyLength = 4.6f, bodyWidth = 1.8f;
        /// <summary>How much of gravity along a sloping road acts on the car (downhill level).</summary>
        public float slopeGravity = 0.85f;

        public readonly DriftVehicleSim car;
        public readonly TrackPath track;
        public TrackQuery q;
        public float time;
        public bool onGrass, offRoad;
        /// <summary>Whether the car crashed into something beside the road (until it is clear of it again).</summary>
        public bool hitWall;
        /// <summary>Scraping along a wall right now, for how long (s, falls again afterwards), and how hard it began (m/s).</summary>
        public bool touching;
        public float scrapeTime, impact;
        /// <summary>Metres between the car body and the nearest wall beside the road.</summary>
        public float wallDistance = 99f;
        /// <summary>Called after every physics step taken by <see cref="Advance"/> (game rules hook in here).</summary>
        public Action AfterStep;

        // previous state, for render interpolation
        public float prevX, prevY, prevTheta;
        float acc;
        int hint;

        public DriveSession(DriftVehicleSim car, TrackPath track)
        {
            this.car = car; this.track = track;
            q = track.Query(car.x, car.y, 0);
            hint = q.index;
            SavePrev();
        }

        /// <summary>Puts the car on the road at distance s, pointing along it.</summary>
        public void Respawn(float s, float speed)
        {
            track.Ensure(s + 50f);
            var p = track.PointAt(s);
            car.Reset(p.x, p.y, p.heading, speed);
            q = track.Query(car.x, car.y, (int)s);
            hint = q.index;
            offRoad = onGrass = hitWall = touching = false; scrapeTime = 0f; wallDistance = 99f;
            SavePrev();
        }

        // places round the car body, as shares of its half length and half width
        static readonly float[] Outline = { 1f, 0f, 1f, 0.8f, 1f, -0.8f, 0.55f, 1f, 0.55f, -1f, 0f, 1f, 0f, -1f, -0.55f, 1f, -0.55f, -1f, -1f, 0.8f, -1f, -0.8f, -1f, 0f };

        /// <summary>
        /// Metres between the car body and the nearest wall, hedge or post beside the road (negative = into it), and the
        /// direction away from it. Every place round the body is compared with the room at its own metre of the road.
        /// </summary>
        /// <param name="lever">How much a push there turns the car (m, + = to the left).</param>
        /// <param name="open">Nothing stands there: the road just ends.</param>
        public float WallDistance(out float nx, out float ny, out float lever, out bool open)
        {
            float c = MathF.Cos(car.theta), sn = MathF.Sin(car.theta), best = float.MaxValue;
            nx = ny = lever = 0f; open = false;
            for (int k = 0; k < Outline.Length; k += 2)
            {
                float a = Outline[k] * bodyLength * 0.5f, b = Outline[k + 1] * bodyWidth * 0.5f;
                float px = car.x + c * a - sn * b, py = car.y + sn * a + c * b;
                int i = q.index;
                TrackSample r = default; float hc = 1f, hs = 0f;
                for (int step = 0; step < 3; step++)
                {
                    r = track.Get(i); hc = MathF.Cos(r.heading); hs = MathF.Sin(r.heading);
                    int d = (int)MathF.Round((px - r.x) * hc + (py - r.y) * hs);
                    if (d == 0) break;
                    i = Math.Max(track.BaseIndex, Math.Min(track.EndIndex - 1, i + d));
                }
                float lat = (py - r.y) * hc - (px - r.x) * hs, room = lat > 0f ? r.roomLeft : r.roomRight;
                float gap = r.half + room - MathF.Abs(lat);
                if (gap >= best) continue;
                best = gap; open = room >= OpenRoom;
                nx = lat > 0f ? hs : -hs; ny = lat > 0f ? -hc : hc;
                lever = (px - car.x) * ny - (py - car.y) * nx;
            }
            return best;
        }

        /// <summary>As much room as this means that nothing stands there: the road just ends (m).</summary>
        const float OpenRoom = 5.95f;
        /// <summary>A hit crashes the car when it goes into the wall faster than this (m/s) ...</summary>
        public const float CrashSpeed = 8f;
        /// <summary>... or when the wall is suddenly this deep in the car: it drove against the end of one (m).</summary>
        const float WallEnd = 0.45f;
        const float Bounce = 0.15f, WallFriction = 0.35f;
        /// <summary>How fast a hit turns the car (rad/s per m/s and metre of lever), and the most it does.</summary>
        const float Knock = 0.2f, MostKnock = 2.2f;

        /// <summary>
        /// Light touches scrape along the wall and cost speed; hard ones are a crash. Either way the car bounces off,
        /// loses speed to the friction, and is turned round the place where it was hit.
        /// </summary>
        void TouchWalls()
        {
            float gap = WallDistance(out float nx, out float ny, out float lever, out bool open);
            wallDistance = gap;
            if (gap >= 0f) { offRoad = hitWall = false; scrapeTime = MathF.Max(0f, scrapeTime - 4f * Dt); touching = false; return; }
            float into = -(car.vx * nx + car.vy * ny);
            bool againstEnd = !open && !touching && gap < -WallEnd;
            hitWall |= !open && (into > CrashSpeed || againstEnd);
            offRoad = open || hitWall;
            if (!touching) impact = againstEnd ? car.speed : into;
            touching = true;
            if (open) return;
            scrapeTime += Dt;
            if (againstEnd) { car.vx *= 0.2f; car.vy *= 0.2f; } // it stands in the way: that stops the car
            else if (into > 0f)
            {
                float push = into * (1f + Bounce);
                car.vx += nx * push; car.vy += ny * push;
                float v = MathF.Sqrt(car.vx * car.vx + car.vy * car.vy);
                float keep = MathF.Max(0f, 1f - WallFriction * push / MathF.Max(v, 0.1f));
                car.vx *= keep; car.vy *= keep;
                car.knock = MathF.Max(-MostKnock, MathF.Min(MostKnock, car.knock + Knock * push * lever));
            }
            float back = -gap * MathF.Min(1f, 20f * Dt);
            car.x += nx * back; car.y += ny * back;
        }

        void SavePrev() { prevX = car.x; prevY = car.y; prevTheta = car.theta; }

        /// <summary>Advance by real time; returns the number of physics steps taken.</summary>
        public int Advance(float frameDt, Func<DriveSession, VehicleInput> input)
        {
            acc += MathF.Min(frameDt, 0.25f);
            int n = 0;
            while (acc >= Dt && n < MaxStepsPerFrame)
            {
                StepOnce(input(this));
                AfterStep?.Invoke();
                acc -= Dt; n++;
            }
            if (n == MaxStepsPerFrame) acc = 0f;
            return n;
        }

        /// <summary>Fraction (0..1) of the way from the previous to the current physics state.</summary>
        public float Alpha => acc / Dt;

        public void StepOnce(in VehicleInput inp)
        {
            SavePrev();
            q = track.Query(car.x, car.y, hint);
            hint = q.index;
            track.Ensure(q.s + 500f);
            track.Trim(q.s);

            float absLat = MathF.Abs(q.lateral), firm = grassMargin;
            if (track.HasWalls) { var road = track.Get(q.index); firm = q.lateral > 0f ? road.hardLeft : road.hardRight; }
            onGrass = absLat > q.half + firm;
            car.surfaceGrip = (onGrass ? grassGrip : 1f) * gripScale;
            car.surfaceDrag = onGrass ? grassDrag : 0f;
            car.Step(inp, Dt);
            if (track.Elevation != null)
            {
                // gravity along the slope (the road's grade, in the road's direction)
                float a = -DriftVehicleSim.G * slopeGravity * track.Grade(q.s);
                car.vx += MathF.Cos(q.heading) * a * Dt;
                car.vy += MathF.Sin(q.heading) * a * Dt;
            }
            time += Dt;
            if (track.HasWalls) TouchWalls();
            else offRoad = absLat > q.half + offRoadLimit;
        }
    }
}
