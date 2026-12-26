using System;
using System.Collections.Generic;
using System.Linq;
using Slipline.Core;

/// <summary>
/// The sounds: the recorded engine, its pops, bangs and turbos, what the car's motion makes of them, and everything
/// that is generated in code. Preview renders a drive to listen to.
/// </summary>
static class SoundTests
{
    const float Dt = DriveSession.Dt;
    const int Rate = SynthBank.Rate;

    static SoundBank Bank(string name)
    {
        using var s = typeof(SoundTests).Assembly.GetManifestResourceStream(name + ".bytes");
        var b = new byte[s.Length];
        for (int at = 0; at < b.Length;) at += s.Read(b, at, b.Length - at);
        return SoundBank.Read(b);
    }

    public static void Run(VehicleParams p, Action<string, bool, string> check)
    {
        var bank = Bank(EngineProfile.Default.sounds);
        Recordings(bank, check);
        Revs(bank, check);
        Gearbox(p, check);
        Exhaust(p, bank, check);
        Quiet(p, check);
        Tyres(p, check);
        Generated(check);
    }

    // ---- what is in the files ----

    static float Peak(float[] b) => b.Max(v => MathF.Abs(v));
    static float Rms(float[] b) => MathF.Sqrt(b.Average(v => v * v));
    static float Db(float v) => 20f * MathF.Log10(v + 1e-9f);

    /// <summary>Whether a loop's end runs into its beginning like any other step in it.</summary>
    static bool Seamless(float[] b)
    {
        float typical = 0f, seam = MathF.Abs(b[0] - b[^1]);
        for (int i = 1; i < b.Length; i++) typical += MathF.Abs(b[i] - b[i - 1]);
        return seam < 8f * typical / (b.Length - 1) + 0.03f;
    }

    static bool Sane(float[] b, float limit) => b.All(v => !float.IsNaN(v) && MathF.Abs(v) <= limit);

    /// <summary>The average working cycle of an engine loop, as 720 points.</summary>
    static float[] Cycle(SoundBank.Clip c)
    {
        const int points = 720;
        var row = new float[points];
        double step = c.samples.Length / (double)c.cycles / points;
        for (int k = 0; k < c.cycles * points; k++)
        {
            double at = k * step; int i = (int)at;
            row[k % points] += c.samples[i % c.samples.Length] + (float)(at - i) * (c.samples[(i + 1) % c.samples.Length] - c.samples[i % c.samples.Length]);
        }
        float mean = row.Average(), size = MathF.Sqrt(row.Sum(v => (v - mean) * (v - mean)));
        return row.Select(v => (v - mean) / size).ToArray();
    }

    static void Recordings(SoundBank bank, Action<string, bool, string> check)
    {
        var loops = bank.All("load ").Concat(bank.All("lift ")).Append(bank["spool"]).ToArray();
        var broken = bank.clips.Where(c => !Sane(c.samples, 1f)).Concat(loops.Where(c => !Seamless(c.samples))).Select(c => c.name).ToList();
        Check("recordings are in range and loop without a seam", broken.Count == 0 && loops.Length > 10, $"{bank.clips.Count} clips, {bank.clips.Sum(c => c.seconds):F0} s {string.Join(", ", broken)}");

        // loops of neighbouring speeds have to begin at the same crank angle, or fading between them would sound like two engines
        string log = ""; bool ok = true;
        foreach (string row in new[] { "load ", "lift " })
        {
            var set = bank.All(row).OrderBy(c => c.rpm).ToArray();
            for (int i = 1; i < set.Length; i++)
            {
                float[] a = Cycle(set[i - 1]), b = Cycle(set[i]);
                float here = a.Zip(b).Sum(v => v.First * v.Second), best = Enumerable.Range(0, 720).Max(k => Enumerable.Range(0, 720).Sum(j => a[j] * b[(j + k) % 720]));
                if (set[i - 1].rpm > 1800f) ok &= here > 0.7f * best && here > 0.3f; // slower than that it only turns for a moment, when the car stops
                log += $" {set[i - 1].rpm:F0}-{set[i].rpm:F0}: {here:F2}";
            }
        }
        Check("engine loops turn in step", ok, "alike" + log);

        // a bang hits at once, and then dies away; a crackle is over sooner
        float Hit(SoundBank.Clip c) { float top = Peak(c.samples); return Array.FindIndex(c.samples, v => MathF.Abs(v) > 0.7f * top) * 1000f / c.rate; }
        var shots = new[] { "pop ", "bang ", "shift ", "blowoff ", "flutter " }.ToDictionary(k => k, k => bank.All(k));
        float slowest = shots["pop "].Concat(shots["bang "]).Max(Hit);
        bool ends = shots.Values.SelectMany(x => x).All(c => c.samples.Skip(c.samples.Length - 60).All(v => MathF.Abs(v) < 0.05f));
        float Median(IEnumerable<float> x) { var s = x.OrderBy(v => v).ToArray(); return s[s.Length / 2]; }
        float pop = Median(shots["pop "].Select(c => DecayMs(c.samples, c.rate))), bang = Median(shots["bang "].Select(c => DecayMs(c.samples, c.rate)));
        check("bangs hit at once and die away", slowest < 6f && ends && bang > 2f * pop && shots.Values.All(x => x.Length > 0),
            $"{string.Join(", ", shots.Select(x => $"{x.Value.Length} {x.Key.Trim()}"))}; loudest after {slowest:F1} ms at most, pops last {pop:F0} ms, bangs {bang:F0} ms");

        void Check(string name, bool good, string detail) => check(name, good, detail);
    }

