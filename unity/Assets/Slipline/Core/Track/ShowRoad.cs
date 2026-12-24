using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>
    /// The endless road behind the menu: long bends, left and right in turn, made for one steady drift after
    /// another (<see cref="ShowDriver"/>).
    ///
    /// The road is drawn by a drift instead of the other way round. The reference car's handling law says how
    /// fast it turns and slows down at every drift angle, so a smooth change of angle, then a long hold, gives the
    /// line the car would take, and the road is laid along it.
    /// </summary>
    public sealed class ShowRoad
    {
        /// <summary>Speed (m/s) the drawing starts with; start the car with the same.</summary>
        public const float StartSpeed = 25f;

        const float North = MathF.PI / 2f, Deg = MathF.PI / 180f, Step = 1f / 60f;

        readonly Rng rng;
        readonly DriftVehicleSim car = new DriftVehicleSim(new VehicleParams().WithGameTune());
        float speed = StartSpeed, angle; // of the drift being drawn (rad, + = nose left of the travel)

        ShowRoad(int seed) { rng = new Rng(seed); }

        public static TrackPath Create(int seed)
        {
            var road = new ShowRoad(seed);
            var path = new TrackPath(0f, 0f, North, ProceduralCourse.HalfWidth) { Generator = road.NextBend };
            path.Enqueue(new CurvePiece(12f, 0f, 0f, ProceduralCourse.HalfWidth, (byte)RoadFeature.Straight));
            path.Ensure(500f);
            return path;
        }

        IEnumerable<CurvePiece> NextBend(TrackPath path)
        {
            var bend = new List<CurvePiece>();
            float k = path.Last.k, heading = path.Last.heading - North;
            float from = angle, side = from != 0f ? -MathF.Sign(from) : rng.Next() < 0.5f ? 1f : -1f;
            float hold = rng.Range(31f, 36f) * Deg * side, swing = rng.Range(1.5f, 1.7f);
            // where the bend ends: the road snakes 50 to 70 degrees to either side of north and never meets itself
            float turnTo = rng.Range(50f, 70f) * Deg;
            float metre = 0f;
            for (float t = 0f; t < 15f; t += Step)
            {
                float f = MathF.Min(1f, t / swing);
                angle = from + (hold - from) * f * f * f * (f * (6f * f - 15f) + 10f);
                float turn = MathF.Sign(angle) * car.TurningForce(angle, speed) / speed; // rad/s
                speed += car.SpeedChange(angle, speed) * Step;
                heading += turn * Step;
                metre += speed * Step;
                if (metre >= TrackPath.Spacing)
                {
                    metre -= TrackPath.Spacing;
                    bend.Add(new CurvePiece(TrackPath.Spacing, k, turn / speed, ProceduralCourse.HalfWidth, (byte)RoadFeature.Sweeper));
                    k = turn / speed;
                }
                if (f >= 1f && heading * side >= turnTo) break;
            }
            return bend;
        }
    }
}
