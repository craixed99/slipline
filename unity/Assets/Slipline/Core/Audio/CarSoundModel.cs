using System;
using System.Collections.Generic;

namespace Slipline.Core
{
    /// <summary>Car sounds that start once.</summary>
    public enum CarShot
    {
        /// <summary>One crackle in the exhaust.</summary>
        Pop,
        /// <summary>A real bang.</summary>
        Bang,
        /// <summary>The burst of an upshift, when the ignition is cut under full load.</summary>
        Shift,
        /// <summary>The turbo's blow-off valve.</summary>
        BlowOff,
        /// <summary>Air rattling back through the compressor when the driver lifts at little boost.</summary>
        Flutter,
    }

    public struct CarShotEvent
    {
        public CarShot kind;
        /// <summary>0..1.</summary>
        public float strength;
        /// <summary>Seconds after this update.</summary>
        public float delay;
        /// <summary>0..1: picks one of several recordings and its exact pitch.</summary>
        public float dice;
    }

    /// <summary>
    /// Turns the car's state into sound parameters each frame: a simulated five-speed gearbox in the car's own rev
    /// range (revs climb, drop on each upshift with a short torque cut, flare when the rear wheels spin up in a slide,
    /// and hit the limiter), how far the throttle is open, the turbo, pops and bangs, and tyre, gravel and road noise
    /// levels. Engine-free, so the tests can render a drive.
    ///
    /// The game holds the throttle open all the time, which leaves nothing for a turbo to dump or an exhaust to
    /// pop on. So the sound lifts where a driver would, read from the car's motion: flicking it into a slide,
    /// swinging it over to the other side, and catching it at the end. The driving itself is not affected.
    ///
    /// The pops follow what a real twin-turbo V6 with a sports exhaust does (measured in a recording of an RS4):
    /// they start about 60 ms after the lift, come 11 to 90 ms apart, half of them within 31 ms, and their loudness
    /// is spread evenly over 17 dB. On an upshift nearly every firing goes off, for about a tenth of a second.
    /// </summary>
    public sealed class CarSoundModel
    {
        /// <summary>
        /// Revs per km/h in each gear, for a car that does 107 km/h. Close together, so that every longer straight
        /// brings an upshift and every slow corner a downshift.
        /// </summary>
        static readonly float[] Gears = { 0f, 156f, 112f, 82f, 65f, 53f };
        /// <summary>How long the ignition is cut on an upshift (s).</summary>
        const float ShiftCut = 0.09f;

        public EngineProfile engine;
        public float rpm;
        public int gear = 1;
        /// <summary>0..1.</summary>
        public float boost;
        float cut, limiter, wob, spool;                // seconds left without ignition; seconds on the limiter
        float lift, rest, fuel, popTime, nextPop;      // seconds left; fuel: strength of the pops that are left
        float bangIn = -1f, secondIn = -1f;            // seconds until the volley's real bangs, below 0: none
        bool wasOpen, bounced;
        int side;                                      // of the slide: 1 left, -1 right, 0 none
        uint dice = 12345;

        // outputs (volumes 0..1, pitch as playback rate)
        /// <summary>How far the throttle is open, as heard: 0 overrun, 1 full load.</summary>
        public float open;
        public float engineVol;
        /// <summary>Engine tone filter (Hz): muffled at idle and off the throttle.</summary>
        public float engineCutoff = 1200f;
        /// <summary>The turbo's whistle and rush of air.</summary>
        public float turboVol, turboPitch = 1f;
        public float screechVol, screechPitch, gravelVol, gravelPitch, roadVol, roadPitch, scrapeVol, scrapePitch = 1f;
        /// <summary>Sounds that start in this update.</summary>
        public readonly List<CarShotEvent> shots = new List<CarShotEvent>(8);
        /// <summary>True while the driver is off the throttle (see above).</summary>
        public bool lifting;

        public CarSoundModel(EngineProfile engine = null) { SetEngine(engine); }

        public void SetEngine(EngineProfile e)
        {
            engine = e ?? EngineProfile.Default;
            rpm = engine.idleRpm;
            gear = 1; boost = spool = cut = limiter = 0f;
            lift = rest = fuel = popTime = nextPop = 0f; bangIn = secondIn = -1f; side = 0; wasOpen = false;
            shots.Clear();
        }

        /// <summary>A random number 0..1; the model's own, so that a rendered drive sounds the same every time.</summary>
        float Dice() { dice = dice * 1664525u + 1013904223u; return (dice >> 8) / 16777216f; }

        void Fire(CarShot kind, float strength, float delay) =>
            shots.Add(new CarShotEvent { kind = kind, strength = Clamp01(strength), delay = MathF.Max(0f, delay), dice = Dice() });

