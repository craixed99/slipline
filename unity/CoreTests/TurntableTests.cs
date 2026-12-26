using System;
using System.Linq;
using Slipline.Core;

/// <summary>The garage: the car stands still, follows the finger, comes to rest again, and always fits into the picture.</summary>
static class TurntableTests
{
    const float Length = 4.479f, Width = 1.733f, Height = 1.38f, Degree = MathF.PI / 180f;

    /// <summary>Where a point of the car (right, up, forwards from its middle on the floor) is in the picture.</summary>
    static (float x, float y) See(Turntable t, float right, float up, float ahead, float aspect)
    {
        float s = MathF.Sin(t.Turn), c = MathF.Cos(t.Turn), far = t.Distance(Length, Width, Height, aspect);
        // the viewer looks along +z; the nose points to (sin, -cos), the car's right side to (-cos, -sin)
        float x = ahead * s - right * c, z = -ahead * c - right * s;
        float dy = up - Turntable.Middle - far * MathF.Sin(t.Pitch), dz = z + far * MathF.Cos(t.Pitch), tilt = t.Pitch + MathF.Atan(Turntable.MiddleAt * Turntable.Up);
        float forward = dz * MathF.Cos(tilt) - dy * MathF.Sin(tilt), upward = dz * MathF.Sin(tilt) + dy * MathF.Cos(tilt);
        return ((x / forward / Turntable.Up / aspect - t.LookX) * t.Zoom, (upward / forward / Turntable.Up - t.LookY) * t.Zoom);
    }

    public static void Run(Action<string, bool, string> check)
    {
        var t = new Turntable();
        float turn = t.Turn, pitch = t.Pitch;
        for (int i = 0; i < 600; i++) t.Rest(1f / 60f);
        check("garage: the car stands still", t.Turn == turn && t.Pitch == pitch, "not touched for 10 s");

        // the side towards the viewer goes where the finger goes, about as far
        var before = See(t, 0f, 0.6f, 0f, 0.46f);
        float Follow(float right, float up)
        {
            var k = new Turntable(); float s = MathF.Sin(k.Turn), c = MathF.Cos(k.Turn), r = 1.2f;
            var a = See(k, r * s, 0.6f, r * c, 0.46f); k.Drag(right, up, 0.1f); var b = See(k, r * s, 0.6f, r * c, 0.46f);
            return right != 0f ? (b.x - a.x) * 0.5f / right : (b.y - a.y) * 0.5f / 0.46f / up;
        }
        float x = Follow(0.05f, 0f), y = Follow(0f, -0.05f);
        check("garage: the car follows the finger", x > 0.6f && x < 1.6f && y > 0.1f && y < 1.6f, $"{x * 100:F0} % of its way sideways, {y * 100:F0} % up and down");
        t.Reset(); t.Drag(1f, 0f, 0.5f);
        check("garage: a swipe across the screen shows the other side", MathF.Abs(MathF.Abs(MathF.IEEERemainder(t.Turn - turn, 2f * MathF.PI)) - MathF.PI) < 0.01f, "180°");

        // a push runs out, by the same amount at any frame rate; a finger that stops first leaves the car where it is
        float RunOut(float fps, bool stop)
        {
            var k = new Turntable();
            for (float s = 0f; s < 0.299f; s += 1f / fps) k.Drag(1f / fps, 0f, 1f / fps); // one screen width per second, for 0.3 s
            if (stop) for (float s = 0f; s < 0.3f; s += 1f / fps) k.Drag(0f, 0f, 1f / fps);
            float from = k.Turn; for (float s = 0f; s < 4f; s += 1f / fps) k.Rest(1f / fps);
            float at = k.Turn; k.Rest(1f / fps);
            return k.Turn == at ? MathF.IEEERemainder(at - from, 2f * MathF.PI) / Degree : float.NaN;
        }
        float a120 = RunOut(120f, false), a60 = RunOut(60f, false), a20 = RunOut(20f, false), still = RunOut(60f, true);
        check("garage: a push runs out softly", a60 > 45f && a60 < 70f && MathF.Abs(a120 - a60) < 2f && MathF.Abs(a20 - a60) < 4f && MathF.Abs(still) < 1f,
            $"turns on by {a60:F0}° ({a120:F0}° at 120 fps, {a20:F0}° at 20), by {still:F1}° after a stop");

        // two fingers: what is between them stays there
        t.Reset(); t.Pinch(2f, 0.3f, 0.1f, 0.3f, 0.1f);
        bool kept = Near(t.LookX + 0.3f / t.Zoom, 0.3f) && Near(t.LookY + 0.1f / t.Zoom, 0.1f) && Near(t.Zoom, 2f);
        t.Pinch(1f, 0.3f, 0.1f, 0.2f, 0.2f); kept &= Near(t.LookX + 0.2f / t.Zoom, 0.3f) && Near(t.LookY + 0.2f / t.Zoom, 0.1f);
        t.Pinch(9f, 0f, 0f, 0f, 0f); float most = t.Zoom; t.Pinch(0.01f, 0.9f, 0.9f, -0.9f, -0.9f);
        check("garage: two fingers zoom to the place between them", kept && most > 2.5f && most < 4f && t.Zoom == 1f && t.LookX == 0f && t.LookY == 0f, $"up to {most:F1}x and back to the whole car");

        // all of the car is visible, from every side, on narrow and wide screens, above the panel and below the title
        float widest = 0f, highest = -1f, lowest = 1f, nearest = 99f, farthest = 0f; string where = "";
        foreach (float aspect in new[] { 0.46f, 0.5625f, 0.75f })
            for (int i = 0; i < 72; i++)
                foreach (float down in new[] { 0f, 0.02f, 0.05f, 0.1f, 0.2f, 0.3f, 0.5f, 1f })
                {
                    var k = new Turntable(); k.Drag(i / 36f, 0f, 0f); k.Drag(0f, 0.2f, 0f); k.Drag(0f, -down, 0f);
                    float d = k.Distance(Length, Width, Height, aspect); nearest = MathF.Min(nearest, d); farthest = MathF.Max(farthest, d);
                    foreach (var (r, u, f) in from r in new[] { -1f, 1f } from u in new[] { 0.05f, 0.7f } from f in new[] { -1f, -0.6f, 0.6f, 1f } select (r * (MathF.Abs(f) == 1f ? 0.8f : 1f), u, f))
                    {
                        var p = See(k, r * Width * 0.5f, u, f * Length * 0.5f, aspect);
                        if (MathF.Abs(p.x) > widest) { widest = MathF.Abs(p.x); where = $"{k.Turn / Degree:F0}° / {k.Pitch / Degree:F0}° / {aspect}"; }
                        highest = MathF.Max(highest, p.y); lowest = MathF.Min(lowest, p.y);
                    }
                }
        check("garage: the car fits into the picture from every side", widest < 1f && highest < 0.83f && lowest > -0.3f,
            $"up to {widest * 100:F0} % of the width ({where}), {(1 - highest) * 50:F0} to {(1 - lowest) * 50:F0} % down the screen, from {nearest:F0} to {farthest:F0} m away");
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-4f;
}
