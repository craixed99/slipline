using System;

namespace Slipline.Core
{
    /// <summary>
    /// How the car in the garage is looked at. It stands still until a finger turns it: its side towards the viewer goes
    /// along with the finger, and pulling down shows it from higher up. After a push it turns on a little and comes to
    /// rest. Two fingers bring it closer, towards the place between them.
    ///
    /// Places on the screen run from -1 to 1 (left to right and bottom to top), a finger's way counts in screen widths.
    /// </summary>
    public sealed class Turntable
    {
        /// <summary>Which way the nose points (rad): 0 = at the viewer, + = to his right.</summary>
        public float Turn { get; private set; }
        /// <summary>How far down the viewer looks at the car (rad).</summary>
        public float Pitch { get; private set; }
        /// <summary>1 = the whole car in the picture.</summary>
        public float Zoom { get; private set; } = 1f;
        /// <summary>What is in the middle of the picture: a place in the picture of the whole car.</summary>
        public float LookX { get; private set; }
        public float LookY { get; private set; }

        /// <summary>Half the height of the picture of the whole car, as an angle, and its tangent.</summary>
        public const float HalfHeight = 18f * Degree, Up = 0.32492f;
        /// <summary>The middle of the car (m above the floor) stands here in the picture: the panel is below it.</summary>
        public const float Middle = 0.62f, MiddleAt = 0.24f;

        const float Degree = MathF.PI / 180f;
        const float StartTurn = 35f * Degree, StartPitch = 9f * Degree, Lowest = 2f * Degree, Highest = 75f * Degree;
        const float Closest = 3.2f;
        const float TurnPerWidth = 180f * Degree, PitchPerWidth = 110f * Degree;
        const float RunOut = 0.35f, Fastest = 12f; // of a push: how long it lasts (s), and the most it can be (rad/s)

        float turning, pitching; // rad/s

        public Turntable() => Reset();

        /// <summary>The whole car, half from the front, as when the garage opens.</summary>
        public void Reset()
        {
            Turn = StartTurn; Pitch = StartPitch; Zoom = 1f;
            LookX = LookY = turning = pitching = 0f;
        }

        /// <summary>One finger has moved.</summary>
        public void Drag(float right, float up, float dt)
        {
            float turn = right * TurnPerWidth / Zoom, pitch = -up * PitchPerWidth / Zoom;
            Move(turn, pitch);
            if (dt <= 0f) return;
            // how fast the finger was over the last moment: when it stops before it is lifted, the car stays there
            float k = 1f - MathF.Exp(-dt / 0.05f);
            turning += (Math.Clamp(turn / dt, -Fastest, Fastest) - turning) * k;
            pitching += (Math.Clamp(pitch / dt, -Fastest, Fastest) - pitching) * k;
        }

        /// <summary>No finger on the screen: what is left of the last push.</summary>
        public void Rest(float dt)
        {
            float left = MathF.Exp(-dt / RunOut), way = RunOut * (1f - left);
            Move(turning * way, pitching * way);
            turning *= left; pitching *= left;
            if (MathF.Abs(turning) + MathF.Abs(pitching) < 0.01f) turning = pitching = 0f;
        }

        /// <summary>Two fingers have moved: by how much they are further apart (1 = not at all), and the place between them
        /// before and now. What was between them stays there.</summary>
        public void Pinch(float wider, float fromX, float fromY, float toX, float toY)
        {
            turning = pitching = 0f;
            float x = LookX + fromX / Zoom, y = LookY + fromY / Zoom;
            Zoom = Math.Clamp(Zoom * wider, 1f, Closest);
            float room = 1f - 1f / Zoom; // never beyond the edge of the picture of the whole car
            LookX = Math.Clamp(x - toX / Zoom, -room, room);
            LookY = Math.Clamp(y - toY / Zoom, -room, room);
        }

        void Move(float turn, float pitch)
        {
            Turn = MathF.IEEERemainder(Turn + turn, 2f * MathF.PI);
            Pitch = Math.Clamp(Pitch + pitch, Lowest, Highest);
        }

        /// <summary>
        /// How far from the car the viewer stands (m), so that all of it is in the picture: further away for a long side
        /// view than for the front, though not by as much as it would take to show both equally large.
        /// </summary>
        /// <param name="aspect">Width of the picture / its height.</param>
        public float Distance(float length, float width, float height, float aspect)
        {
            float half = width * 0.5f, nose = length * 0.5f, side = Up * aspect * 0.92f;
            float Across(float turn)
            {
                float c = MathF.Cos(turn), s = MathF.Sin(turn), d = 0f;
                // the corners, and the mirrors
                for (int i = 0; i < 6; i++)
                {
                    float x = (i & 1) == 0 ? half : -half, z = i < 2 ? nose : i < 4 ? -nose : nose * 0.13f;
                    if (i > 3) x *= 1.13f;
                    d = MathF.Max(d, MathF.Abs(x * c + z * s) / side + z * c - x * s);
                }
                return d;
            }
            float widest = Across(1.2f), across = widest * MathF.Pow(Across(Turn) / widest, 0.55f);
            // from above, a car seen from the front reaches far up and down the picture
            float deep = half * MathF.Abs(MathF.Sin(Turn)) + nose * MathF.Abs(MathF.Cos(Turn)), sin = MathF.Sin(Pitch), cos = MathF.Cos(Pitch);
            float down = (deep * sin + height * 0.5f * cos) / (0.5f * Up) + deep * cos;
            return MathF.Pow(MathF.Pow(across, 8f) + MathF.Pow(down, 8f), 1f / 8f);
        }
    }
}
