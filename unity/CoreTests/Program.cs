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
        ProceduralGeometry();
        ScorerRules();
        Runs(p);
        MenuDrive(p);
        Sound(p, args.SkipWhile(a => a != "--wav").Skip(1).FirstOrDefault());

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
    // Game modes: procedural road, scoring, run rules

    static void ProceduralGeometry()
    {
        // generate like the game does: the road is trimmed behind the car, so only check against
        // road within the window the game keeps (about 120 m behind to 500 m ahead)
        float worstGap = float.MaxValue, maxDk = 0, minR = float.MaxValue; int hairpins = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var track = ProceduralCourse.Endless(seed);
            var window = new List<TrackSample>();
            for (float s = 0; s < 12000; s += 1f)
            {
                track.Ensure(s + 500f);
                track.Trim(s);
            }
            // re-generate fully (no trim) and check a sliding window
            var full = ProceduralCourse.Endless(seed);
            full.Ensure(12000);
            var a = full.All().ToArray();
            for (int i = 1; i < a.Length; i++)
            {
                maxDk = MathF.Max(maxDk, MathF.Abs(a[i].k - a[i - 1].k));
                if (a[i].k != 0) minR = MathF.Min(minR, 1f / MathF.Abs(a[i].k));
                if (a[i].feature == (byte)RoadFeature.Hairpin && a[i - 1].feature != (byte)RoadFeature.Hairpin) hairpins++;
            }
            for (int i = 0; i < a.Length; i += 2)
                for (int j = i + 90; j < Math.Min(a.Length, i + 600); j += 2)
                {
                    float dx = a[i].x - a[j].x, dy = a[i].y - a[j].y;
                    worstGap = MathF.Min(worstGap, dx * dx + dy * dy);
                }
        }
        worstGap = MathF.Sqrt(worstGap);
        Console.WriteLine($"procedural road: 6 seeds x 12 km, min radius {minR:F1} m, {hairpins} hairpins, closest road within 600 m {worstGap:F1} m, max curvature step {maxDk:F5}/m");
        float need = 2f * (ProceduralCourse.HalfWidth + 0.9f + 2.4f); // road + kerb + gravel each side
        Check("procedural road never overlaps nearby road", worstGap > need, $"closest {worstGap:F1} m (need > {need:F1})");
        Check("procedural road curvature is continuous", maxDk < 0.01f, $"max curvature change {maxDk:F5} per metre");
        Check("procedural road has hairpins", hairpins > 6, $"{hairpins} in 72 km");

        var s1 = ProceduralCourse.Sprint(7, 3000); s1.Ensure(3400);
        var s2 = ProceduralCourse.Sprint(7, 3000); s2.Ensure(3400);
        var b1 = s1.All().ToArray(); var b2 = s2.All().ToArray();
        bool same = b1.Length == b2.Length && Enumerable.Range(0, b1.Length).All(i => b1[i].x == b2[i].x && b1[i].y == b2[i].y);
        Check("sprint course is the same every time", same, $"{b1.Length} samples compared");
        bool runout = b1.Skip(3000).All(v => v.k == 0f);
        Check("sprint course runs straight after the finish", runout, "curvature 0 from 3000 m");
    }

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

    static void Runs(VehicleParams p)
    {
        // endless and start to finish on every level, with a driver who reacts 0.1 s late: the roads must suit the car
        var jobs = new List<Func<string[]>>();
        foreach (var style in new[] { CourseStyle.Country, CourseStyle.City, CourseStyle.Downhill, CourseStyle.CarPark })
        {
            jobs.Add(() => EndlessRun(p, style, 42));
            jobs.Add(() => EndlessRun(p, style, 7));
            jobs.Add(() => SprintRun(p, style));
        }
        var results = new string[jobs.Count][];
        System.Threading.Tasks.Parallel.For(0, jobs.Count, i => results[i] = jobs[i]());
        foreach (var r in results) Check(r[0], r[1] == "ok", r[2]);

        // level geometry: downhill only goes down, the others are flat, and the pillars keep out of the lane
        foreach (var style in new[] { CourseStyle.Country, CourseStyle.City, CourseStyle.Downhill, CourseStyle.CarPark })
        {
            var track = ProceduralCourse.Sprint(SprintSeed(style), 3005f, style);
            track.Ensure(3100f);
            float zEnd = track.Z(3005f), minR = track.All().Where(v => MathF.Abs(v.k) > 1e-4f).Min(v => 1f / MathF.Abs(v.k));
            Check($"{style} corners are no tighter than the car can drift", minR > 20f, $"tightest radius {minR:F0} m");
            if (style == CourseStyle.Downhill)
            {
                bool down = true;
                for (float zs = 1f; zs < 3005f; zs += 1f) if (track.Z(zs) > track.Z(zs - 1f) + 1e-4f) down = false;
                Check("downhill road only goes down", down && zEnd < -150f, $"drop {-zEnd:F0} m");
            }
            else Check($"{style} road is flat", zEnd == 0f, $"{zEnd}");
            if (style == CourseStyle.CarPark)
            {
                // every pillar stands outside the lane everywhere (never in a U-turn's other leg)
                var field = new PillarField(track); field.Ensure(3000f);
                bool outside = field.All.All(pl => { var q = track.Query(pl.x, pl.y, (int)pl.s); return MathF.Abs(q.lateral) >= q.half + 0.5f; });
                Check("car park pillars stand outside the lane", outside && field.All.Count > 100, $"{field.All.Count} pillars up to 3 km");
            }
        }
        // stationary car during countdown, then a stall check does not trigger at the start
        {
            var track = ProceduralCourse.Endless(1);
            var car = new DriftVehicleSim(p);
            var ses = new DriveSession(car, track);
            ses.Respawn(5f, 0f);
            var run = new DriftRun(GameMode.Endless, ses, 5f, 0f);
            for (int i = 0; i < (int)(2.5f / Dt); i++) { ses.StepOnce(default); run.Step(Dt); }
            Check("car waits during the countdown", run.phase == RunPhase.Countdown && car.speed < 0.1f, $"{run.phase}, {car.speed:F2} m/s");
        }
    }

    /// <summary>The seeds of the game's start-to-finish courses (Levels).</summary>
    static int SprintSeed(CourseStyle style) => style == CourseStyle.City ? 20261223 : style == CourseStyle.Downhill ? 20261224 : style == CourseStyle.CarPark ? 20261225 : 20261222;

    static DriftRun Drive(VehicleParams p, TrackPath track, CourseStyle style, GameMode mode, float finish, float seconds, float reaction, out float topKmh, out float drifting)
    {
        var car = new DriftVehicleSim(p);
        var ses = new DriveSession(car, track);
        ses.Respawn(5f, 0f);
        var run = new DriftRun(mode, ses, 5f, finish);
        if (style == CourseStyle.CarPark)
        {
            ses.grassGrip = 1f; ses.grassDrag = 0f; ses.grassMargin = 5.6f; ses.offRoadLimit = 6.2f;
            run.pillars = new PillarField(track);
        }
        var bot = new SteerBot(42) { reaction = reaction };
        int drift = 0, n = 0; topKmh = 0;
        for (int i = 0; i < (int)((seconds + DriftRun.CountdownTime) / Dt) && !run.Over; i++)
        {
            ses.StepOnce(run.Controllable ? VehicleInput.Auto(bot.Update(car, track, ses.q.s, Dt)) : default);
            run.Step(Dt);
            topKmh = MathF.Max(topKmh, car.speed * 3.6f);
            if (run.Controllable) { n++; if (car.DriftDeg > DriftScorer.DriftMinDeg) drift++; }
        }
        drifting = 100f * drift / Math.Max(1, n);
        return run;
    }

    static string[] EndlessRun(VehicleParams p, CourseStyle style, int seed)
    {
        var run = Drive(p, ProceduralCourse.Endless(seed, 7000f, style), style, GameMode.Endless, 0f, 90f, 0.1f, out float top, out float drifting);
        bool ok = !run.Over && run.scorer.total > 10000 && drifting > 50f;
        return new[] { $"{style} endless run (seed {seed})", ok ? "ok" : "", $"{run.time:F0} s, {run.Distance / 1000f:F1} km, drifting {drifting:F0}% of the time, top {top:F0} km/h, {run.scorer.total} points, best x{run.scorer.bestMult}" + (run.Over ? ", " + run.endReason : "") };
    }

    static string[] SprintRun(VehicleParams p, CourseStyle style)
    {
        var run = Drive(p, ProceduralCourse.Sprint(SprintSeed(style), 3005f, style), style, GameMode.Sprint, 3005f, 300f, 0.1f, out float top, out float drifting);
        bool ok = run.phase == RunPhase.Finished && run.resets <= 1;
        return new[] { $"{style} start to finish", ok ? "ok" : "", $"3 km in {run.time:F0} s, {run.resets} resets, top {top:F0} km/h, {run.scorer.total} points" };
    }

    /// <summary>
    /// The car behind the menu must look effortless: one steady drift per bend, one swing into the next, always near
    /// the middle of the road. Tried with cars that grip less and more than the one the road was drawn for.
    /// </summary>
    static void MenuDrive(VehicleParams p)
    {
        var light = new VehicleParams { mass = 1250f, inertia = 1164f, engineForce = 7837.5f, topSpeed = 30f, rearGripBias = 0.8f, maxSteer = 0.6f }.WithGameTune();
        var quick = new VehicleParams { mass = 1750f, inertia = 2184f, engineForce = 13860f, topSpeed = 34f, frontDrive = 0.35f, grip = 1.7f }.WithGameTune();
        foreach (var (name, pars) in new[] { ("reference car", p), ("light coupe", light), ("quick all-wheel drive", quick) })
        {
            int off = 0, reversals = 0, bends = 0; float side = 0f, uneven = 0f, seconds = 0f;
            foreach (int seed in new[] { 3, 8 })
            {
                var car = new DriftVehicleSim(pars);
                var ses = new DriveSession(car, ShowRoad.Create(seed));
                ses.Respawn(5f, ShowRoad.StartSpeed);
                var driver = new ShowDriver();
                float turnPoint = 0f, dir = 0f;
                var bend = new List<float>(); // drift angles since the car went past 28°
                for (float t = 0f; t < 60f; t += Dt)
                {
                    float steer = driver.Update(car, ses.track, ses.q, Dt);
                    ses.StepOnce(VehicleInput.Auto(steer));
                    if (ses.offRoad) { off++; break; }
                    side = MathF.Max(side, MathF.Abs(ses.q.lateral));
                    // steering reversals of more than 5% of the slider
                    if (dir >= 0f && steer < turnPoint - 0.05f) { if (dir > 0f) reversals++; dir = -1f; turnPoint = steer; }
                    else if (dir <= 0f && steer > turnPoint + 0.05f) { if (dir < 0f) reversals++; dir = 1f; turnPoint = steer; }
                    turnPoint = dir > 0f ? MathF.Max(turnPoint, steer) : dir < 0f ? MathF.Min(turnPoint, steer) : turnPoint;
                    // how much the angle changes while it is held: the bend without the swings into and out of it
                    if (car.DriftDeg > 28f) bend.Add(car.DriftDeg);
                    else
                    {
                        const int Swing = 60; // half a second
                        if (bend.Count > 4 * Swing)
                        {
                            var hold = bend.GetRange(Swing, bend.Count - 2 * Swing);
                            uneven = MathF.Max(uneven, hold.Max() - hold.Min()); bends++;
                        }
                        bend.Clear();
                    }
                    seconds += Dt;
                }
            }
            float perTen = reversals * 10f / seconds;
            Check($"menu drive, {name}", off == 0 && bends > 15 && side < 1.2f && uneven < 3f && perTen < 5f,
                $"{bends} bends, at most {side:F1} m from the middle, the held angle varies by up to {uneven:F1}°, {perTen:F1} steering reversals per 10 s");
        }
        // the road winds, but never comes near itself
        var road = ShowRoad.Create(5); road.Ensure(4000f);
        var pts = road.All().ToArray(); float near = float.MaxValue;
        for (int i = 0; i < pts.Length; i += 2)
            for (int j = i + 80; j < Math.Min(pts.Length, i + 900); j += 2)
                near = MathF.Min(near, MathF.Sqrt((pts[i].x - pts[j].x) * (pts[i].x - pts[j].x) + (pts[i].y - pts[j].y) * (pts[i].y - pts[j].y)));
        Check("menu road keeps clear of itself", near > 40f, $"at least {near:F0} m apart");
    }

    // ---------------------------------------------------------------------------------------
    // Sound: generated loops and the car sound model. With --wav <file>, renders a drive.

    static readonly string[] CarIds = { "osprey-95" };

    static void Sound(VehicleParams p, string wavPath)
    {
        var loops = new List<(string name, float[] buf)> {
            ("turbo", SynthBank.TurboWhistle()), ("screech", SynthBank.Screech()), ("gravel", SynthBank.Gravel()), ("road", SynthBank.Road()) };
        foreach (var id in CarIds)
        {
            var e = EngineProfile.For(id);
            loops.Add(($"{id} engine low", SynthBank.EngineLayer(e, false)));
            loops.Add(($"{id} engine high", SynthBank.EngineLayer(e, true)));
        }
        int clean = 0; string worst = "";
        foreach (var (name, buf) in loops)
        {
            bool finite = buf.All(v => !float.IsNaN(v) && !float.IsInfinity(v));
            float peak = buf.Max(v => MathF.Abs(v));
            // seam: the jump from the last sample to the first should look like any other step
            float typical = 0; for (int i = 1; i < buf.Length; i++) typical += MathF.Abs(buf[i] - buf[i - 1]);
            typical /= buf.Length - 1;
            float seam = MathF.Abs(buf[0] - buf[buf.Length - 1]);
            if (finite && peak <= 0.9f && seam < typical * 8f + 0.03f) clean++;
            else worst += $" {name} (peak {peak:F2}, seam {seam:F3} vs {typical:F3})";
        }
        Check("sound loops are clean and seamless", clean == loops.Count, $"{clean}/{loops.Count}" + worst);

        var shots = new (string, float[])[] { ("mult", SynthBank.MultTick()), ("bank", SynthBank.BankChime(false)), ("bank big", SynthBank.BankChime(true)),
            ("fail", SynthBank.FailTone()), ("whoosh", SynthBank.Whoosh()), ("beep", SynthBank.Beep(false)), ("go", SynthBank.Beep(true)),
            ("fanfare", SynthBank.Fanfare()), ("crash", SynthBank.Crash()), ("blow-off", SynthBank.BlowOff()), ("flutter", SynthBank.Flutter()) }
            .Concat(SynthBank.Pops().Select((b, i) => ($"pop {i}", b))).ToArray();
        // one-shots: finite, in range, and they fade out (no click at the end)
        var bad = shots.Where(x => x.Item2.Any(v => float.IsNaN(v) || MathF.Abs(v) > 0.9f) || x.Item2.Skip(x.Item2.Length - 200).Any(v => MathF.Abs(v) > 0.05f)).Select(x => x.Item1).ToList();
        Check("effects are in range and fade out", bad.Count == 0, bad.Count == 0 ? $"{shots.Length} effects" : string.Join(", ", bad));

        // the exhaust goes from short, bright crackles to long, deep bangs
        var popLog = SynthBank.Pops().Select(b => (len: DecayMs(b), hz: Brightness(b))).ToList();
        Check("pops grow into bangs", popLog.Zip(popLog.Skip(1)).All(z => z.Second.len > z.First.len * 0.9f && z.Second.hz < z.First.hz * 1.1f) && popLog[^1].len > popLog[0].len * 3f,
            string.Join(", ", popLog.Select(x => $"{x.len:F0} ms {x.hz:F0} Hz")));

        // gearbox: revs rise with speed and shift up, inside each car's rev range; turbos blow off on shifts
        string gearLog = ""; bool gearsOk = true;
        foreach (var id in CarIds)
        {
            var m = new CarSoundModel(EngineProfile.For(id));
            var car = new DriftVehicleSim(p);
            var ses = new DriveSession(car, ProceduralCourse.Endless(3));
            ses.Respawn(5f, 0f);
            int shifts = 0, lastGear = 1, blowOffs = 0; float maxRpm = 0;
            for (int i = 0; i < (int)(14f / Dt); i++)
            {
                ses.StepOnce(VehicleInput.Auto(0f));
                if (i % 2 == 0) { m.Update(Dt * 2, car, 1f, false, true); if (m.blowOffVol > 0f) blowOffs++; }
                if (m.gear > lastGear) shifts++;
                lastGear = m.gear; maxRpm = MathF.Max(maxRpm, m.rpm);
            }
            bool ok = shifts >= 2 && maxRpm <= m.engine.redlineRpm + 1f && (m.engine.turbo == 0f || blowOffs >= 1);
            gearsOk &= ok;
            gearLog += $" {id}: {shifts} shifts, {maxRpm:F0} rpm, {blowOffs} blow-offs;";
        }
        Check("engines rev and shift within their range", gearsOk, gearLog);

        PopsInDrive(p);

        var g = new CarSoundModel();
        var c2 = new DriftVehicleSim(p) { speed = 20f };
        g.Update(0.016f, c2, 1f, false, true);
        float gripVol = g.screechVol;
        c2.slipAngle = 30f * MathF.PI / 180f;
        g.Update(0.016f, c2, 1f, false, true);
        Check("tyres screech when sliding, not when gripping", gripVol < 0.01f && g.screechVol > 0.4f, $"{gripVol:F2} gripping, {g.screechVol:F2} at 30°");

        // music: loops of whole bars, seamless, in range; and how long generating them takes
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var menuM = SynthBank.MenuMusic(); var raceM = SynthBank.RaceMusic();
        long ms = sw.ElapsedMilliseconds;
        string musicLog = ""; bool musicOk = true;
        foreach (var (name, buf) in new[] { ("menu", menuM), ("race", raceM) })
        {
            float typical = 0; for (int i = 1; i < buf.Length; i++) typical += MathF.Abs(buf[i] - buf[i - 1]);
            typical /= buf.Length - 1;
            float seam = MathF.Abs(buf[0] - buf[buf.Length - 1]);
            float rms = MathF.Sqrt(buf.Average(v => v * v));
            bool ok = buf.All(v => !float.IsNaN(v) && MathF.Abs(v) <= 0.85f) && seam < typical * 8f + 0.03f && rms > 0.05f;
            musicOk &= ok;
            musicLog += $" {name} {buf.Length / (float)SynthBank.MusicRate:F1} s, rms {rms:F2}, seam {seam:F3} (typical {typical:F3});";
        }
        Check("music loops are clean and seamless", musicOk, musicLog + $" generated in {ms} ms");
        var clicks = new[] { SynthBank.UiClick(0), SynthBank.UiClick(1), SynthBank.UiClick(2) };
        Check("button clicks are short and clean", clicks.All(c => c.Length < SynthBank.Rate / 4 && MathF.Abs(c[c.Length - 1]) < 0.01f && c.All(v => MathF.Abs(v) <= 0.5f)), string.Join(", ", clicks.Select(c => $"{c.Length * 1000 / SynthBank.Rate} ms")));

        if (wavPath != null)
        {
            RenderPreview(p, wavPath, shots.ToDictionary(x => x.Item1, x => x.Item2));
            // music preview: clicks, the menu loop played twice, then the race loop played once, at the game's rate upsampled
            var outBuf = new List<float>();
            foreach (var c in clicks) { outBuf.AddRange(c); outBuf.AddRange(new float[SynthBank.Rate / 3]); }
            void AddMusic(float[] m, int times, float gain)
            {
                for (int r = 0; r < times; r++) foreach (var v in m) { outBuf.Add(v * gain); outBuf.Add(v * gain); }
            }
            AddMusic(menuM, 2, 0.7f); AddMusic(raceM, 2, 0.7f);
            WriteWav(wavPath.Replace(".wav", "-music.wav"), outBuf.ToArray());
            Console.WriteLine($"rendered music preview, {outBuf.Count / (float)SynthBank.Rate:F0} s");
        }
    }

    /// <summary>Time until a sound has lost 99% of its energy.</summary>
    static float DecayMs(float[] b)
    {
        float all = b.Sum(v => v * v), sum = 0f;
        for (int i = 0; i < b.Length; i++) if ((sum += b[i] * b[i]) >= 0.99f * all) return i * 1000f / SynthBank.Rate;
        return 0f;
    }

    /// <summary>Mean frequency of a sound, from how fast it changes (Hz).</summary>
    static float Brightness(float[] b)
    {
        float e = 0f, d = 0f;
        for (int i = 1; i < b.Length; i++) { e += b[i] * b[i]; d += (b[i] - b[i - 1]) * (b[i] - b[i - 1]); }
        return MathF.Sqrt(d / e) * SynthBank.Rate / (2f * MathF.PI);
    }

    /// <summary>The Audi on a winding road: how often the driver "lifts", the turbo dumps and the exhaust pops.</summary>
    static void PopsInDrive(VehicleParams p)
    {
        var m = new CarSoundModel(EngineProfile.For("osprey-95"));
        var car = new DriftVehicleSim(p);
        var ses = new DriveSession(car, ProceduralCourse.Endless(7));
        ses.Respawn(5f, 0f);
        var bot = new SteerBot { style = 1f };
        int lifts = 0, pops = 0, bangs = 0, flutters = 0, blowOffs = 0, silent = 0, wrong = 0, ups = 0, downs = 0, last = 1; float revs = 0f, limiter = 0f;
        bool was = false; float quiet = 0f, longest = 0f, sinceLift = 9f, boost = 0f, liftTime = 0f;
        const float seconds = 120f;
        for (int i = 0; i < seconds / Dt; i++)
        {
            ses.StepOnce(VehicleInput.Auto(bot.Update(car, ses.track, ses.q.s, Dt)));
            if (ses.offRoad) ses.Respawn(ses.q.s, 12f);
            m.Update(Dt, car, 1f, ses.onGrass, true);
            if (m.lifting && !was) lifts++;
            was = m.lifting; if (was) liftTime += Dt;
            if (m.gear > last) ups++; else if (m.gear < last) downs++;
            sinceLift = m.lifting || m.gear != last ? 0f : sinceLift + Dt;
            last = m.gear; revs += m.rpm * Dt / seconds; if (m.rpm > m.engine.redlineRpm - 60f) limiter += Dt / seconds;
            if (m.bang > 0f) { if (m.bang > 0.6f) bangs++; else pops++; if (sinceLift > 1f) wrong++; quiet = 0f; } else quiet += Dt;
            longest = MathF.Max(longest, quiet);
            if (m.flutterVol > 0f) flutters++;
            if (m.blowOffVol > 0f) blowOffs++;
            boost += m.boost * Dt / seconds;
        }
        Check("pops and bangs when the driver lifts or shifts", wrong == 0 && lifts > 15 && pops > 30 && bangs > 10 && flutters > 10 && blowOffs >= 3,
            $"in {seconds:F0} s: {lifts} lifts ({liftTime / seconds:P0} of the time), {pops} pops, {bangs} bangs, {flutters} flutters, {blowOffs} blow-offs, longest pause {longest:F0} s, mean boost {boost:F2}, {ups} upshifts, {downs} downshifts, mean {revs:F0} rpm, {limiter:P0} on the limiter");

        // off the throttle before the start and after a crash: no pops
        for (int i = 0; i < 5f / Dt; i++) { m.Update(Dt, car, 0f, false, false); if (m.bang > 0f) silent++; }
        // held slides and straight roads: no pops either
        var straight = new DriftVehicleSim(p) { speed = 25f };
        var q = new CarSoundModel(EngineProfile.For("osprey-95"));
        for (int i = 0; i < 4f / Dt; i++) q.Update(Dt, straight, 1f, false, true);
        for (int i = 0; i < 6f / Dt; i++) { q.Update(Dt, straight, 1f, false, true); if (q.bang > 0f) silent++; }
        straight.slipAngle = 0.6f;
        for (int i = 0; i < 2f / Dt; i++) q.Update(Dt, straight, 1f, false, true);
        for (int i = 0; i < 6f / Dt; i++) { q.Update(Dt, straight, 1f, false, true); if (q.bang > 0f) silent++; }
        Check("no pops while standing, cruising or holding a slide", silent == 0, $"{silent}");
    }

    /// <summary>
    /// Listening preview: each car drives 8 s (bot steering, the game's sound mix), then the effects in a row: countdown, multiplier ticks, banks, fail, close call, finish, crash.
    /// </summary>
    static void RenderPreview(VehicleParams p, string path, Dictionary<string, float[]> fx)
    {
        const int rate = SynthBank.Rate;
        var outBuf = new List<float>();
        var shared = new[] { SynthBank.TurboWhistle(), SynthBank.Screech(), SynthBank.Gravel(), SynthBank.Road() };
        foreach (var id in CarIds)
        {
            var e = EngineProfile.For(id);
            var loops = new[] { SynthBank.EngineLayer(e, false), SynthBank.EngineLayer(e, true) }.Concat(shared).ToArray();
            outBuf.AddRange(RenderDrive(p, e, loops, 24f, fx));
            outBuf.AddRange(new float[rate / 3]);
        }
        void Add(string name, float gain, float pitch = 1f, float gap = 0.25f)
        {
            var b = fx[name];
            for (double k = 0; k < b.Length - 1; k += pitch) outBuf.Add(b[(int)k] * gain);
            outBuf.AddRange(new float[(int)(gap * rate)]);
        }
        Add("beep", 0.5f, 1f, 0.78f); Add("beep", 0.5f, 1f, 0.78f); Add("beep", 0.5f, 1f, 0.78f); Add("go", 0.6f, 1f, 0.6f);
        int[] scale = { 0, 2, 4, 5, 7, 9, 11, 12, 14 };
        foreach (var st in scale) Add("mult", 0.55f, MathF.Pow(2f, st / 12f), 0.05f);
        Add("bank", 0.6f, 1f, 0.4f); Add("bank big", 0.8f, 1.06f, 0.5f); Add("fail", 0.65f, 1f, 0.4f);
        Add("whoosh", 0.5f, 1f, 0.4f); Add("fanfare", 0.75f, 1f, 0.4f); Add("crash", 1f, 1f, 0.5f);
        WriteWav(path, outBuf.ToArray());
        Console.WriteLine($"rendered {outBuf.Count / (float)rate:F0} s preview to {path}");
    }

    static float[] RenderDrive(VehicleParams p, EngineProfile engine, float[][] loops, float seconds, Dictionary<string, float[]> fx)
    {
        const int rate = SynthBank.Rate;
        var track = ProceduralCourse.Endless(11);
        var car = new DriftVehicleSim(p);
        var ses = new DriveSession(car, track);
        ses.Respawn(5f, 0f);
        var bot = new SteerBot { style = 1f };
        var model = new CarSoundModel(engine);
        var outBuf = new float[(int)(seconds * rate)];
        var pos = new double[loops.Length];
        var vol = new float[loops.Length];
        float[] mixGain = { 0.6f, 0.6f, 0.28f, 0.4f, 0.38f, 0.22f };
        int stepEvery = rate / 120;
        var shots = new List<(float[] clip, double at, float vol)>();
        var rng = new Random(5);
        float cut = 1000f, lpA = 0f, lpB = 0f;
        for (int i = 0; i < outBuf.Length; i++)
        {
            float t = i / (float)rate;
            if (i % stepEvery == 0)
            {
                bool started = t > 1f;
                float steer = started ? bot.Update(car, track, ses.q.s, Dt) : 0f;
                float throttle = started ? 1f : 0f;
                var inp = VehicleInput.Auto(steer); inp.throttle = throttle;
                ses.StepOnce(inp);
                if (ses.offRoad) ses.Respawn(ses.q.s, 12f);
                model.Update(Dt, car, throttle, ses.onGrass, started);
                if (model.blowOffVol > 0f) shots.Add((fx["blow-off"], 0, model.blowOffVol * 0.5f));
                if (model.flutterVol > 0f) shots.Add((fx["flutter"], 0, model.flutterVol * 0.55f));
                if (model.bang > 0f) shots.Add((fx[$"pop {SynthBank.PopFor(model.bang, (float)rng.NextDouble())}"], 0, 0.35f + 0.75f * model.bang));
            }
            float[] tv = { model.engineLowVol, model.engineHighVol, model.turboVol, model.screechVol, model.gravelVol, model.roadVol };
            float[] tp = { model.engineLowPitch, model.engineHighPitch, model.turboPitch, model.screechPitch, model.gravelPitch, model.roadPitch };
            float sum = 0f, eng = 0f;
            for (int k = 0; k < loops.Length; k++)
            {
                vol[k] += (tv[k] * mixGain[k] - vol[k]) * 0.0006f; // ~40 ms smoothing, as in the game
                var b = loops[k];
                int i0 = (int)pos[k]; float f = (float)(pos[k] - i0);
                float smp = (b[i0 % b.Length] * (1 - f) + b[(i0 + 1) % b.Length] * f) * vol[k];
                if (k < 2) eng += smp; else sum += smp;
                pos[k] = (pos[k] + tp[k]) % b.Length;
            }
            // the engine tone filter, as in the game (two one-pole low-passes)
            cut += (model.engineCutoff - cut) * 0.0006f;
            float a = 1f - MathF.Exp(-2f * MathF.PI * cut / rate);
            lpA += (eng - lpA) * a; lpB += (lpA - lpB) * a;
            sum += lpB * 1.25f;
            for (int k = shots.Count - 1; k >= 0; k--)
            {
                var (clip, at, v) = shots[k];
                sum += clip[(int)at] * v;
                if (at + 1 < clip.Length) shots[k] = (clip, at + 1, v); else shots.RemoveAt(k);
            }
            outBuf[i] = MathF.Tanh(sum * 1.4f) * 0.8f;
        }
        return outBuf;
    }

    static void WriteWav(string path, float[] data)
    {
        const int rate = SynthBank.Rate;
        using var fs = System.IO.File.Create(path);
        using var w = new System.IO.BinaryWriter(fs);
        int bytes = data.Length * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in data) w.Write((short)(MathF.Max(-1f, MathF.Min(1f, v)) * 32000f));
    }
}
