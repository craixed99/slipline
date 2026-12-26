using System;
using System.Collections.Generic;
using System.Linq;
using Slipline.Core;

/// <summary>
/// Physics, track, rules and sound checks for the engine-free Unity core. Run: dotnet run -c Release
/// Prints measurements, then PASS/FAIL per check; exits 1 if any check fails.
///
/// Options: --set:field=value tries a handling value (any VehicleParams field), --trace prints the replay
/// next to the recording, --wav file renders a listening preview.
/// </summary>
static class Program
{
    const float Dt = DriveSession.Dt;
    static int failures;
    static readonly List<string> report = new List<string>();

    static void Check(string name, bool ok, string detail)
    {
        report.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
        if (!ok) failures++;
    }

    static float Deg(float r) => r * 180f / MathF.PI;

    static int Main(string[] args)
    {
        var p = new VehicleParams().WithGameTune();
        foreach (var kv in args.Where(a => a.StartsWith("--set:")))
        {
            var parts = kv.Substring(6).Split('=');
            typeof(VehicleParams).GetField(parts[0]).SetValue(p, float.Parse(parts[1]));
        }
        if (args.Contains("--town")) { TownTests.Explore(p, args); return 0; }
        if (args.Contains("--show")) { TownTests.Show(p, args.SkipWhile(a => a != "--show").Skip(1).FirstOrDefault()); return 0; }
        var drifto = p.Clone(); drifto.acceleration = 1f; // the game's cars gain speed slower than Drifto's, on purpose
        Replays(drifto, args.Contains("--trace"));
        Accel(p, drifto);
        Steering(p);
        HeldSlider(p);
        Release(p);
        FullSlider(p);
        Garage();
        CourseGeometry();
        FrameRateIndependence(p);
        ScorerRules();
        Rules(p);
        FlatGround(p);
        TurntableTests.Run(Check);
        TownTests.Run(p, Check);
        SoundTests.Run(p, Check);
        if (args.Contains("--wav")) SoundTests.Preview(p, args.SkipWhile(a => a != "--wav").Skip(1).First());

        Console.WriteLine();
        foreach (var line in report) Console.WriteLine(line);
        Console.WriteLine(failures == 0 ? "\nALL CHECKS PASSED" : $"\n{failures} CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------------------------------
    // Handling, against the Drifto recordings (docs/drifto-reference.md, "Measured handling")

    /// <summary>One line per 1/30 s: time, slider (-1..1, + = turns left), speed (km/h), then drift angle or ramp flag.</summary>
    static float[][] Recording(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(name);
        using var reader = new System.IO.StreamReader(stream);
        reader.ReadLine(); // column names
        var rows = new List<float[]>();
        for (string line; (line = reader.ReadLine()) != null;) rows.Add(line.Split(',').Select(float.Parse).ToArray());
        return rows.ToArray();
    }

    /// <summary>
    /// The player's thumb movements, read off two screen recordings of Drifto, drive our car with no other
    /// input or correction. Its speed and drift angle must stay with the recorded ones to the end.
    /// </summary>
    static void Replays(VehicleParams p, bool trace)
    {
        // 17 s with the drift angle readable all the way
        var rec = Recording("drifto-angle-run.csv");
        var car = new DriftVehicleSim(p);
        car.Reset(0, 0, MathF.PI / 2, rec[0][2] / 3.6f);
        double v2 = 0, a2 = 0; float worst = 0;
        for (int i = 0; i < rec.Length; i++)
        {
            float dv = car.speed * 3.6f - rec[i][2], da = Deg(car.slipAngle) - rec[i][3];
            v2 += dv * dv; a2 += da * da; worst = MathF.Max(worst, MathF.Abs(da));
            if (trace && i % 8 == 0) Console.WriteLine($"  {rec[i][0],5:F2} s  slider {rec[i][1],5:F2}  speed {car.speed * 3.6f,5:F1} ({rec[i][2],5:F1})  drift {Deg(car.slipAngle),5:F1} ({rec[i][3],5:F1})");
            for (int k = 0; k < 4 && i + 1 < rec.Length; k++)
                car.Step(VehicleInput.Auto(rec[i][1] + (rec[i + 1][1] - rec[i][1]) * (k + 0.5f) / 4f), Dt);
        }
        double va = Math.Sqrt(v2 / rec.Length), aa = Math.Sqrt(a2 / rec.Length);
        Check("replay of a 17 s Drifto run: drift angle", aa < 1 && worst < 3f, $"off by {aa:F2}° (rms), {worst:F1}° at worst");
        Check("replay of a 17 s Drifto run: speed", va < 1, $"off by {va:F1} km/h (rms)");

        // 41 s with only the speed readable all the way; it includes a spiral ramp, whose slope (fitted) is added here
        rec = Recording("drifto-long-run.csv");
        car = new DriftVehicleSim(p);
        car.Reset(0, 0, MathF.PI / 2, rec[0][2] / 3.6f);
        const float Ramp = 1.5f; // m/s² lost to climbing
        v2 = 0;
        for (int i = 0; i < rec.Length; i++)
        {
            float dv = car.speed * 3.6f - rec[i][2]; v2 += dv * dv;
            for (int k = 0; k < 4 && i + 1 < rec.Length; k++)
            {
                if (rec[i][3] > 0.5f) { float f = 1f - Ramp * Dt / MathF.Max(1f, car.speed); car.vx *= f; car.vy *= f; }
                car.Step(VehicleInput.Auto(rec[i][1] + (rec[i + 1][1] - rec[i][1]) * (k + 0.5f) / 4f), Dt);
            }
        }
        va = Math.Sqrt(v2 / rec.Length);
        Check("replay of a 41 s Drifto run: speed", va < 2.5, $"off by {va:F1} km/h (rms)");
    }

    static void Accel(VehicleParams p, VehicleParams drifto)
    {
        float t100 = -1, v6 = 0, measured = -1;
        var d = new DriftVehicleSim(drifto); d.Reset(0, 0, MathF.PI / 2, 0);
        for (float s = 0; measured < 0 && s < 20; s += Dt) { d.Step(VehicleInput.Auto(0), Dt); if (d.speed > 100f / 3.6f) measured = s; }
        var c = new DriftVehicleSim(p);
        c.Reset(0, 0, MathF.PI / 2, 0);
        float t = 0;
        while (t < 40) { c.Step(VehicleInput.Auto(0), Dt); t += Dt; if (t100 < 0 && c.speed > 100f / 3.6f) t100 = t; if (v6 == 0 && t >= 6f) v6 = c.speed * 3.6f; }
        float v40 = c.speed * 3.6f;
        Check("speed keeps building without drifting", v6 < 116f && v40 > 135f && v40 < 155f, $"{v6:F0} km/h after 6 s, {v40:F0} km/h after 40 s");
        Check("Drifto's acceleration", measured > 3.5f && measured < 5f, $"0-100 km/h in {measured:F1} s (recorded: 4 s from 20 km/h)");
        Check("our cars gain speed a quarter slower", MathF.Abs(measured / t100 - 0.75f) < 0.02f, $"0-100 km/h in {t100:F1} s");
        // ... and drift the same: hold the slider from 85 km/h with both
        string same = ""; bool ok = true;
        foreach (float slider in new[] { 0.15f, 0.25f, 0.35f })
        {
            d.Reset(0, 0, MathF.PI / 2, 85f / 3.6f); c.Reset(0, 0, MathF.PI / 2, 85f / 3.6f);
            for (float s = 0; s < 2.5f; s += Dt) { d.Step(VehicleInput.Auto(slider), Dt); c.Step(VehicleInput.Auto(slider), Dt); }
            same += $"  {slider * 100:F0}%: {c.DriftDeg:F1}° at {c.speed * 3.6f:F0} km/h ({d.DriftDeg:F1}° at {d.speed * 3.6f:F0})";
            ok &= MathF.Abs(c.DriftDeg - d.DriftDeg) < 1.5f && d.speed - c.speed < 3f / 3.6f;
        }
        Check("... but drift the same", ok, same.Trim() + " (Drifto in brackets)");
    }

    /// <summary>The slider sets the turn rate: in proportion, whatever the speed and the drift angle.</summary>
    static void Steering(VehicleParams p)
    {
        float Rate(float slider, float kmh, float seconds)
        {
            var c = new DriftVehicleSim(p);
            c.Reset(0, 0, MathF.PI / 2, kmh / 3.6f);
            for (float t = 0; t < seconds; t += Dt) c.Step(VehicleInput.Auto(slider), Dt);
            return Deg(c.r);
        }
        float full = Deg(p.turnRate);
        var rates = new[] { Rate(0.1f, 60, 0.3f), Rate(0.4f, 60, 0.3f), Rate(0.4f, 100, 0.3f), Rate(0.4f, 100, 0.8f), Rate(-0.4f, 100, 0.3f) };
        bool ok = Near(rates[0], 0.1f * full) && Near(rates[1], 0.4f * full) && Near(rates[2], 0.4f * full) && Near(rates[3], 0.4f * full) && Near(rates[4], -0.4f * full);
        Check("steering is direct and proportional", ok, $"{rates[0]:F0}°/s at 10%, {rates[1]:F0}°/s at 40% ({rates[2]:F0} at 100 km/h, {rates[3]:F0} deep in the drift), {full:F0}°/s at full");
    }

    static bool Near(float a, float b) => MathF.Abs(a - b) <= 0.01f * MathF.Abs(b) + 0.05f;

    /// <summary>Holding the slider: every amount has its own drift angle, reached without a jolt.</summary>
    static void HeldSlider(VehicleParams p)
    {
        var angles = new List<float>(); var log = new List<string>(); bool smooth = true;
        foreach (float amount in new[] { 0.05f, 0.1f, 0.15f, 0.2f, 0.25f, 0.3f, 0.35f, 0.4f })
        {
            var c = new DriftVehicleSim(p);
            c.Reset(0, 0, MathF.PI / 2, 85f / 3.6f);
            float peak = 0, last = 0, lastRate = 0, travel0 = 0, speed = 0; int n = 0;
            for (int i = 0; i < (int)(2.5f / Dt); i++)
            {
                c.Step(VehicleInput.Auto(amount), Dt);
                float rate = (c.DriftDeg - last) / Dt; last = c.DriftDeg;
                // the drift angle grows at most as fast as the car turns, and never in a jump
                if (rate > amount * Deg(p.turnRate) + 1f || (i > 6 && MathF.Abs(rate - lastRate) > 12f)) smooth = false;
                lastRate = rate; peak = MathF.Max(peak, c.DriftDeg);
                if (i == (int)(1.5f / Dt)) travel0 = MathF.Atan2(c.vy, c.vx);
                if (i >= (int)(1.5f / Dt)) { speed += c.speed; n++; }
            }
            float turned = MathF.Abs(SteerBot.Wrap(MathF.Atan2(c.vy, c.vx) - travel0));
            angles.Add(c.DriftDeg);
            log.Add($"{amount * 100:F0}%: {c.DriftDeg:F0}°, {speed / n * 3.6f:F0} km/h, radius {speed / n / MathF.Max(1e-3f, turned):F0} m");
        }
        Console.WriteLine("slider held for 2.5 s from 85 km/h: " + string.Join(" | ", log));
        bool rising = Enumerable.Range(1, angles.Count - 1).All(i => angles[i] > angles[i - 1] + 1f);
        Check("gentle steering grips", angles[0] < 1f, $"{angles[0]:F1}° at 5% slider");
        Check("more slider, more drift, without jumps", rising && smooth && angles[7] > 40f, string.Join(" ", angles.Select(a => $"{a:F0}°")) + " for 5..40%");
    }

    /// <summary>
    /// Letting go in a drift: the car slides on for a good second or two while it straightens itself (that is
    /// what the measured law gives; the recordings have no complete release), and counter-steering is faster.
    /// </summary>
    static void Release(VehicleParams p)
    {
        float Recover(float after, out float peak)
        {
            var c = new DriftVehicleSim(p);
            c.Reset(0, 0, MathF.PI / 2, 95f / 3.6f);
            peak = 0;
            while (c.DriftDeg < 40f) { c.Step(VehicleInput.Auto(0.45f), Dt); peak = MathF.Max(peak, c.DriftDeg); }
            for (float t = Dt; t < 5f; t += Dt) { c.Step(VehicleInput.Auto(c.slipAngle < -0.02f ? after : 0f), Dt); if (c.DriftDeg < 3f) return t; }
            return 99f;
        }
        float free = Recover(0f, out _), counter = Recover(-0.3f, out _);
        Check("letting go straightens the car smoothly", free > 1.2f && free < 2.6f, $"40° drift gone after {free:F2} s");
        Check("counter-steering straightens it faster", counter < free * 0.75f, $"{counter:F2} s");
    }

    /// <summary>Full slider held: a deep slide that brakes hard, but never a spin.</summary>
    static void FullSlider(VehicleParams p)
    {
        foreach (float kmh in new[] { 40f, 100f, 140f })
        {
            var c = new DriftVehicleSim(p);
            c.Reset(0, 0, MathF.PI / 2, kmh / 3.6f);
            float peak = 0, lowest = 999;
            for (float t = 0; t < 6f; t += Dt) { c.Step(VehicleInput.Auto(1f), Dt); peak = MathF.Max(peak, c.DriftDeg); lowest = MathF.Min(lowest, c.speed * 3.6f); }
            Check($"full slider held from {kmh:F0} km/h: no spin", peak < Deg(p.spinLimit) + 0.5f && lowest > 15f, $"deepest {peak:F0}°, slows to {lowest:F0} km/h");
        }
    }

    /// <summary>Catalogue values that differ from the reference car change the handling the way they should.</summary>
    static void Garage()
    {
        var a = new VehicleParams().WithGameTune();
        var light = new VehicleParams { mass = 1250f, inertia = 1164f, engineForce = 7837.5f, topSpeed = 30f, rearGripBias = 0.8f, maxSteer = 0.6f }.WithGameTune();
        Check("the reference car has the measured handling", Near(a.thrust, 9f) && Near(a.topSpeed, 29.9f) && Near(a.baseGrip, 4.3f) && Near(a.slideGrip, 17.3f) && Near(a.turnRate, 2.49f) && Near(a.scrub, 22.5f),
            $"pull {a.thrust:F1}, top {a.topSpeed * 3.6f:F0} km/h, grip {a.baseGrip:F1} + {a.slideGrip:F1}, turn {Deg(a.turnRate):F0}°/s, scrub {a.scrub:F1}");
        Check("a light coupe turns quicker and grips less", light.turnRate > a.turnRate * 1.05f && light.turnRate < a.turnRate * 1.25f && light.slideGrip < a.slideGrip && light.topSpeed < a.topSpeed,
            $"turn {Deg(light.turnRate):F0}°/s, grip {light.slideGrip:F1}, top {light.topSpeed * 3.6f:F0} km/h");
    }

    // ---------------------------------------------------------------------------------------
    static void CourseGeometry()
    {
        var track = TestCourse.Create();
        track.Ensure(20000);
        var s = track.All().ToArray();
        float maxDk = 0, minR = float.MaxValue;
        for (int i = 1; i < s.Length; i++)
        {
            maxDk = MathF.Max(maxDk, MathF.Abs(s[i].k - s[i - 1].k));
            if (s[i].k != 0) minR = MathF.Min(minR, 1f / MathF.Abs(s[i].k));
        }
        // overlap: any two samples far apart along the road must be far apart in space
        float minGap = float.MaxValue; int gi = 0, gj = 0;
        const int stride = 2;
        for (int i = 0; i < s.Length; i += stride)
            for (int j = i + 160; j < s.Length; j += stride)
            {
                float dx = s[i].x - s[j].x, dy = s[i].y - s[j].y, d = dx * dx + dy * dy;
                if (d < minGap) { minGap = d; gi = i; gj = j; }
            }
        minGap = MathF.Sqrt(minGap);
        var features = s.GroupBy(v => (RoadFeature)v.feature).Select(g => $"{g.Key} {g.Count()}m");
        Console.WriteLine($"course: {s.Length} m, min radius {minR:F1} m, max curvature step {maxDk:F5}/m, closest non-adjacent road {minGap:F1} m (at {gi} and {gj})\n   {string.Join(", ", features)}");
        float need = 2 * TestCourse.HalfWidth + 6f;
        Check("course never overlaps itself", minGap > need, $"closest approach {minGap:F1} m (need > {need:F0})");
        Check("course curvature is continuous", maxDk < 0.0035f, $"max curvature change {maxDk:F5} per metre");
        Check("course has every feature", Enum.GetValues(typeof(RoadFeature)).Cast<RoadFeature>().All(f => s.Any(v => v.feature == (byte)f)), "straight, gentle, tight, S-bend, hairpin, sweeper");
    }

    // ---------------------------------------------------------------------------------------
    /// <summary>Same inputs at 30, 60, 120 Hz and jittery frame rates must give identical physics.</summary>
    static void FrameRateIndependence(VehicleParams p)
    {
        var results = new List<(string name, float x, float y, float th)>();
        var rng = new Random(7);
        foreach (var (name, gen) in new (string, Func<float>)[] {
            ("30fps", () => 1f / 30f), ("60fps", () => 1f / 60f), ("120fps", () => 1f / 120f),
            ("jitter", () => (float)(0.004 + rng.NextDouble() * 0.03)) })
        {
            var track = TestCourse.Create();
            var car = new DriftVehicleSim(p);
            var session = new DriveSession(car, track);
            session.Respawn(5, 10);
            var bot = new SteerBot();
            int steps = 0;
            while (steps < 120 * 20)
            {
                float fdt = MathF.Min(gen(), (120 * 20 - steps) * Dt + 1e-6f);
                steps += session.Advance(fdt, ss => VehicleInput.Auto(bot.Update(ss.car, ss.track, ss.q.s, Dt)));
            }
            results.Add((name, car.x, car.y, car.theta));
        }
        var r0 = results[0];
        float worst = results.Max(r => MathF.Sqrt((r.x - r0.x) * (r.x - r0.x) + (r.y - r0.y) * (r.y - r0.y)));
        Console.WriteLine($"frame-rate independence: final positions differ by at most {worst:E2} m across {string.Join(", ", results.Select(r => r.name))}");
        Check("physics independent of frame rate", worst < 1e-3f, $"max position difference {worst:E2} m after 20 s");
    }

    // ---------------------------------------------------------------------------------------
    // Game modes: scoring and run rules (whole laps of the town: TownTests)

    static void ScorerRules()
    {
        var sc = new DriftScorer();
        for (int i = 0; i < 600; i++) sc.Update(Dt, 30f, 22f, 3f, true);   // 5 s drift
        int pending = sc.PendingValue;
        for (int i = 0; i < 120; i++) sc.Update(Dt, 0f, 22f, 3f, true);    // 1 s grip
        Check("points count live and the drift closes after it ends", sc.total > 0 && sc.pending == 0 && sc.total >= pending - 1, $"total {sc.total} (drift was {pending}), x{sc.mult}");
        Check("multiplier grows during a drift", sc.bestMult >= 2, $"best x{sc.bestMult}");

        var a = new DriftScorer(); var b = new DriftScorer();
        for (int i = 0; i < 240; i++) { a.Update(Dt, 30f, 22f, 3f, true); b.Update(Dt, 30f, 22f, 0.3f, true); }
        Check("drifting near the edge scores more", b.pending > a.pending * 1.3f, $"{b.pending:F0} vs {a.pending:F0}");

        var c = new DriftScorer();
        for (int i = 0; i < 600; i++) c.Update(Dt, 30f, 22f, 3f, true);
        long before = c.total;
        c.Fail("OFF TRACK");
        Check("losing control keeps the points, resets the multiplier", before > 0 && c.total == before && c.mult == 1, $"total {c.total}, x{c.mult}");
    }

    static void Rules(VehicleParams p)
    {
        // the car stands still during the countdown, and that is no stall
        var ses = new DriveSession(new DriftVehicleSim(p), TestCourse.Create());
        ses.Respawn(5f, 0f);
        var run = new DriftRun(GameMode.Endless, ses, 5f, 0f);
        for (int i = 0; i < (int)(2.5f / Dt); i++) { ses.StepOnce(default); run.Step(Dt); }
        Check("car waits during the countdown", run.phase == RunPhase.Countdown && ses.car.speed < 0.1f, $"{run.phase}, {ses.car.speed:F2} m/s");
    }

    /// <summary>
    /// The map "Test": a quarter of an hour of circles, swerves and straights in every direction. Nothing may disturb the car
    /// (it has to move exactly as it does without any map), end the run, or push the camera.
    /// </summary>
    static void FlatGround(VehicleParams p)
    {
        var ses = new DriveSession(new DriftVehicleSim(p), TrackPath.Plane());
        ses.Respawn(0f, 0f);
        var run = new DriftRun(GameMode.Endless, ses, 0f, 0f);
        run.SetBody(4.5f, 1.75f);
        var alone = new DriftVehicleSim(p);
        alone.Reset(ses.car.x, ses.car.y, ses.car.theta, 0f);
        var arm = new CameraArm();
        bool north = MathF.Abs(ses.car.theta - MathF.PI / 2f) < 1e-6f, same = true, free = true, seen = true;
        float far = 0f, reached = 0f;
        for (int i = 0; i < (int)(900f / Dt); i++)
        {
            float t = i * Dt, steer = ((int)(t / 9f) % 5) switch { 0 => 0f, 1 => 0.8f, 2 => 0.6f * MathF.Sin(t * 2f), 3 => -1f, _ => 0.03f };
            var inp = run.phase == RunPhase.Countdown ? new VehicleInput { brake = 1f } : VehicleInput.Auto(steer);
            ses.StepOnce(inp); run.Step(Dt); alone.Step(inp, Dt);
            same &= alone.x == ses.car.x && alone.y == ses.car.y && alone.theta == ses.car.theta;
            free &= !ses.onGrass && !ses.offRoad && !ses.touching && ses.track.Ground(ses.q.s, ses.q.lateral) == 0f && !run.Over;
            far = MathF.Max(far, MathF.Sqrt(ses.car.x * ses.car.x + ses.car.y * ses.car.y));
            reached = MathF.Max(reached, ses.car.DriftDeg);
            if (i % 4 != 0) continue;
            var car = ses.car;
            arm.Update(ses.track, ses.q, car.x, car.y, car.vx, car.vy, car.theta, car.theta, 8.34f, 4f * Dt);
            seen &= arm.Turn == 0f && arm.Share == 1f;
        }
        Check("flat map: starts facing north, and nothing disturbs the car", north && same && free, $"{run.phase} after {run.time:F0} s, up to {far:F0} m from the start");
        Check("flat map: drifts count, and nobody finishes", run.scorer.total > 0 && reached > 25f && run.phase == RunPhase.Driving && run.laps == 0, $"{run.scorer.total} points, up to {reached:F0}\u00b0");
        Check("flat map: the camera has room everywhere", seen, "full arm, not turned");
    }
}
