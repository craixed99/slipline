using System;

namespace Slipline.Core
{
    /// <summary>
    /// Keeps the chase camera out of the houses. In a drift it swings round behind the nose of the car, which in a narrow
    /// street would take it through the wall. There it does not swing out as far: it stays at its distance and looks a
    /// little more along the road. Only if that is not enough does it move closer.
    /// </summary>
    public sealed class CameraArm
    {
        /// <summary>How far the camera is turned from where it wants to be (rad, + = to the left).</summary>
        public float Turn { get; private set; }
        /// <summary>Share of the camera's distance that is left (1 = all of it).</summary>
        public float Share { get; private set; } = 1f;

        /// <summary>Time to turn and move when a wall comes near, and to swing back afterwards (s).</summary>
        const float Quick = 0.07f, Slow = 0.3f;
        /// <summary>How far ahead walls are looked for (s): the time the camera needs to get out of their way.</summary>
        const float Lead = 0.1f;
        /// <summary>The camera never comes closer than this.</summary>
        public const float Closest = 0.5f;
        const int Steps = 10;

        bool started;

        /// <summary>Start afresh at the next update (after a respawn).</summary>
        public void Reset() => started = false;

        /// <param name="q">Where the car is on the road.</param>
        /// <param name="x">Position of the car (m), y likewise.</param>
        /// <param name="vx">Its speed in that direction (m/s), vy likewise.</param>
        /// <param name="yaw">Where the camera looks if nothing is in its way: it stands behind the car in that direction (rad).</param>
        /// <param name="next">The same a moment later: where it is on its way to.</param>
        /// <param name="length">Distance of the camera, seen from above (m).</param>
        public void Update(TrackPath track, TrackQuery q, float x, float y, float vx, float vy, float yaw, float next, float length, float dt)
        {
            float now = Wrap(yaw - next), x0 = x, y0 = y;
            x += vx * Lead; y += vy * Lead;
            float Room(float turn) => TownRoad.CameraRoom(track, q, x, y, -MathF.Cos(next + turn) * length, -MathF.Sin(next + turn) * length);

            float turn = 0f;
            if (Room(0f) < 1f)
            {
                // from there towards the view along the road, as far as necessary
                var back = track.Get(Math.Max(track.BaseIndex, q.index - (int)length));
                float all = Wrap(MathF.Atan2(y - back.y, x - back.x) - next), least = Room(0f);
                for (int k = 1; k <= Steps; k++)
                {
                    float room = Room(all * k / Steps);
                    if (room <= least && room < 1f) continue;
                    least = room; turn = all * k / Steps;
                    if (room < 1f) continue;
                    // the edge of the free part lies within this step
                    float lo = all * (k - 1) / Steps, hi = turn;
                    for (int j = 0; j < 4; j++) { float mid = 0.5f * (lo + hi); if (Room(mid) < 1f) lo = mid; else hi = mid; }
                    turn = hi;
                    break;
                }
            }
            Turn = started ? Turn + Wrap(turn - Turn) * Ease(dt, MathF.Abs(turn) > MathF.Abs(Turn) ? Quick : Slow) : turn;
            x = x0; y = y0;
            float share = MathF.Max(Closest, Room(now + Turn));
            Share = started ? Share + (share - Share) * Ease(dt, share < Share ? Quick : Slow) : share;
            started = true;
        }

        static float Ease(float dt, float seconds) => 1f - MathF.Exp(-dt / seconds);

        static float Wrap(float a)
        {
            while (a > MathF.PI) a -= 2f * MathF.PI;
            while (a < -MathF.PI) a += 2f * MathF.PI;
            return a;
        }
    }
}