    /// <summary>Time until a sound has lost 99% of its energy.</summary>
    static float DecayMs(float[] b, int rate)
    {
        float all = b.Sum(v => v * v), sum = 0f;
        for (int i = 0; i < b.Length; i++) if ((sum += b[i] * b[i]) >= 0.99f * all) return i * 1000f / rate;
        return 0f;
    }

    // ---- how they are played ----

    /// <summary>Plays a car's voices the way the game's sound player does, without its tone filter and its rounded ceiling.</summary>
    sealed class Mixer
    {
        readonly CarVoices voices;
        readonly double[] at;
        readonly float[] volume, pitch;
        double turboAt; float turboVol;
        readonly List<(CarVoices.Play play, double at)> shots = new List<(CarVoices.Play, double)>();
        public readonly List<float> engine = new List<float>(), exhaust = new List<float>(), turbo = new List<float>();

        public Mixer(CarVoices v) { voices = v; at = new double[v.loops.Length]; volume = new float[v.loops.Length]; pitch = (float[])v.engine.pitches.Clone(); }

        static float Read(SoundBank.Clip c, double i)
        {
            int n = c.samples.Length, a = (int)i; float f = (float)(i - a);
            return c.samples[a % n] * (1f - f) + c.samples[(a + 1) % n] * f;
        }

        public void Play(float seconds, float turboPitch)
        {
            foreach (var s in voices.plays) shots.Add((s, -s.delay * voices.clips[s.clip].rate * s.pitch));
            int n = (int)MathF.Round(seconds * Rate);
            float k = 1f - MathF.Exp(-1f / (0.02f * Rate));
            for (int i = 0; i < n; i++)
            {
                float e = 0f, x = 0f;
                for (int l = 0; l < at.Length; l++)
                {
                    var c = voices.clips[voices.loops[l]];
                    volume[l] += (voices.engine.volumes[l] - volume[l]) * k; pitch[l] += (voices.engine.pitches[l] - pitch[l]) * k;
                    if (volume[l] > 1e-4f) e += Read(c, at[l]) * volume[l];
                    at[l] = (at[l] + pitch[l] * c.rate / Rate) % c.samples.Length;
                }
                for (int s = shots.Count - 1; s >= 0; s--)
                {
                    var (play, pos) = shots[s]; var c = voices.clips[play.clip];
                    if (pos >= 0) x += Read(c, pos) * play.volume;
                    pos += play.pitch * c.rate / Rate;
                    if (pos < c.samples.Length - 1) shots[s] = (play, pos); else shots.RemoveAt(s);
                }
                engine.Add(e); exhaust.Add(x);
                turboVol += (voices.turboVol - turboVol) * k * 0.5f;
                var t = voices.clips[voices.turbo];
                turbo.Add(Read(t, turboAt) * turboVol);
                turboAt = (turboAt + turboPitch * t.rate / Rate) % t.samples.Length;
            }
        }
    }

    /// <summary>One slow sweep through the revs: no speed may stand out, and nothing may jump where one loop takes over from the next.</summary>
    static void Revs(SoundBank bank, Action<string, bool, string> check)
    {
        string log = ""; bool ok = true;
        foreach (float open in new[] { 1f, 0f })
        {
            var v = new CarVoices(bank);
            var m = new CarSoundModel { open = open, engineVol = 1f, rpm = 1400f };
            v.Update(m);
            var mix = new Mixer(v);
            const float seconds = 6f;
            for (float t = 0f; t < seconds; t += Dt) { m.rpm = 1400f * MathF.Pow(6750f / 1400f, t / seconds); v.Update(m); mix.Play(Dt, 0f); }
            var level = new List<float>();
            int w = Rate / 5;
            for (int i = w; i + w <= mix.engine.Count; i += w / 2) level.Add(Db(Rms(mix.engine.GetRange(i, w).ToArray())));
            float spread = level.Max() - level.Min(), step = level.Zip(level.Skip(1)).Max(x => MathF.Abs(x.Second - x.First));
            ok &= spread < 4.5f && step < 2.5f;
            log += $"{(open > 0f ? "under load" : ", off the throttle")} {level.Average():F1} dB, spread {spread:F1}, largest step {step:F1}";
        }
        check("engine is even all through its revs", ok, log);
    }

