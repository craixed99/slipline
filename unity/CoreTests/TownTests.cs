using System;
using System.Collections.Generic;
using System.Linq;
using Slipline.Core;

/// <summary>The town: its file, the closed road through it, and whole laps driven by a robot.</summary>
static class TownTests
{
    const float Dt = DriveSession.Dt;

    static byte[] file;
    public static byte[] File()
    {
        if (file != null) return file;
        using var s = typeof(TownTests).Assembly.GetManifestResourceStream("town.bytes");
        var b = new byte[s.Length];
        for (int at = 0; at < b.Length;) at += s.Read(b, at, b.Length - at);
        return file = b;
    }

    public static TownRoad Road() => new TownRoad(new TownFile(File()));

    public static void Run(VehicleParams p, Action<string, bool, string> check)
    {
        var file = new TownFile(File());
        Contents(file, check);
        Lap(file, check);
        Touches(p, file, check);
        // whole laps, by drivers who react 0.1 s late: the streets must suit the car, everywhere on the lap
        var town = new TownRoad(file);
        var runs = new DriftRun[6]; var views = new View[runs.Length];
        System.Threading.Tasks.Parallel.For(0, runs.Length, k =>
        {
            // the last two react as slowly as most people do: they swing round far more, and may go on after a crash
            bool slow = k > 3, one = k < 2 || slow; var view = views[k] = new View();
            runs[k] = Drive(p, town, 5f, one ? TownRoad.Line + town.Lap : 0f, one ? 400f : 460f, new SteerBot(41 + k) { reaction = slow ? 0.18f : 0.1f }, view.Step, slow ? new List<float>() : null);
        });
        for (int k = 0; k < 4; k++)
        {
            var r = runs[k]; int laps = k < 2 ? 1 : 2;
            check(laps == 1 ? "a lap of the town without a crash" : "two laps of the town without a crash", !r.Over && r.laps == laps && r.scorer.total > 50000 * laps,
                $"{r.Distance / 1000f:F1} km in {r.time:F0} s, {r.laps} lap(s), last one {r.lapTime:F1} s, top {r.topSpeed * 3.6f:F0} km/h, {r.scorer.total} points, best x{r.scorer.bestMult}" + (r.Over ? ", " + r.endReason : ""));
        }
        Crash(p, town, check);
        foreach (var v in views.Skip(3))
            check("the driving camera stays out of the houses", v.Within < 0.003f && v.Close < 0.01f && v.Turned < 0.3f && v.rate * 57.3f < 230f, v.ToString());
        Menu(p, town, check);
    }

    static void Contents(TownFile f, Action<string, bool, string> check)
    {
        long vertices = 0, triangles = 0; int trees = 0, wrong = 0;
        foreach (var block in f.tiles.Concat(f.models))
        {
            foreach (var part in f.Unpack(block, out var planted))
            {
                vertices += part.vertices; triangles += part.indices / 3;
                if (part.vertices == 0 || part.vertices > 65536 || part.indices % 3 != 0 || part.material >= TownFile.Materials.Length) wrong++;
                for (int i = 0; i < part.indices; i++) if (part.triangles[i] >= part.vertices) { wrong++; break; }
                if (ReferenceEquals(planted, null)) wrong++;
            }
            f.Unpack(block, out var trs);
            trees += trs.Length;
            foreach (var t in trs)
                if (t.model >= TownFile.TreeModels || t.height < 0.5f || t.height > 40f || t.x < block.x || t.y < block.y || t.x > block.x + 65535f * TownFile.TileStep || t.y > block.y + 65535f * TownFile.TileStep) wrong++;
        }
        bool gates = f.gates.Length > 0 && f.gates.All(g => g.model >= TownFile.TreeModels && g.model < f.models.Length);
        check("the town file is complete", wrong == 0 && gates && f.tiles.Length > 300 && trees > 5000 && vertices > 1000000, $"{f.tiles.Length} tiles, {f.models.Length} models, {f.gates.Length} barriers, {trees} trees, {vertices / 1000}k vertices, {triangles / 1000}k triangles, {wrong} faults");
    }

