using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>Road feature labels (shown in the debug HUD; used by tests).</summary>
    public enum RoadFeature : byte
    {
        Straight = 0, Gentle = 1, Tight = 2, SBend = 3, Hairpin = 4, Sweeper = 5,
    }

    /// <summary>
    /// The physics test course: a repeating, deterministic sequence containing every corner type
    /// the handling must cope with. Each cycle is mirrored relative to the previous one, so the
    /// road weaves left and right but always progresses in the same overall direction.
    ///
    ///   straight, gentle corner (R110, 50° and back), tight corner (R34, 90° and back),
    ///   S-bend (R45, 60° / -120° / 60°), hairpin pair (R24, 180° each, a switchback),
    ///   long sweeper (R85, 140° and back).
    ///
    /// Every corner is entered and left through a clothoid ramp, so curvature is continuous.
    /// </summary>
    public static class TestCourse
    {
        public const float HalfWidth = 3.7f; // 7.4 m: two narrow lanes, about 3.5 car widths (Drifto recording)
        /// <summary>Length of the clothoid ramp in and out of every corner (m).</summary>
        public const float Ramp = 14f;

        public static TrackPath Create(float x = 0f, float y = 0f, float heading = MathF.PI / 2f)
        {
            var path = new TrackPath(x, y, heading, HalfWidth);
            int cycle = 0;
            path.Generator = _ => Cycle(cycle++ % 2 == 0 ? 1f : -1f);
            path.Ensure(400f);
            return path;
        }

        static IEnumerable<CurvePiece> Cycle(float m)
        {
            var list = new List<CurvePiece>();
            void Straight(float len) => list.Add(new CurvePiece(len, 0, 0, HalfWidth, (byte)RoadFeature.Straight));
            void Corner(float radius, float angleDeg, RoadFeature f)
            {
                float k = MathF.Sign(angleDeg) / radius;
                float total = MathF.Abs(angleDeg) * MathF.PI / 180f;
                // the two ramps contribute k*Ramp/2 each, so the constant part covers the rest
                float arc = MathF.Max(0f, total / MathF.Abs(k) - Ramp);
                list.Add(new CurvePiece(Ramp, 0, k, HalfWidth, (byte)f));
                if (arc > 0) list.Add(new CurvePiece(arc, k, k, HalfWidth, (byte)f));
                list.Add(new CurvePiece(Ramp, k, 0, HalfWidth, (byte)f));
            }

            Straight(140);
            Corner(110, 50 * m, RoadFeature.Gentle); Straight(40); Corner(110, -50 * m, RoadFeature.Gentle);
            Straight(70);
            Corner(34, 90 * m, RoadFeature.Tight); Straight(55); Corner(34, -90 * m, RoadFeature.Tight);
            Straight(70);
            Corner(45, 60 * m, RoadFeature.SBend); Corner(45, -120 * m, RoadFeature.SBend); Corner(45, 60 * m, RoadFeature.SBend);
            Straight(70);
            Corner(24, 180 * m, RoadFeature.Hairpin); Straight(45); Corner(24, -180 * m, RoadFeature.Hairpin);
            Straight(70);
            Corner(85, 140 * m, RoadFeature.Sweeper); Straight(30); Corner(85, -140 * m, RoadFeature.Sweeper);
            return list;
        }
    }
}