    /// <summary>Gearbox: the revs climb with the speed and shift up, inside the engine's range; the turbo blows off on shifts.</summary>
    static void Gearbox(VehicleParams p, Action<string, bool, string> check)
    {
        var m = new CarSoundModel();
        var car = new DriftVehicleSim(p);
        var ses = new DriveSession(car, TestCourse.Create());
        ses.Respawn(5f, 0f);
        int shifts = 0, last = 1, blowOffs = 0, bursts = 0; float max = 0f;
        for (int i = 0; i < (int)(14f / Dt); i++)
        {
            ses.StepOnce(VehicleInput.Auto(0f));
            if (i % 2 == 0)
            {
                m.Update(Dt * 2, car, 1f, false, true);
                blowOffs += m.shots.Count(s => s.kind == CarShot.BlowOff); bursts += m.shots.Count(s => s.kind == CarShot.Shift);
            }
            if (m.gear > last) shifts++;
            last = m.gear; max = MathF.Max(max, m.rpm);
        }
        check("engine revs and shifts within its range", shifts >= 2 && max <= m.engine.redlineRpm + 1f && blowOffs >= 1 && bursts == shifts,
            $"{shifts} shifts, each with a burst, up to {max:F0} rpm, {blowOffs} blow-offs");
    }

    /// <summary>A robot's drive through the town, 60 pictures a second.</summary>
    static void Drive(VehicleParams p, float seconds, Action<float, CarSoundModel, DriftVehicleSim> each)
    {
        var m = new CarSoundModel();
        var car = new DriftVehicleSim(p);
        var ses = new DriveSession(car, TownTests.Road().Drive());
        ses.Respawn(5f, 0f);
        var bot = new SteerBot { style = 1f };
        for (int i = 0; i < seconds / Dt; i++)
        {
            ses.StepOnce(VehicleInput.Auto(bot.Update(car, ses.track, ses.q.s, Dt)));
            if (ses.offRoad) ses.Respawn(ses.q.s, 12f);
            if (i % 2 == 0) { m.Update(Dt * 2, car, 1f, ses.onGrass, true); each(i * Dt, m, car); }
        }
    }