    static void Lap(TownFile f, Action<string, bool, string> check)
    {
        int n = f.length; float worst = 0f, minR = 999f, slope = 0f, bend = 0f, room = 99f, half = 99f, kink = 0f, kerb = 0f;
        for (int i = 0; i < n; i++)
        {
            var a = f.lap[i]; var b = f.lap[(i + 1) % n];
            float step = MathF.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
            worst = MathF.Max(worst, MathF.Abs(step - 1f));
            minR = MathF.Min(minR, 1f / MathF.Max(1e-5f, MathF.Abs(a.k)));
            kink = MathF.Max(kink, MathF.Abs(b.k - a.k));
            slope = MathF.Max(slope, MathF.Abs(f.height[(i + 1) % n] - f.height[i]));
            bend = MathF.Max(bend, MathF.Abs(f.height[(i + 2) % n] - 2f * f.height[(i + 1) % n] + f.height[i]));
            room = MathF.Min(room, MathF.Min(a.roomLeft, a.roomRight)); half = MathF.Min(half, a.half);
            for (int j = 0; j < f.across; j++) kerb = MathF.Max(kerb, MathF.Abs((j - (f.across - 1) / 2) * f.acrossStep) < a.half - 0.6f ? MathF.Abs(f.profile[i * f.across + j] * 0.01f) : 0f);
        }
        check("the lap is one closed, smooth road", worst < 0.03f && minR > 24f && kink < 0.012f, $"{n} m, steps within {worst * 100f:F1} cm of a metre, tightest radius {minR:F1} m, curvature changes by up to {kink:F4}/m");
        check("the lap is never too steep or bumpy", slope < 0.12f && bend < 0.015f, $"up to {slope:P1}, {bend * 100f:F1} cm of bend per metre");
        check("the lap leaves room beside the road", room > 1.9f && half > 3f && kerb < 0.3f, $"at least {room:F1} m to the first wall, half width at least {half:F1} m, the asphalt is level to {kerb * 100f:F0} cm");
    }

    /// <summary>Meeting a wall: driving into it is a crash, sliding along it costs some speed and the drift, a tap costs neither.</summary>
    static void Touches(VehicleParams p, TownFile f, Action<string, bool, string> check)
    {
        var town = new TownRoad(f);
        // a long straight with a wall close by
        int at = 0; float straight = -1f;
        for (int i = 0; i < f.length; i++)
        {
            float bend = 0f; bool wall = true;
            for (int j = 0; j < 60; j++) { var q = f.lap[(i + j) % f.length]; bend = MathF.Max(bend, MathF.Abs(q.k)); if (q.roomRight > 4f) wall = false; }
            if (wall && (straight < 0f || bend < straight)) { straight = bend; at = i; }
        }
        (DriveSession s, float before, float end, bool crashed, bool scraped, float turned) Into(float degrees)
        {
            var ses = new DriveSession(new DriftVehicleSim(p), town.Drive()) { bodyLength = 4.479f, bodyWidth = 1.733f };
            ses.Respawn(at + 5f, 0f);
            var c = ses.car; float a = ses.q.heading - degrees * MathF.PI / 180f;
            c.Reset(c.x, c.y, a, 22f);
            bool crashed = false, scraped = false;
            float after = 22f, before = 22f; int hit = -1;
            for (int i = 0; i < 360; i++)
            {
                if (hit < 0) before = c.speed;
                ses.StepOnce(crashed ? new VehicleInput { brake = 1f } : VehicleInput.Auto(0f));
                if (ses.hitWall) crashed = true;
                if (ses.scrapeTime > DriftRun.ScrapeFailTime) scraped = true;
                if (hit < 0 && ses.touching) hit = i;
                if (hit >= 0 && i == hit + 30) after = c.speed;
                if (hit >= 0 && i > hit + 45) break;
            }
            return (ses, before, after, crashed, scraped, (c.theta - a) * 180f / MathF.PI);
        }
        var hard = Into(50f); var light = Into(9f);
        check("driving into a wall is a crash that stops the car there", hard.crashed && hard.end < 0.75f * hard.before && hard.s.wallDistance > -0.5f && hard.turned > 5f,
            $"at 50°: {(hard.crashed ? "crash" : "no crash")}, {hard.before * 3.6f:F0} to {hard.end * 3.6f:F0} km/h, turned {hard.turned:F0}°, {hard.s.wallDistance:F2} m from the wall afterwards");
        check("brushing along a wall is not", !light.crashed && light.end > 0.8f * light.before && light.s.wallDistance > -0.2f,
            $"at 9°: {(light.crashed ? "crash" : "no crash")}, {light.before * 3.6f:F0} to {light.end * 3.6f:F0} km/h, {light.s.wallDistance:F2} m from the wall afterwards");
    }