        /// <summary>Where a driver would lift for a moment.</summary>
        void ReadDriver(float dt, DriftVehicleSim sim)
        {
            float deg = sim.slipAngle * 57.29578f, angle = MathF.Abs(deg);
            lift = MathF.Max(0f, lift - dt);
            rest = MathF.Max(0f, rest - dt);
            float want = 0f;
            if (angle > 13f)
            {
                int now = deg > 0f ? 1 : -1;
                if (now != side) want = side == 0 ? 0.3f : 0.4f; // flicked in, or swung over
                side = now;
            }
            else if (angle < 6f && side != 0) { want = 0.55f; side = 0; } // caught it
            if (want == 0f || rest > 0f || sim.speed < 10f) return;
            lift = want * (0.85f + 0.3f * Dice());
            rest = lift + 0.75f;
        }

        /// <summary>Time to the next pop (s): most come close together, some after a pause.</summary>
        float Gap()
        {
            float bell = (Dice() + Dice() + Dice() + Dice() - 2f) * 1.732f;
            return MathF.Min(0.09f, MathF.Max(0.011f, 0.031f * MathF.Exp(0.55f * bell)));
        }

        /// <summary>
        /// Unburnt fuel in the hot exhaust: a volley of pops with a real bang or two when the driver lifts, a short
        /// one when he shifts down, and on each upshift one hard burst.
        /// </summary>
        void Exhaust(float dt, bool active, bool lifted, bool upshifted, bool downshifted)
        {
            float revs = rpm / engine.redlineRpm;
            if (!active || engine.pops <= 0f) { popTime = 0f; bangIn = secondIn = -1f; return; }
            if (upshifted)
            {
                Fire(CarShot.Shift, engine.pops * (0.8f + 0.2f * Dice()), 0.012f);
                Fire(CarShot.Bang, engine.pops * (0.85f + 0.15f * Dice()), 0.035f + 0.03f * Dice());
                popTime = 0.22f; nextPop = 0.11f; fuel = 0.45f; bangIn = secondIn = -1f;
            }
            else if ((lifted || downshifted) && revs > 0.42f)
            {
                // the harder the engine was working, the more there is to burn
                fuel = engine.pops * (0.45f + 0.55f * Clamp01((revs - 0.4f) / 0.4f)) * (lifted ? 1f : 0.6f);
                popTime = lifted ? 0.45f + 0.35f * Dice() : 0.2f;
                nextPop = 0.05f + 0.03f * Dice();
                bangIn = lifted ? nextPop + 0.08f * Dice() * Dice() : -1f;
                secondIn = lifted && Dice() < 0.45f ? bangIn + 0.09f + 0.16f * Dice() : -1f;
            }
            if (bangIn >= 0f && (bangIn -= dt) < 0f) Fire(CarShot.Bang, fuel * (0.8f + 0.2f * Dice()), bangIn + dt);
            if (secondIn >= 0f && (secondIn -= dt) < 0f) Fire(CarShot.Bang, fuel * (0.55f + 0.35f * Dice()), secondIn + dt);
            if (popTime <= 0f) return;
            // with the throttle open again the fuel burns where it should; what is in the pipes still goes off
            popTime -= wasOpen ? dt * 5f : dt;
            for (nextPop -= dt; nextPop < 0f && popTime > 0f; nextPop += Gap())
                Fire(CarShot.Pop, fuel * MathF.Min(1f, 0.55f + popTime) * MathF.Pow(10f, -0.85f * Dice()), nextPop + dt);
        }

