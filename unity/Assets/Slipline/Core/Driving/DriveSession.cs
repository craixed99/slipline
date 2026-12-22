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
        /// <summary>How much of gravity along a sloping road acts on the car (downhill level).</summary>
        public float slopeGravity = 0.85f;

        public readonly DriftVehicleSim car;
        public readonly TrackPath track;
        public TrackQuery q;
        public float time;
        public bool onGrass, offRoad;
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
            offRoad = false; onGrass = false;
            SavePrev();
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

            float absLat = MathF.Abs(q.lateral);
            onGrass = absLat > q.half + grassMargin;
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
            offRoad = absLat > q.half + offRoadLimit;
        }
    }
}
