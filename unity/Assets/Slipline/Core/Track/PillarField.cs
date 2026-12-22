using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>
    /// Car park pillars: a row on each side of the lane, every <see cref="Spacing"/> metres, just beyond the
    /// lane edge, except on the inside of turns (the open end of a row). The same list drives the collision check (here) and the drawn pillars (RoadBuilder), so
    /// what you see is what you hit. Generated as the track grows; pillars that would stand in another part
    /// of the lane (U-turn legs) are left out.
    /// </summary>
    public sealed class PillarField
    {
        public const float Spacing = 11f; // each side gets one every 22 m, the sides staggered
        public const float Offset = 2.4f;  // pillar centre beyond the lane edge (m)
        public const float Size = 0.9f;    // square side (m)

        public struct Pillar { public float x, y, s; }

        readonly TrackPath track;
        readonly List<Pillar> list = new List<Pillar>();
        float nextS;

        public PillarField(TrackPath track, float fromS = 0f) { this.track = track; nextS = MathF.Ceiling(fromS / Spacing) * Spacing; }

        public IReadOnlyList<Pillar> All => list;

        /// <summary>Places pillars up to distance s along the track.</summary>
        public void Ensure(float s)
        {
            track.Ensure(s + 120f);
            while (nextS <= s)
            {
                int idx = Math.Max(track.BaseIndex, Math.Min(track.EndIndex - 1, (int)(nextS / TrackPath.Spacing)));
                var sm = track.Get(idx);
                int step = (int)MathF.Round(nextS / Spacing);
                for (int side = -1; side <= 1; side += 2)
                {
                    if ((step & 1) == (side > 0 ? 1 : 0)) continue; // alternate sides: a pillar every 22 m per side
                    // the inside of a turn is the open end of a row: no pillars on the apex
                    if (InsideOfTurn(idx, side)) continue;
                    float lat = side * (sm.half + Offset);
                    float x = sm.x - MathF.Sin(sm.heading) * lat, y = sm.y + MathF.Cos(sm.heading) * lat;
                    if (Clear(x, y, idx)) list.Add(new Pillar { x = x, y = y, s = nextS });
                }
                nextS += Spacing;
            }
        }

        bool InsideOfTurn(int idx, int side)
        {
            for (int i = Math.Max(track.BaseIndex, idx - 6); i <= Math.Min(track.EndIndex - 1, idx + 6); i++)
            {
                float k = track.Get(i).k; // positive = turning left; left is side +1
                if (k * side > 1f / 45f) return true;
            }
            return false;
        }

        bool Clear(float x, float y, int near)
        {
            int from = Math.Max(track.BaseIndex, near - 300), to = Math.Min(track.EndIndex - 1, near + 300);
            for (int i = from; i <= to; i += 2)
            {
                var s = track.Get(i);
                float lim = s.half + Offset - 0.3f; // the pillar's own row passes at exactly half + Offset
                float dx = x - s.x, dy = y - s.y;
                if (dx * dx + dy * dy < lim * lim) return false;
            }
            return true;
        }

        /// <summary>Forget pillars more than <paramref name="keepBehind"/> metres behind s.</summary>
        public void Trim(float s, float keepBehind = 150f)
        {
            int n = 0;
            while (n < list.Count && list[n].s < s - keepBehind) n++;
            if (n > 0) list.RemoveRange(0, n);
        }

        /// <summary>
        /// True if the car's body (an oriented box, centre x/y, heading theta) touches a pillar near
        /// distance s along the track.
        /// </summary>
        public bool Hit(float cx, float cy, float theta, float halfLength, float halfWidth, float s)
        {
            float c = MathF.Cos(theta), sn = MathF.Sin(theta), r = Size * 0.5f;
            foreach (var p in list)
            {
                if (p.s < s - 40f) continue;
                if (p.s > s + 40f) break;
                float dx = p.x - cx, dy = p.y - cy;
                float lx = dx * c + dy * sn, ly = -dx * sn + dy * c;
                if (MathF.Abs(lx) < halfLength + r && MathF.Abs(ly) < halfWidth + r) return true;
            }
            return false;
        }
    }
}