        /// <param name="dt">Frame time (s).</param>
        /// <param name="sim">Car state.</param>
        /// <param name="throttle">0..1 applied throttle.</param>
        /// <param name="onGrass">Wheels off the tarmac.</param>
        /// <param name="active">False before the start and after a crash: the engine idles.</param>
        /// <param name="scraping">Bodywork along a wall.</param>
        public void Update(float dt, DriftVehicleSim sim, float throttle, bool onGrass, bool active, bool scraping = false)
        {
            shots.Clear();
            var e = engine;
            if (active) ReadDriver(dt, sim); else { lift = 0f; side = 0; }
            lifting = active && (lift > 0f || throttle < 0.5f);
            if (lift > 0f) throttle = 0f;
            float redline = e.redlineRpm, upshift = redline - 350f, downshift = redline * 0.73f;
            // gearbox, scaled so each car reaches its current top speed (with the momentum boost it has built
            // up) in fifth; the gearing stretches slowly as the boost grows
            float kmh = sim.speed * 3.6f;
            float scale = 107f / MathF.Max(60f, sim.p.topSpeed * sim.speedBoost * 3.6f) * (redline / 7600f);
            float road = kmh * scale, wheels = road * (1f + sim.rearSliding * 0.18f * throttle); // sliding wheels spin faster
            float target = e.idleRpm;
            bool upshifted = false, downshifted = false;
            cut = MathF.Max(0f, cut - dt);
            if (active)
            {
                int before = gear;
                while (gear < Gears.Length - 1 && road * Gears[gear] > upshift) gear++;
                while (gear > 1 && road * Gears[gear - 1] < downshift) gear--;
                limiter = wheels * Gears[gear] > redline ? limiter + dt : 0f;
                if (limiter > 0.4f && gear < Gears.Length - 1) { gear++; limiter = 0f; }
                if (gear > before) { cut = ShiftCut; upshifted = true; }
                downshifted = gear < before;
                target = MathF.Max(e.idleRpm * 1.25f, wheels * Gears[gear]);
                if (throttle < 0.1f) target = MathF.Max(e.idleRpm, target * 0.92f);
            }
            wob += dt * 5f;
            target = MathF.Min(redline, target) * (1f + 0.003f * MathF.Sin(wob * 1.7f) + 0.002f * MathF.Sin(wob * 4.3f));
            rpm += (target - rpm) * MathF.Min(1f, dt * (target < rpm ? 14f : 8f));

            // the ignition goes off for an upshift, and on and off again on the limiter
            bool bouncing = limiter > 0f && limiter % 0.075f > 0.04f, firing = cut <= 0f && !bouncing;
            if (bouncing && !bounced && e.pops > 0f) Fire(CarShot.Pop, e.pops * (0.55f + 0.45f * Dice()), 0.004f);
            bounced = bouncing;
            float wantOpen = active ? (firing ? throttle : 0f) : 0f;
            open += (wantOpen - open) * MathF.Min(1f, dt * (wantOpen > open ? 28f : 45f));
            bool lifted = wasOpen && throttle < 0.5f && active;
            wasOpen = active && throttle >= 0.5f;

            // under load the engine gets louder with the revs and with the boost; off the throttle there is little left
            float r = Clamp01((rpm - e.idleRpm) / (redline - e.idleRpm));
            float loaded = 0.55f + 0.33f * r + 0.12f * boost, coasting = 0.2f + 0.2f * r;
            engineVol = active ? coasting + (loaded - coasting) * open : 0.3f;
            engineCutoff = active ? 1800f + 1800f * r + 14000f * open * open : 2600f;

            // turbo: boost builds with revs under throttle (with lag), dumps on a shift or a lift. The whistle is
            // loudest while it spools up and settles once the boost is there, or it would be tiring to listen to.
            float boostTarget = active && throttle > 0.5f && cut <= 0f ? Clamp01((rpm / redline - 0.3f) / 0.4f) : 0f;
            float full = boost;
            boost += (boostTarget - boost) * MathF.Min(1f, dt * (boostTarget > boost ? 2.4f : 9f));
            if (e.turbo > 0f && full > 0.3f && (upshifted || lifted))
            {
                // off the throttle for good the valve opens; a mere dab at it, or half the boost, only rattles the compressors
                if (upshifted || full > 0.7f && lift > 0.36f) Fire(CarShot.BlowOff, e.turbo * full * (upshifted ? 0.7f : 1f), 0.02f);
                else Fire(CarShot.Flutter, e.turbo * full, 0.02f);
                boost *= 0.3f;
            }
            float rising = Clamp01((boostTarget - boost) * 5f);
            spool += (rising - spool) * MathF.Min(1f, dt * (rising > spool ? 6f : 1.3f));
            turboVol = e.turbo * boost * (0.2f + 0.8f * spool) * (0.25f + 0.75f * open);
            turboPitch = 0.45f + 0.42f * boost + 0.13f * r;

            Exhaust(dt, active, lifted, upshifted, downshifted);

            // tyres: from about 6° of drift, full at 45°
            float slip = Clamp01((sim.DriftDeg - 6f) / 39f);
            float speedK = Clamp01(sim.speed / 8f);
            screechVol = onGrass ? 0f : slip * speedK * 0.85f;
            screechPitch = 0.92f + slip * 0.16f + 0.03f * MathF.Sin(wob);

            gravelVol = onGrass ? Clamp01(sim.speed / 10f) * 0.9f : 0f;
            gravelPitch = 0.8f + Clamp01(sim.speed / 30f) * 0.5f;

            scrapeVol = scraping ? Clamp01(sim.speed / 12f) : 0f;
            scrapePitch = 0.75f + Clamp01(sim.speed / 25f) * 0.45f;

            float v = Clamp01(sim.speed / 40f);
            roadVol = v * v * 0.55f + v * 0.1f;
            roadPitch = 0.7f + v * 0.6f;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