    /// <summary>A crash is the end of a run: nobody steers, and where the car hits the first wall it stays.</summary>
    static void Crash(VehicleParams p, TownRoad town, Action<string, bool, string> check)
    {
        var ses = new DriveSession(new DriftVehicleSim(p), town.Drive());
        ses.Respawn(5f, 0f);
        var run = new DriftRun(ses, 5f) { lapLength = town.Lap, lineS = TownRoad.Line };
        run.SetBody(4.479f, 1.733f);
        void Go(float seconds) { for (int i = 0; i < (int)(seconds / Dt); i++) { ses.StepOnce(run.Controllable ? VehicleInput.Auto(0f) : default); run.Step(Dt); } }
        for (int i = 0; i < 60 && !run.Over; i++) Go(1f);
        float time = run.time, at = ses.q.s; long points = run.scorer.total;
        Go(3f);
        check("a crash ends the run", run.Over && run.endReason == "CRASHED" && run.time == time && run.scorer.total == points && MathF.Abs(ses.q.s - at) < 60f,
            $"{run.phase} after {time:F0} s and {run.Distance:F0} m: {run.endReason}, 3 s later {ses.q.s - at:F1} m further");
    }

    /// <summary>
    /// The car behind the menu must look effortless: one steady drift per bend, one swing into the next, always near the
    /// middle of the road, and nothing between it and the camera.
    /// </summary>
    static void Menu(VehicleParams p, TownRoad town, Action<string, bool, string> check)
    {
        int touches = 0, reversals = 0, bends = 0, steps = 0, drifting = 0, drifts = 0; float side = 0f, uneven = 0f, view = 1f, shortest = 99f, least = 1f;
        for (int k = 0; k < ShowReel.Scenes.Length; k++)
        {
            var car = new DriftVehicleSim(p);
            var ses = new DriveSession(car, town.Drive()) { bodyLength = 4.479f, bodyWidth = 1.733f };
            ses.Respawn(ShowReel.Scenes[k].from, ShowReel.StartSpeed(p, ses.track, k));
            var driver = new ShowDriver(); driver.Reset();
            float turnPoint = 0f, dir = 0f, t = 0f; int own = 0;
            var bend = new List<float>(); // drift angles since the car went past 28°
            bool on = false;
            for (; ses.q.s < ShowReel.Scenes[k].to && t < 60f; t += Dt)
            {
                var inp = driver.Update(car, ses.track, ses.q, Dt); float steer = inp.steer;
                ses.StepOnce(inp);
                if (ses.touching || ses.offRoad) touches++;
                side = MathF.Max(side, MathF.Abs(ses.q.lateral)); view = MathF.Min(view, Room(ses, 8f, true));
                steps++; if (car.DriftDeg > 8f) { drifting++; own++; if (!on) drifts++; on = true; } else if (car.DriftDeg < 5f) on = false;
                // steering reversals of more than 5% of the slider
                if (dir >= 0f && steer < turnPoint - 0.05f) { if (dir > 0f) reversals++; dir = -1f; turnPoint = steer; }
                else if (dir <= 0f && steer > turnPoint + 0.05f) { if (dir < 0f) reversals++; dir = 1f; turnPoint = steer; }
                turnPoint = dir > 0f ? MathF.Max(turnPoint, steer) : dir < 0f ? MathF.Min(turnPoint, steer) : turnPoint;
                // how much the angle changes while it is held: the bend without the swings into and out of it
                if (car.DriftDeg > 28f) bend.Add(car.DriftDeg);
                else
                {
                    const int Swing = 60; // half a second
                    if (bend.Count > 3 * Swing)
                    {
                        var hold = bend.GetRange(Swing, bend.Count - 2 * Swing);
                        uneven = MathF.Max(uneven, hold.Max() - hold.Min()); bends++;
                    }
                    bend.Clear();
                }
            }
            shortest = MathF.Min(shortest, t); least = MathF.Min(least, own * Dt / t);
        }
        float seconds = steps * Dt;
        // into the drift, holding it, out of it: four turns of the wheel are the least a drift takes
        check("the drifts behind the menu are clean and calm", touches == 0 && side < 1.6f && uneven < 4f && bends >= 5 && reversals < 4.5f * drifts && view > 0.99f && least > 0.35f && shortest > 4f,
            $"{ShowReel.Scenes.Length} scenes, {seconds:F0} s, drifting {100f * drifting / steps:F0}% (at least {least:P0} of each), {bends} long bends held to within {uneven:F1}°, {(float)reversals / drifts:F1} steering reversals per drift ({drifts}), at most {side:F2} m from the middle, {touches} touches, free view {view:P1}, shortest {shortest:F1} s");
    }

