using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>One centreline sample, 1 m apart.</summary>
    public struct TrackSample
    {
        public float x, y;
        /// <summary>Direction of travel (rad, counter-clockwise from +x).</summary>
        public float heading;
        /// <summary>Curvature (1/m), positive = turning left.</summary>
        public float k;
        /// <summary>Road half width (m).</summary>
        public float half;
        /// <summary>Feature label for the test course and debugging.</summary>
        public byte feature;
        /// <summary>Firm ground (pavement) beyond the road edge, before grass begins (m).</summary>
        public float hardLeft, hardRight;
        /// <summary>Room beyond the road edge before the first wall, hedge or post (m); 0 = open country.</summary>
        public float roomLeft, roomRight;
        /// <summary>Room for the camera beyond the road edge, before the first house or tree (m).</summary>
        public float sightLeft, sightRight;
    }

    /// <summary>Result of projecting a position onto the track.</summary>
    public struct TrackQuery
    {
        /// <summary>Global index of the sample before the projection.</summary>
        public int index;
        /// <summary>Distance along the road (m).</summary>
        public float s;
        /// <summary>Signed distance from the centreline, positive = left (m).</summary>
        public float lateral;
        public float heading;
        public float k;
        public float half;
        public byte feature;
    }

    /// <summary>A piece of road described by curvature: ramps from k0 to k1 over its length.</summary>
    public struct CurvePiece
    {
        public float length, k0, k1, half;
        public byte feature;
        public CurvePiece(float length, float k0, float k1, float half, byte feature)
        { this.length = length; this.k0 = k0; this.k1 = k1; this.half = half; this.feature = feature; }
    }

    /// <summary>
    /// Continuous road centreline, sampled every <see cref="Spacing"/> metres and built by
    /// integrating curvature. Because curvature is continuous (pieces ramp linearly, i.e.
    /// clothoids), the road has no kinks. Samples behind the player can be trimmed, so the road
    /// can be infinite: indices are global and never reused.
    /// </summary>
    public class TrackPath
    {
        public const float Spacing = 1f;

        readonly List<TrackSample> samples = new List<TrackSample>(4096);
        /// <summary>Global index of samples[0] (after trimming).</summary>
        public int BaseIndex { get; private set; }
        public int EndIndex => BaseIndex + samples.Count;
        public float Length => (EndIndex - 1) * Spacing;

        readonly Queue<CurvePiece> pending = new Queue<CurvePiece>();
        CurvePiece cur;
        float curPos; // metres into the current piece
        bool hasCur;

        /// <summary>Called when the path needs more pieces (an endless generator plugs in here).</summary>
        public Func<TrackPath, IEnumerable<CurvePiece>> Generator;

        /// <summary>Road height (m) at distance s, or null for a flat road. Must be smooth.</summary>
        public Func<float, float> Elevation;

        /// <summary>Height of the road surface at distance s (0 on a flat road).</summary>
        public float Z(float s) => Elevation != null ? Elevation(s) : 0f;

        /// <summary>Height of the ground beside the middle of the road, relative to it, at distance s and metres to the
        /// left (kerbs, pavements), or null if the road is level from side to side.</summary>
        public Func<float, float, float> Beside;

        /// <summary>Height of the ground at distance s, <paramref name="lateral"/> metres to the left of the road's middle.</summary>
        public float Ground(float s, float lateral) => Z(s) + (Beside != null ? Beside(s, lateral) : 0f);

        /// <summary>Slope along the road at distance s (rise per metre; negative going downhill).</summary>
        public float Grade(float s) => Elevation != null ? (Elevation(s + 0.5f) - Elevation(s - 0.5f)) : 0f;

        public TrackPath(float x, float y, float heading, float half)
        {
            samples.Add(new TrackSample { x = x, y = y, heading = heading, k = 0, half = half });
        }

        /// <summary>One lap of a closed road, to be driven round and round (null = the road is made of pieces).</summary>
        TrackSample[] lap;
        float turnPerLap;

        /// <summary>A closed road from ready-made samples, one per metre; the last one is a metre before the first.</summary>
        public static TrackPath Loop(TrackSample[] lap)
        {
            var path = new TrackPath(0f, 0f, 0f, 0f) { lap = lap };
            path.turnPerLap = 2f * MathF.PI * MathF.Round((lap[lap.Length - 1].heading - lap[0].heading) / (2f * MathF.PI));
            path.samples[0] = lap[0];
            path.Ensure(100f);
            return path;
        }

        /// <summary>
        /// No road at all, but flat ground in every direction, without an edge or anything standing on it. The rules of driving
        /// need a road, so this is one that is wider than anybody can drive. It starts at the origin, facing north.
        /// </summary>
        public static TrackPath Plane()
        {
            var path = new TrackPath(0f, 0f, MathF.PI / 2f, 1e6f);
            path.samples.Add(new TrackSample { x = 0f, y = Spacing, heading = MathF.PI / 2f, half = 1e6f });
            return path;
        }

        /// <summary>Whether walls and hedges stand beside the road, so that touching them matters.</summary>
        public bool HasWalls => lap != null;

        public TrackSample Get(int globalIndex) => samples[globalIndex - BaseIndex];
        public TrackSample Last => samples[samples.Count - 1];

        public void Enqueue(CurvePiece piece) => pending.Enqueue(piece);

        /// <summary>Generate until the road reaches at least distance <paramref name="s"/>.</summary>
        public void Ensure(float s)
        {
            while (Length < s)
            {
                if (lap != null)
                {
                    var next = lap[EndIndex % lap.Length];
                    next.heading += EndIndex / lap.Length * turnPerLap;
                    samples.Add(next);
                    continue;
                }
                if (!hasCur)
                {
                    if (pending.Count == 0)
                    {
                        if (Generator == null) return;
                        foreach (var pc in Generator(this)) pending.Enqueue(pc);
                        if (pending.Count == 0) return;
                    }
                    cur = pending.Dequeue(); curPos = 0; hasCur = true;
                }
                // advance one sample along the current piece (midpoint integration of heading)
                var last = samples[samples.Count - 1];
                float t1 = (curPos + Spacing) / cur.length;
                float k1 = cur.k0 + (cur.k1 - cur.k0) * MathF.Min(1f, t1);
                float h0 = last.heading;
                float h1 = h0 + 0.5f * (last.k + k1) * Spacing;
                float hm = 0.5f * (h0 + h1);
                samples.Add(new TrackSample
                {
                    x = last.x + MathF.Cos(hm) * Spacing,
                    y = last.y + MathF.Sin(hm) * Spacing,
                    heading = h1, k = k1, half = cur.half, feature = cur.feature,
                });
                curPos += Spacing;
                if (curPos >= cur.length - 1e-4f) hasCur = false;
            }
        }

        /// <summary>Drop samples more than <paramref name="keepBehind"/> metres behind distance s.</summary>
        public void Trim(float s, float keepBehind = 120f)
        {
            int drop = (int)((s - keepBehind) / Spacing) - BaseIndex;
            if (drop > 0 && drop < samples.Count - 2)
            {
                samples.RemoveRange(0, drop);
                BaseIndex += drop;
            }
        }

        /// <summary>Point at distance s and lateral offset (positive = left).</summary>
        public (float x, float y, float heading) PointAt(float s, float lateral = 0f)
        {
            float f = s / Spacing;
            int i = Math.Max(BaseIndex, Math.Min(EndIndex - 2, (int)MathF.Floor(f)));
            float t = MathF.Max(0f, MathF.Min(1f, f - i));
            var a = Get(i); var b = Get(i + 1);
            float h = a.heading + (b.heading - a.heading) * t;
            float px = a.x + (b.x - a.x) * t - MathF.Sin(h) * lateral;
            float py = a.y + (b.y - a.y) * t + MathF.Cos(h) * lateral;
            return (px, py, h);
        }

        /// <summary>Curvature at distance s (1/m, positive = turning left).</summary>
        public float CurvatureAt(float s)
        {
            float f = s / Spacing;
            int i = Math.Max(BaseIndex, Math.Min(EndIndex - 2, (int)MathF.Floor(f)));
            float t = MathF.Max(0f, MathF.Min(1f, f - i));
            return Get(i).k + (Get(i + 1).k - Get(i).k) * t;
        }

        /// <summary>
        /// Project a position onto the road, searching near <paramref name="hint"/> (the previous
        /// result's index). Cheap enough to call every physics step.
        /// </summary>
        public TrackQuery Query(float px, float py, int hint)
        {
            int lo = Math.Max(BaseIndex, hint - 40), hi = Math.Min(EndIndex - 2, hint + 60);
            if (hint < BaseIndex || hint > EndIndex - 2) { lo = BaseIndex; hi = EndIndex - 2; }
            int best = lo; float bestD = float.MaxValue;
            for (int i = lo; i <= hi; i++)
            {
                var a = Get(i);
                float dx = px - a.x, dy = py - a.y, d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = i; }
            }
            // choose the segment (best-1..best or best..best+1) the point projects onto
            int i0 = best;
            if (best > BaseIndex)
            {
                var pa = Get(best);
                float tx = MathF.Cos(pa.heading), ty = MathF.Sin(pa.heading);
                if ((px - pa.x) * tx + (py - pa.y) * ty < 0) i0 = best - 1;
            }
            i0 = Math.Min(i0, EndIndex - 2);
            var s0 = Get(i0); var s1 = Get(i0 + 1);
            float sx = s1.x - s0.x, sy = s1.y - s0.y, len2 = sx * sx + sy * sy;
            float t = len2 > 0 ? ((px - s0.x) * sx + (py - s0.y) * sy) / len2 : 0f;
            t = MathF.Max(0f, MathF.Min(1f, t));
            float cx = s0.x + sx * t, cy = s0.y + sy * t;
            float len = MathF.Sqrt(len2);
            float lat = len > 0 ? ((px - cx) * -sy + (py - cy) * sx) / len : 0f;
            return new TrackQuery
            {
                index = i0,
                s = (i0 + t) * Spacing,
                lateral = lat,
                heading = s0.heading + (s1.heading - s0.heading) * t,
                k = s0.k + (s1.k - s0.k) * t,
                half = s0.half,
                feature = s0.feature,
            };
        }

        public IEnumerable<TrackSample> All() => samples;
    }
}