    /// <summary>
    /// Pops and bangs on a drive: when they come, how close together, and whether they stand out. The yardstick is a
    /// recording of a real twin-turbo V6 off the throttle: 25 a second, half of them within 31 ms, spread over 17 dB.
    /// </summary>
    static void Exhaust(VehicleParams p, SoundBank bank, Action<string, bool, string> check)
    {
        const float seconds = 120f;
        int lifts = 0, silent = 0, ups = 0, wrong = 0, last = 1; bool was = false;
        float since = 9f, liftAt = -9f, longest = 0f, limiter = 0f; bool banged = true;
        var count = new int[5];
        var times = new List<float>(); var loud = new List<float>(); var wait = new List<float>();
        CarVoices v = new CarVoices(bank); Mixer mix = null;
        Drive(p, seconds, (t, m, car) =>
        {
            if (m.lifting && !was) { if (!banged) silent++; lifts++; liftAt = t; banged = m.rpm < 0.45f * m.engine.redlineRpm; }
            was = m.lifting;
            if (m.gear > last) { ups++; liftAt = t; }
            since = m.lifting || m.gear != last ? 0f : since + Dt * 2;
            if (m.rpm > m.engine.redlineRpm - 40f) limiter += Dt * 2;
            last = m.gear;
            foreach (var s in m.shots)
            {
                count[(int)s.kind]++;
                if (s.kind > CarShot.Shift) continue;
                if (since > 1f && m.open > 0.5f) wrong++; // on the limiter the ignition is off for moments as well
                if (s.kind == CarShot.Bang) banged = true;
                if (s.kind != CarShot.Pop) continue;
                if (times.Count > 0) longest = MathF.Max(longest, t + s.delay - times[^1]);
                times.Add(t + s.delay); loud.Add(Db(s.strength));
            }
            v.Update(m);
            if (t > 40f) return; // enough to measure how loud they are
            mix ??= new Mixer(v);
            mix.Play(Dt * 2, m.turboPitch);
        });
        times.Sort(); loud.Sort();
        var gaps = times.Zip(times.Skip(1)).Select(x => x.Second - x.First).Where(g => g < 0.15f).OrderBy(g => g).ToList();
        float median = gaps[gaps.Count / 2] * 1000f, range = loud[loud.Count * 95 / 100] - loud[loud.Count / 20];
        check("volleys of pops with a real bang at every lift", wrong == 0 && silent == 0 && lifts > 30 && count[1] >= lifts * 9 / 10 && count[0] > lifts * 5 && median > 20f && median < 45f && range > 10f && longest < 30f,
            $"in {seconds:F0} s: {lifts} lifts, {ups} upshifts, {count[0]} pops, {count[1]} bangs, {count[2]} shift bursts, {count[3]} blow-offs, {count[4]} flutters; half the pops within {median:F0} ms, {range:F0} dB between loud and soft, longest pause {longest:F0} s, {limiter:F0} s on the limiter");

        // loudness in slices of 40 ms: the engine runs on, and the bangs have to tower above it
        var slices = Enumerable.Range(1, mix.engine.Count / (Rate / 25) - 2).Select(i => (engine: Rms(mix.engine.GetRange(i * Rate / 25, Rate / 25).ToArray()),
            exhaust: Rms(mix.exhaust.GetRange(i * Rate / 25, Rate / 25).ToArray()), turbo: Rms(mix.turbo.GetRange(i * Rate / 25, Rate / 25).ToArray()))).Skip(50).ToList();
        float engine = Db(slices.Select(s => s.engine).OrderBy(x => x).ElementAt(slices.Count / 2)), bangs = Db(slices.Select(s => s.exhaust).OrderBy(x => x).ElementAt(slices.Count * 98 / 100));
        float whistle = Db(slices.Max(s => s.turbo));
        check("bangs tower above the engine, the turbo stays below it", bangs - engine > 6f && bangs - engine < 16f && whistle < engine - 3f && whistle > engine - 22f, $"engine {engine:F1} dB, bangs {bangs:F1} dB, turbo at most {whistle:F1} dB");
    }

    /// <summary>No pops without a reason: standing, after a crash, on a straight road, in a held slide.</summary>
    static void Quiet(VehicleParams p, Action<string, bool, string> check)
    {
        int heard = 0;
        var car = new DriftVehicleSim(p) { speed = 25f };
        var m = new CarSoundModel();
        void Go(float seconds, float throttle, bool active, bool count)
        {
            for (int i = 0; i < seconds / Dt; i++) { m.Update(Dt, car, throttle, false, active); if (count) heard += m.shots.Count; }
        }
        Go(4f, 1f, true, false); Go(6f, 1f, true, true);
        car.slipAngle = 0.6f;
        Go(2f, 1f, true, false); Go(6f, 1f, true, true);
        Go(0.05f, 0f, false, false); Go(5f, 0f, false, true);
        check("no pops while standing, cruising or holding a slide", heard == 0, $"{heard}");
    }

    static void Tyres(VehicleParams p, Action<string, bool, string> check)
    {
        var m = new CarSoundModel();
        var car = new DriftVehicleSim(p) { speed = 20f };
        m.Update(0.016f, car, 1f, false, true);
        float grip = m.screechVol;
        car.slipAngle = 30f * MathF.PI / 180f;
        m.Update(0.016f, car, 1f, false, true);
        check("tyres screech when sliding, not when gripping", grip < 0.01f && m.screechVol > 0.4f, $"{grip:F2} gripping, {m.screechVol:F2} at 30°");
    }

    // ---- what is made in code ----

    static readonly (string name, Func<float[]> make)[] Effects =
    {
        ("mult", () => SynthBank.MultTick()), ("bank", () => SynthBank.BankChime(false)), ("bank big", () => SynthBank.BankChime(true)), ("fail", () => SynthBank.FailTone()),
        ("whoosh", () => SynthBank.Whoosh()), ("beep", () => SynthBank.Beep(false)), ("go", () => SynthBank.Beep(true)), ("fanfare", () => SynthBank.Fanfare()),
        ("crash", () => SynthBank.Crash()), ("thud", () => SynthBank.Thud()),
    };