    /// <summary>
    /// A robot's run through the town: until it crashes, gets to a metre of the road (0: none) or the time is up. With a list
    /// for its crashes it goes on after each of them, with a new run from there.
    /// </summary>
    public static DriftRun Drive(VehicleParams p, TownRoad town, float start, float to, float seconds, SteerBot bot, Action<DriveSession, DriftRun> each = null, List<float> crashes = null)
    {
        var car = new DriftVehicleSim(p);
        var track = town.Drive();
        var ses = new DriveSession(car, track);
        DriftRun From(float s, float speed)
        {
            ses.Respawn(s, speed);
            var r = new DriftRun(ses, s) { lapLength = town.Lap, lineS = TownRoad.Line };
            r.SetBody(4.479f, 1.733f);
            return r;
        }
        var run = From(start, 0f);
        for (int i = 0; i < (int)((seconds + DriftRun.CountdownTime) / Dt) && (to <= 0f || ses.q.s < to); i++)
        {
            ses.StepOnce(run.Controllable ? VehicleInput.Auto(bot.Update(car, track, ses.q.s, Dt)) : default);
            run.Step(Dt);
            each?.Invoke(ses, run);
            if (!run.Over) continue;
            if (crashes == null) break;
            crashes.Add(ses.q.s);
            run = From(ses.q.s, 12f);
            run.phase = RunPhase.Driving; run.countdown = 0f;
        }
        return run;
    }

    /// <summary>Tuning aid: --town drives laps with different drivers and prints where they crash.</summary>
    public static void Explore(VehicleParams p, string[] args)
    {
        var data = File();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var f = new TownFile(data);
        long opened = sw.ElapsedMilliseconds;
        long verts = 0, tris = 0; int trees = 0;
        foreach (var t in f.tiles) { foreach (var q in f.Unpack(t, out var tr)) { verts += q.vertices; tris += q.indices / 3; } trees += f.Unpack(t, out var tr2) == null ? 0 : tr2.Length; }
        Console.WriteLine($"{f.length} m, {f.tiles.Length} tiles, {f.models.Length} models, {f.gates.Length} gates; opened in {opened} ms, all unpacked twice in {sw.ElapsedMilliseconds - opened} ms: {verts} vertices, {tris} triangles, {trees} trees");
        float reaction = 0.1f, margin = 1.2f;
        foreach (var a in args) { if (a.StartsWith("--reaction=")) reaction = float.Parse(a.Substring(11)); if (a.StartsWith("--margin=")) margin = float.Parse(a.Substring(9)); }
        var lines = new string[6];
        System.Threading.Tasks.Parallel.For(0, lines.Length, k =>
        {
            var town = new TownRoad(new TownFile(data));
            var crashes = new List<float>(); int drift = 0, n = 0, best = 1; float top = 0, slow = 999, far = 0f; long points = 0;
            var bot = new SteerBot(k + 1) { reaction = reaction, margin = margin };
            int taps = 0; float scraping = 0f, hardest = 0f, nearest = 99f; bool was = false;
            var view = new View();
            var run = Drive(p, town, 5f, 5f + town.Lap, 500f, bot, (s, r) =>
            {
                if (r.Over) points += r.scorer.total;
                best = Math.Max(best, r.scorer.bestMult); far = MathF.Max(far, s.q.s - 5f);
                view.Step(s, r);
                if (s.touching && !was) { taps++; hardest = MathF.Max(hardest, s.impact); }
                was = s.touching; if (was) scraping += Dt; nearest = MathF.Min(nearest, s.wallDistance);
                if (r.Controllable) { n++; if (s.car.DriftDeg > DriftScorer.DriftMinDeg) drift++; top = MathF.Max(top, s.car.speed); if (r.time > 6f) slow = MathF.Min(slow, s.car.speed); }
            }, crashes);
            points += run.scorer.total;
            lines[k] = $"seed {k + 1}: {far:F0} m in {n * Dt:F0} s, {crashes.Count} crashes at [{string.Join(" ", crashes.Select(c => $"{c:F0}"))}], {taps} touches ({scraping:F1} s, up to {hardest:F1} m/s), nearest {nearest:F1} m, drifting {100f * drift / n:F0}%, {slow * 3.6f:F0}-{top * 3.6f:F0} km/h, {points} points, best x{best}\n        camera {view}";
        });
        foreach (var l in lines) Console.WriteLine(l);
    }

