using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>Small deterministic random generator (mulberry32), so every course can be seeded.</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = seed == 0 ? 1u : (uint)seed; }

        public float Next()
        {
            uint t = s += 0x6D2B79F5u;
            t = (t ^ (t >> 15)) * (t | 1u);
            t ^= t + (t ^ (t >> 7)) * (t | 61u);
            return ((t ^ (t >> 14)) >> 8) / 16777216f;
        }

        public float Range(float a, float b) => a + (b - a) * Next();
    }

    /// <summary>
    /// Procedural road for the game modes, ported from the web game's generator: sweeping corners,
    /// medium corners, S-curves and hairpins, each entered and left through clothoid ramps (so the
    /// curvature is continuous). The generator keeps the overall heading near "north", so the road
    /// always progresses, and rejects candidates that would run within a road width of older road.
    ///
    /// Difficulty rises with distance (tighter radii, shorter straights, more hairpins). With a
    /// finish distance, the road becomes a long straight run-out after the finish line.
    ///
    /// Corner sizes suit the car: in the Drifto recordings its handling was measured from, corners are
    /// entered at about 100 km/h, slow the car to 65–80 km/h and have a radius of 27 m and up.
    /// </summary>
    /// <summary>Road character of a level.</summary>
    public enum CourseStyle
    {
        /// <summary>Countryside: sweepers, medium corners, S-bends, hairpins later on.</summary>
        Country,
        /// <summary>City: right-angle corners round blocks, lane-change chicanes, long straights.</summary>
        City,
        /// <summary>Mountain pass going downhill: hairpins and S-bends early and often, short straights.</summary>
        Downhill,
        /// <summary>Multi-storey car park: a wider lane between rows of pillars, right-angle turns, U-turns.</summary>
        CarPark,
    }

    public sealed class ProceduralCourse
    {
        public const float HalfWidth = 3.7f; // 7.4 m: two narrow lanes, about 3.5 car widths (Drifto recording)
        const float North = MathF.PI / 2f;
        const float Deg = MathF.PI / 180f;

        readonly Rng rng;
        readonly float finishAt, difficultyLength;
        readonly CourseStyle style;
        readonly float half;
        bool started;

        /// <summary>Road half-width for a style: the car park's lane between the pillar rows is wider.</summary>
        public static float HalfWidthFor(CourseStyle style) => style == CourseStyle.CarPark ? 5.5f : HalfWidth;

        public float FinishAt => finishAt;

        ProceduralCourse(int seed, float finishAt, float difficultyLength, CourseStyle style)
        {
            rng = new Rng(seed);
            this.style = style;
            half = HalfWidthFor(style);
            this.finishAt = finishAt;
            this.difficultyLength = difficultyLength;
        }

        /// <summary>Endless road: difficulty reaches its maximum after <paramref name="difficultyLength"/> metres.</summary>
        public static TrackPath Endless(int seed, float difficultyLength = 7000f, CourseStyle style = CourseStyle.Country) => Make(seed, 0f, difficultyLength, style);

        /// <summary>
        /// Start-to-finish road of <paramref name="length"/> metres: the same seed always gives the same course,
        /// so records on it are comparable. Difficulty ramps over the first 80% of the course.
        /// </summary>
        public static TrackPath Sprint(int seed, float length, CourseStyle style = CourseStyle.Country) => Make(seed, length, length * 0.8f, style);

        static TrackPath Make(int seed, float finishAt, float difficultyLength, CourseStyle style)
        {
            var gen = new ProceduralCourse(seed, finishAt, difficultyLength, style);
            var path = new TrackPath(0f, 0f, North, HalfWidthFor(style));
            path.Generator = gen.Next;
            if (style == CourseStyle.Downhill) path.Elevation = DownhillHeight();
            path.Ensure(500f);
            return path;
        }

        public float Difficulty(float s) => MathF.Min(1f, s / MathF.Max(1f, difficultyLength));

        /// <summary>
        /// Height profile of the downhill road: the grade (always downhill) eases in over the first 80 m,
        /// then rolls between about 4% and 10% (7% on average). Integrated once per metre and cached.
        /// </summary>
        public static Func<float, float> DownhillHeight()
        {
            var table = new List<float> { 0f };
            return s =>
            {
                if (s <= 0f) return 0f;
                int i = (int)s;
                while (table.Count <= i + 1)
                {
                    float m = table.Count - 0.5f; // midpoint of the next metre
                    float ease = MathF.Min(1f, m / 80f); ease = ease * ease * (3f - 2f * ease);
                    float grade = ease * (0.07f + 0.022f * MathF.Sin(m / 61f) + 0.009f * MathF.Sin(m / 19f + 0.7f));
                    table.Add(table[table.Count - 1] - grade);
                }
                float f = s - i;
                return table[i] + (table[i + 1] - table[i]) * f;
            };
        }

        IEnumerable<CurvePiece> Next(TrackPath path)
        {
            var list = new List<CurvePiece>();
            if (!started)
            {
                started = true;
                list.Add(Straight(90f));
                return list;
            }
            var end = path.Last;
            float s = path.Length;
            if (finishAt > 0f && s >= finishAt - 0.5f)
            {
                list.Add(Straight(400f)); // run-out after the finish line
                return list;
            }

            float d = Difficulty(s);
            float dev = WrapAngle(end.heading - North);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                list.Clear();
                // turn direction: tends to bring the road back toward north
                float sign = rng.Next() < 0.5f ? 1f : -1f;
                if (MathF.Abs(dev) > 35f * Deg && rng.Next() < 0.85f) sign = dev > 0 ? -1f : 1f;
                if (attempt > 9) sign = dev > 0 ? -1f : 1f;
                float room = 115f * Deg - sign * dev; // turn left before passing the heading limit
                float roll = rng.Next();
                float straight = rng.Range(12f, 55f) * (1f - 0.5f * d);

                if (style == CourseStyle.City)
                {
                    if (!CityPiece(list, d, sign, room, out straight)) continue;
                }
                else if (style == CourseStyle.CarPark)
                {
                    if (!CarParkPiece(list, s, d, sign, room, out straight)) continue;
                }
                else if (style == CourseStyle.Downhill)
                {
                    if (!DownhillPiece(list, s, d, sign, room, out straight)) continue;
                }
                else if (roll < 0.30f)
                {
                    float r = rng.Range(70f, 110f) - 20f * d;
                    float ang = MathF.Min(room, rng.Range(40f, 85f) * Deg);
                    if (ang < 20f * Deg) continue;
                    Corner(list, ang, r, sign, RoadFeature.Sweeper);
                }
                else if (roll < 0.60f)
                {
                    float r = rng.Range(38f, 58f) - 8f * d;
                    float ang = MathF.Min(room, rng.Range(60f, 110f) * Deg);
                    if (ang < 30f * Deg) continue;
                    Corner(list, ang, r, sign, r < 45f ? RoadFeature.Tight : RoadFeature.Gentle);
                }
                else if (roll < 0.82f)
                {
                    float r1 = rng.Range(38f, 60f) - 8f * d, r2 = rng.Range(38f, 60f) - 8f * d;
                    float a1 = MathF.Min(room, rng.Range(45f, 85f) * Deg);
                    float a2 = rng.Range(45f, 85f) * Deg;
                    if (a1 < 25f * Deg) continue;
                    Corner(list, a1, r1, sign, RoadFeature.SBend);
                    list.Add(new CurvePiece(rng.Range(4f, 14f), 0f, 0f, half, (byte)RoadFeature.SBend));
                    Corner(list, a2, r2, -sign, RoadFeature.SBend);
                }
                else
                {
                    // hairpins: never in the first 600 m, more likely later
                    if (s < 600f || rng.Next() > 0.35f + 0.5f * d) continue;
                    float r = rng.Range(28f, 35f) - 3f * d;
                    float ang = MathF.Min(room, rng.Range(130f, 170f) * Deg);
                    if (ang < 100f * Deg) continue;
                    Corner(list, ang, r, sign, RoadFeature.Hairpin);
                }
                list.Add(Straight(straight));

                if (finishAt > 0f && s + Length(list) > finishAt) continue; // corners end before the line
                if (!Clear(path, list, out float endHeading)) continue;
                if (MathF.Abs(WrapAngle(endHeading - North)) > 125f * Deg) continue;
                return list;
            }

            list.Clear();
            if (finishAt > 0f && s > finishAt - 300f)
            {
                list.Add(Straight(finishAt - s)); // final straight to the line
                return list;
            }
            // fallback: an easy turn back toward north, then a straight
            float back = MathF.Min(MathF.Abs(dev), 60f * Deg);
            if (back > 5f * Deg) Corner(list, back, 120f, dev > 0 ? -1f : 1f, RoadFeature.Gentle);
            list.Add(Straight(40f));
            return list;
        }

        /// <summary>
        /// City: mostly right-angle corners (radius 27–42 m, tighter later), some lane-change chicanes and
        /// gentle bends, and block-length straights between them.
        /// </summary>
        bool CityPiece(List<CurvePiece> list, float d, float sign, float room, out float straight)
        {
            straight = rng.Range(30f, 85f) * (1f - 0.35f * d);
            float roll = rng.Next();
            if (roll < 0.58f)
            {
                float r = rng.Range(31f, 42f) - 4f * d;
                float ang = MathF.Min(room, rng.Range(82f, 96f) * Deg);
                if (ang < 70f * Deg) return false;
                Corner(list, ang, r, sign, r < 35f ? RoadFeature.Tight : RoadFeature.Gentle);
            }
            else if (roll < 0.82f)
            {
                // lane change: a short S
                float r = rng.Range(38f, 54f), a = rng.Range(24f, 38f) * Deg;
                if (room < a) return false;
                Corner(list, a, r, sign, RoadFeature.SBend);
                list.Add(new CurvePiece(rng.Range(3f, 8f), 0f, 0f, half, (byte)RoadFeature.SBend));
                Corner(list, a, r, -sign, RoadFeature.SBend);
            }
            else
            {
                float r = rng.Range(55f, 85f);
                float ang = MathF.Min(room, rng.Range(35f, 60f) * Deg);
                if (ang < 25f * Deg) return false;
                Corner(list, ang, r, sign, RoadFeature.Sweeper);
            }
            return true;
        }

        /// <summary>
        /// Car park: right-angle turns round the end of a row (radius 21–27 m, tighter later), U-turns into the
        /// next aisle, quick chicanes; short aisles between them.
        /// </summary>
        bool CarParkPiece(List<CurvePiece> list, float s, float d, float sign, float room, out float straight)
        {
            straight = rng.Range(16f, 46f) * (1f - 0.35f * d);
            float roll = rng.Next();
            if (roll < 0.55f)
            {
                float r = rng.Range(24f, 28f) - 3f * d;
                float ang = MathF.Min(room, rng.Range(84f, 96f) * Deg);
                if (ang < 70f * Deg) return false;
                Corner(list, ang, r, sign, RoadFeature.Tight);
            }
            else if (roll < 0.78f)
            {
                float r = rng.Range(28f, 36f), a = rng.Range(28f, 42f) * Deg;
                if (room < a) return false;
                Corner(list, a, r, sign, RoadFeature.SBend);
                list.Add(new CurvePiece(rng.Range(2f, 6f), 0f, 0f, half, (byte)RoadFeature.SBend));
                Corner(list, a, r, -sign, RoadFeature.SBend);
            }
            else
            {
                if (s < 150f) return false;
                float r = rng.Range(21f, 24f);
                float ang = MathF.Min(room, rng.Range(160f, 178f) * Deg);
                if (ang < 120f * Deg) return false;
                Corner(list, ang, r, sign, RoadFeature.Hairpin);
            }
            return true;
        }

        /// <summary>
        /// Downhill mountain pass: hairpins from 250 m on (more later), tight corners and S-bends,
        /// short straights. Few long sweepers.
        /// </summary>
        bool DownhillPiece(List<CurvePiece> list, float s, float d, float sign, float room, out float straight)
        {
            straight = rng.Range(10f, 38f) * (1f - 0.4f * d);
            float roll = rng.Next();
            if (roll < 0.45f)
            {
                if (s < 200f || rng.Next() > 0.8f + 0.2f * d) return false;
                float r = rng.Range(28f, 34f) - 2f * d;
                float ang = MathF.Min(room, rng.Range(140f, 175f) * Deg);
                if (ang < 110f * Deg) return false;
                Corner(list, ang, r, sign, RoadFeature.Hairpin);
            }
            else if (roll < 0.72f)
            {
                float r1 = rng.Range(36f, 50f) - 5f * d, r2 = rng.Range(36f, 50f) - 5f * d;
                float a1 = MathF.Min(room, rng.Range(50f, 90f) * Deg), a2 = rng.Range(50f, 90f) * Deg;
                if (a1 < 30f * Deg) return false;
                Corner(list, a1, r1, sign, RoadFeature.SBend);
                list.Add(new CurvePiece(rng.Range(3f, 10f), 0f, 0f, half, (byte)RoadFeature.SBend));
                Corner(list, a2, r2, -sign, RoadFeature.SBend);
            }
            else if (roll < 0.93f)
            {
                float r = rng.Range(37f, 52f) - 7f * d;
                float ang = MathF.Min(room, rng.Range(60f, 110f) * Deg);
                if (ang < 35f * Deg) return false;
                Corner(list, ang, r, sign, r < 42f ? RoadFeature.Tight : RoadFeature.Gentle);
            }
            else
            {
                float r = rng.Range(60f, 90f);
                float ang = MathF.Min(room, rng.Range(35f, 70f) * Deg);
                if (ang < 20f * Deg) return false;
                Corner(list, ang, r, sign, RoadFeature.Sweeper);
            }
            return true;
        }

        static float Length(List<CurvePiece> list)
        {
            float l = 0f;
            foreach (var p in list) l += p.length;
            return l;
        }

        CurvePiece Straight(float len) => new CurvePiece(len, 0f, 0f, half, (byte)RoadFeature.Straight);

        void Corner(List<CurvePiece> list, float angle, float radius, float sign, RoadFeature f)
        {
            float k = sign / radius;
            float arc = angle * radius;
            float ramp = MathF.Min(26f, MathF.Max(8f, arc * 0.35f));
            float mid = MathF.Max(0f, arc - ramp); // the two ramps add ramp/2 of turn each
            list.Add(new CurvePiece(ramp, 0f, k, half, (byte)f));
            if (mid > 0.5f) list.Add(new CurvePiece(mid, k, k, half, (byte)f));
            list.Add(new CurvePiece(ramp, k, 0f, half, (byte)f));
        }

        /// <summary>
        /// Integrates the candidate from the end of the road and checks that it never comes within a
        /// road width (plus a verge) of older road, or of its own earlier part (hairpin legs).
        /// </summary>
        bool Clear(TrackPath path, List<CurvePiece> pieces, out float endHeading)
        {
            float clearance = 2f * half + 18f;
            float c2 = clearance * clearance;
            var last = path.Last;
            float x = last.x, y = last.y, h = last.heading, kp = last.k;
            int newest = path.EndIndex - 45;
            var own = new List<(float x, float y)>();
            int step = 0;
            foreach (var p in pieces)
            {
                int n = Math.Max(1, (int)MathF.Round(p.length / TrackPath.Spacing));
                for (int i = 1; i <= n; i++)
                {
                    float k = p.k0 + (p.k1 - p.k0) * (i / (float)n);
                    float nh = h + (k + kp) * 0.5f * TrackPath.Spacing;
                    float hm = (h + nh) * 0.5f;
                    x += MathF.Cos(hm) * TrackPath.Spacing; y += MathF.Sin(hm) * TrackPath.Spacing;
                    h = nh; kp = k;
                    if (++step % 4 != 0) continue;
                    for (int j = 0; j < own.Count - 24; j++)
                    {
                        float dx = own[j].x - x, dy = own[j].y - y;
                        if (dx * dx + dy * dy < c2) { endHeading = h; return false; }
                    }
                    own.Add((x, y));
                    for (int gi = path.BaseIndex; gi < newest; gi += 2)
                    {
                        var q = path.Get(gi);
                        float dx = q.x - x, dy = q.y - y;
                        if (dx * dx + dy * dy < c2) { endHeading = h; return false; }
                    }
                }
            }
            endHeading = h;
            return true;
        }

        static float WrapAngle(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }
    }
}