    static void Generated(Action<string, bool, string> check)
    {
        var loops = new[] { ("screech", SynthBank.Screech()), ("gravel", SynthBank.Gravel()), ("road", SynthBank.Road()), ("scrape", SynthBank.Scrape()) };
        var broken = loops.Where(x => !Sane(x.Item2, 0.9f) || !Seamless(x.Item2)).Select(x => x.Item1).ToList();
        check("tyre and road loops are clean and seamless", broken.Count == 0, $"{loops.Length} loops {string.Join(", ", broken)}");

        // one-shots: finite, in range, and they fade out (no click at the end)
        var bad = Effects.Select(x => (x.name, buf: x.make())).Where(x => !Sane(x.buf, 0.9f) || x.buf.Skip(x.buf.Length - 200).Any(v => MathF.Abs(v) > 0.05f)).Select(x => x.name).ToList();
        check("effects are in range and fade out", bad.Count == 0, $"{Effects.Length} effects {string.Join(", ", bad)}");

        // music: loops of whole bars, seamless, in range; and how long generating them takes
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var music = new[] { ("menu", SynthBank.MenuMusic()), ("race", SynthBank.RaceMusic()) };
        long ms = sw.ElapsedMilliseconds;
        check("music loops are clean and seamless", music.All(x => Sane(x.Item2, 0.85f) && Seamless(x.Item2) && Rms(x.Item2) > 0.05f),
            string.Join(", ", music.Select(x => $"{x.Item1} {x.Item2.Length / (float)SynthBank.MusicRate:F1} s, rms {Rms(x.Item2):F2}")) + $", generated in {ms} ms");
        var clicks = Enumerable.Range(0, 3).Select(i => SynthBank.UiClick(i)).ToArray();
        check("button clicks are short and clean", clicks.All(c => c.Length < Rate / 4 && MathF.Abs(c[^1]) < 0.01f && Sane(c, 0.5f)), string.Join(", ", clicks.Select(c => $"{c.Length * 1000 / Rate} ms")));
    }

    // ---- to listen to ----

    /// <summary>24 s of driving, then the effects in a row, then the music (in a file of its own).</summary>
    public static void Preview(VehicleParams p, string path)
    {
        var v = new CarVoices(Bank(EngineProfile.Default.sounds)); Mixer mix = null;
        Drive(p, 24f, (t, m, car) => { v.Update(m); mix ??= new Mixer(v); mix.Play(Dt * 2, m.turboPitch); });
        var sound = mix.engine.Select((e, i) => Ceiling(e + mix.exhaust[i] + mix.turbo[i])).ToList();
        void Add(string name, float gain, float pitch = 1f, float gap = 0.25f)
        {
            var b = Effects.First(x => x.name == name).make();
            for (double k = 0; k < b.Length - 1; k += pitch) sound.Add(b[(int)k] * gain);
            sound.AddRange(new float[(int)(gap * Rate)]);
        }
        Add("beep", 0.5f, 1f, 0.78f); Add("beep", 0.5f, 1f, 0.78f); Add("beep", 0.5f, 1f, 0.78f); Add("go", 0.6f, 1f, 0.6f);
        foreach (var st in new[] { 0, 2, 4, 5, 7, 9, 11, 12, 14 }) Add("mult", 0.55f, MathF.Pow(2f, st / 12f), 0.05f);
        Add("bank", 0.6f, 1f, 0.4f); Add("bank big", 0.8f, 1.06f, 0.5f); Add("fail", 0.65f, 1f, 0.4f);
        Add("whoosh", 0.5f, 1f, 0.4f); Add("fanfare", 0.75f, 1f, 0.4f); Add("crash", 1f, 1f, 0.5f);
        WriteWav(path, sound);
        var music = new List<float>();
        foreach (var part in new[] { SynthBank.MenuMusic(), SynthBank.RaceMusic() })
            for (int r = 0; r < 2; r++) foreach (float x in part) { music.Add(x * 0.7f); music.Add(x * 0.7f); }
        WriteWav(path.Replace(".wav", "-music.wav"), music);
        Console.WriteLine($"rendered {sound.Count / (float)Rate:F0} s to {path}, and the music");
    }

    /// <summary>The rounded ceiling of the game's sound player.</summary>
    static float Ceiling(float x)
    {
        float a = MathF.Abs(x);
        return a <= 0.5f ? x : MathF.Sign(x) * (0.5f + 0.45f * MathF.Tanh((a - 0.5f) / 0.45f));
    }

    static void WriteWav(string path, List<float> data)
    {
        using var fs = System.IO.File.Create(path);
        using var w = new System.IO.BinaryWriter(fs);
        int bytes = data.Count * 2;
        w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVE".ToCharArray());
        w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data".ToCharArray()); w.Write(bytes);
        foreach (var v in data) w.Write((short)(MathF.Max(-1f, MathF.Min(1f, v)) * 32000f));
    }
}