    /// <summary>Tuning aid for the scenes behind the menu: one lap by the show driver, and what every 10 m look like.</summary>
    public static void Show(VehicleParams p, string csv)
    {
        var town = new TownRoad(new TownFile(File()));
        var car = new DriftVehicleSim(p);
        var track = town.Drive();
        var ses = new DriveSession(car, track) { bodyLength = 4.479f, bodyWidth = 1.733f };
        ses.Respawn(5f, 15f);
        var d = new ShowDriver(); d.Reset();
        using var w = csv != null ? new System.IO.StreamWriter(csv) : null;
        float side = 0f, nearest = 99f; int touches = 0, i = 0, drifting = 0; string where = "";
        for (; ses.q.s < town.Lap + 5f && i < 600 / Dt; i++)
        {
            var inp = d.Update(car, track, ses.q, Dt);
            ses.StepOnce(inp);
            if (ses.offRoad) { where += $" off at {ses.q.s:F0}"; ses.Respawn(ses.q.s, 12f); d.Reset(); }
            if (ses.touching) touches++;
            if (MathF.Abs(ses.q.lateral) > side) { side = MathF.Abs(ses.q.lateral); }
            nearest = MathF.Min(nearest, ses.wallDistance);
            if (car.DriftDeg > 13f) drifting++;
            if (i % 6 == 0) w?.WriteLine($"{i * Dt:F3},{ses.q.s:F1},{ses.q.lateral:F2},{-car.slipAngle * 57.3f:F2},{car.speed:F2},{inp.steer:F3},{inp.throttle - inp.brake:F2},{ses.q.k:F4},{Room(ses, 12f, true):F2},{Room(ses, 7.6f, true):F2},{Room(ses, 8.34f, false):F2}");
        }
        Console.WriteLine($"show lap: {i * Dt:F0} s, at most {side:F2} m from the middle, nearest wall {nearest:F1} m, {touches} steps touching, drifting {100f * drifting / i:F0}%{where}");
    }

    /// <summary>The driving camera on its way through the streets, 60 times a second as on the phone.</summary>
    sealed class View
    {
        readonly CameraArm arm = new CameraArm();
        float orbit; bool on; int tick, frames, turned, close, within; DriftRun last;
        /// <summary>Most it was turned aside (rad), least of its distance it kept, and how fast it was turned (rad/s).</summary>
        public float most, least = 1f, rate;
        /// <summary>Shares of the time: turned aside, closer than usual, and more than 0.3 m inside of a house.</summary>
        public float Turned => (float)turned / Math.Max(1, frames);
        public float Close => (float)close / Math.Max(1, frames);
        public float Within => (float)within / Math.Max(1, frames);

        public void Step(DriveSession s, DriftRun run)
        {
            if (tick++ % 2 != 0) return;
            const float dt = 2f * Dt, length = 8.34f;
            float d = s.car.theta - orbit;
            while (d > MathF.PI) d -= 2f * MathF.PI;
            while (d < -MathF.PI) d += 2f * MathF.PI;
            if (run != last) { last = run; on = false; } // put back on the road
            orbit = on ? orbit + d * (1f - MathF.Exp(-dt / 0.13f)) : s.car.theta;
            bool fresh = !on;
            if (fresh) arm.Reset();
            on = true;
            var q = s.track.Query(s.car.x, s.car.y, s.q.index);
            float before = arm.Turn;
            arm.Update(s.track, q, s.car.x, s.car.y, s.car.vx, s.car.vy, orbit, s.car.theta, length, dt);
            if (!run.Controllable) return;
            frames++;
            if (MathF.Abs(arm.Turn) > 0.02f) turned++;
            if (arm.Share < 0.95f) close++;
            most = MathF.Max(most, MathF.Abs(arm.Turn)); least = MathF.Min(least, arm.Share);
            if (!fresh) rate = MathF.Max(rate, MathF.Abs(arm.Turn - before) / dt);
            float a = orbit + arm.Turn, room = TownRoad.CameraRoom(s.track, q, s.car.x, s.car.y, -MathF.Cos(a) * length, -MathF.Sin(a) * length);
            if ((arm.Share - room) * length > 0.3f) within++;
        }

        public override string ToString() => $"turned aside {Turned:P1} of the time, by up to {most * 57.3f:F0}° and {rate * 57.3f:F0}°/s; closer {Close:P1} of the time, at least {least:P0} of its distance; in a house {Within:P2} of the time";
    }

    /// <summary>Free share of a camera's arm behind the car: behind its travel (menus) or its nose (driving).</summary>
    static float Room(DriveSession s, float arm, bool travel)
    {
        var c = s.car;
        float a = travel && c.speed > 2f ? MathF.Atan2(c.vy, c.vx) : c.theta;
        var q = s.track.Query(c.x, c.y, s.q.index);
        return TownRoad.CameraRoom(s.track, q, c.x, c.y, -MathF.Cos(a) * arm, -MathF.Sin(a) * arm);
    }
}
