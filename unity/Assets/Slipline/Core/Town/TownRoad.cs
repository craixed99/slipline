using System;

namespace Slipline.Core
{
    /// <summary>
    /// The town's lap as a road to drive round and round: its heights, the surface to the left and right of it with the
    /// kerbs, and the room for the camera between the houses.
    /// </summary>
    public sealed class TownRoad
    {
        /// <summary>Metre of the lap where it starts and ends, painted on the road under the gantry (LINE in street.py).</summary>
        public const float Line = 7.5f;

        public readonly TownFile file;
        /// <summary>Metres per lap.</summary>
        public int Lap => file.length;

        public TownRoad(TownFile file) { this.file = file; }

        /// <summary>A road without an end, once round the town per lap. Every drive needs its own, as it is forgotten
        /// behind the car.</summary>
        public TrackPath Drive()
        {
            var track = TrackPath.Loop(file.lap);
            track.Elevation = Height;
            track.Beside = Beside;
            return track;
        }

        int Wrap(int i) => (i % file.length + file.length) % file.length;

        /// <summary>Metre of the lap (0 to its length) at a distance driven.</summary>
        public float InLap(float s) { float l = s % file.length; return l < 0f ? l + file.length : l; }

        /// <summary>Height of the middle of the road: a smooth curve through the heights of the metres.</summary>
        float Height(float s)
        {
            int i = (int)MathF.Floor(s); float t = s - i;
            var h = file.height;
            float a = h[Wrap(i - 1)], b = h[Wrap(i)], c = h[Wrap(i + 1)], d = h[Wrap(i + 2)];
            return b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
        }

        /// <summary>Height of the ground (m above the middle of the road), <paramref name="lateral"/> metres to the left of it.</summary>
        public float Beside(float s, float lateral)
        {
            float fs = MathF.Floor(s), f = lateral / file.acrossStep + (file.across - 1) * 0.5f;
            f = MathF.Max(0f, MathF.Min(file.across - 1.001f, f));
            int j = (int)f, i = Wrap((int)fs), i1 = Wrap((int)fs + 1); float t = f - j, u = s - fs;
            float Row(int k) => file.profile[k * file.across + j] * (1f - t) + file.profile[k * file.across + j + 1] * t;
            return (Row(i) * (1f - u) + Row(i1) * u) * 0.01f;
        }

        /// <summary>The camera keeps this far from houses and trees (m).</summary>
        const float Clear = 0.6f;

        /// <summary>
        /// How much of the camera's arm fits between the houses and trees beside the road: 1 = all of it.
        /// </summary>
        /// <param name="q">Where the car is on the road.</param>
        /// <param name="x">Position of the car (m), y likewise.</param>
        /// <param name="dx">From the car to the camera, seen from above (m), dy likewise.</param>
        public static float CameraRoom(TrackPath track, in TrackQuery q, float x, float y, float dx, float dy)
        {
            float arm = MathF.Sqrt(dx * dx + dy * dy);
            int steps = Math.Max(1, (int)MathF.Ceiling(arm / 0.5f)), i = q.index;
            float before = float.MaxValue;
            for (int k = 0; k <= steps; k++)
            {
                float f = (float)k / steps, px = x + dx * f, py = y + dy * f;
                TrackSample r = default; float hc = 1f, hs = 0f;
                for (int n = 0; n < 4; n++)
                {
                    r = track.Get(i); hc = MathF.Cos(r.heading); hs = MathF.Sin(r.heading);
                    int d = (int)MathF.Round((px - r.x) * hc + (py - r.y) * hs);
                    if (d == 0) break;
                    i = Math.Max(track.BaseIndex, Math.Min(track.EndIndex - 1, i + d));
                }
                float lat = (py - r.y) * hc - (px - r.x) * hs;
                float free = r.half + (lat > 0f ? r.sightLeft : r.sightRight) - Clear - MathF.Abs(lat);
                if (free < 0f) return k == 0 ? 0f : (k - 1 + before / (before - free)) / steps;
                before = free;
            }
            return 1f;
        }
    }
}
