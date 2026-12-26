using System;

namespace Slipline.Core
{
    /// <summary>
    /// Turns the car's state into sound parameters each frame: a simulated five-speed gearbox in the
    /// car's own rev range (revs climb, drop on each upshift with a short torque cut, and flare when the
    /// rear wheels spin up in a slide), engine layer pitches and the cross-fade between them, the turbo, pops
    /// and bangs, and tyre, gravel and road noise levels. Engine-free, so the tests can render a drive.
    ///
    /// The game holds the throttle open all the time, which leaves nothing for a turbo to dump or an exhaust to
    /// pop on. So the sound lifts where a driver would, read from the car's motion: flicking it into a slide,
    /// swinging it over to the other side, and catching it at the end. The driving itself is not affected.
    /// </summary>
    public sealed class CarSoundModel
    {
        /// <summary>
        /// Revs per km/h in each gear, for a car that does 107 km/h. Close together, so that every longer straight
        /// brings an upshift and every slow corner a downshift.
        /// </summary>
        static readonly float[] Gears = { 0f, 156f, 112f, 82f, 65f, 53f };

        public EngineProfile engine;
        public float rpm;
        public int gear = 1;
        public float boost;
        float shiftCut, wob, lastThrottle, spool;
        float lift, rest, popping, nextPop, nextBang; // seconds left
        float onLimiter;                              // seconds the revs have been too high for this gear
        int side;                                     // of the slide: 1 left, -1 right, 0 none
        uint dice = 12345;

        // outputs (volumes 0..1, pitch as playback rate)
        public float engineLowVol, engineLowPitch, engineHighVol, engineHighPitch;
        /// <summary>Engine tone filter (Hz): muffled at idle and off the throttle, opening with revs and load.</summary>
        public float engineCutoff = 1200f;
        public float turboVol, turboPitch;
        public float screechVol, screechPitch, gravelVol, gravelPitch, roadVol, roadPitch, scrapeVol, scrapePitch = 1f;
        /// <summary>Level of the blow-off valve (upshift) or the compressor flutter (lift) starting in this update, else 0.</summary>
        public float blowOffVol, flutterVol;
        /// <summary>Strength of an exhaust bang in this update: 0 none, small a crackle, 1 a full bang.</summary>
        public float bang;
        /// <summary>True while the driver is off the throttle (see above).</summary>
        public bool lifting;

        public CarSoundModel(EngineProfile engine = null) { SetEngine(engine); }

        public void SetEngine(EngineProfile e)
        {
            engine = e ?? EngineProfile.Default;
            rpm = engine.idleRpm;
            gear = 1; boost = spool = 0f;
            lift = rest = popping = nextPop = nextBang = onLimiter = 0f; side = 0;
        }

        /// <summary>A random number 0..1; the model's own, so that a rendered drive sounds the same every time.</summary>
        float Dice() { dice = dice * 1664525u + 1013904223u; return (dice >> 8) / 16777216f; }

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
                if (now != side) want = side == 0 ? 0.2f : 0.28f; // flicked in, or swung over
                side = now;
            }
            else if (angle < 6f && side != 0) { want = 0.36f; side = 0; } // caught it
            if (want == 0f || rest > 0f || sim.speed < 10f) return;
            lift = want;
            rest = 0.8f;
        }

        /// <summary>Unburnt fuel in the hot exhaust: a run of pops when the driver lifts or shifts down, one bang on each upshift.</summary>
        void Exhaust(float dt, bool active, bool lifted, bool upshifted, bool downshifted)
        {
            bang = 0f;
            float revs = rpm / engine.redlineRpm;
            if (!active || engine.pops <= 0f) { popping = nextBang = 0f; return; }
            if ((lifted || downshifted) && revs > 0.45f)
            {
                popping = 0.3f + 0.45f * Dice();
                nextPop = 0.03f + 0.04f * Dice();
            }
            if (upshifted) nextBang = 0.05f;
            if (nextBang > 0f && (nextBang -= dt) <= 0f)
            {
                bang = engine.pops * (0.85f + 0.15f * Dice());
                popping = MathF.Max(popping, 0.18f); nextPop = 0.09f;
                return;
            }
            if (popping <= 0f) return;
            popping -= dt; nextPop -= dt;
            if (nextPop > 0f) return;
            // mostly crackles, now and then a real one
            float d = Dice();
            bang = engine.pops * MathF.Min(1f, 0.4f + 0.6f * revs) * (d > 0.72f ? 0.65f + 0.35f * Dice() : 0.2f + 0.35f * Dice());
            nextPop = 0.045f + 0.1f * Dice() * Dice() + 0.05f * bang;
        }

        /// <param name="dt">Frame time (s).</param>
        /// <param name="sim">Car state.</param>
        /// <param name="throttle">0..1 applied throttle.</param>
        /// <param name="onGrass">Wheels off the tarmac.</param>
        /// <param name="active">False before the start and after a crash: the engine idles.</param>
        /// <param name="scraping">Bodywork along a wall.</param>
        public void Update(float dt, DriftVehicleSim sim, float throttle, bool onGrass, bool active, bool scraping = false)
        {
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
            if (active)
            {
                int before = gear;
                while (gear < Gears.Length - 1 && road * Gears[gear] > upshift) gear++;
                while (gear > 1 && road * Gears[gear - 1] < downshift) gear--;
                onLimiter = wheels * Gears[gear] > redline ? onLimiter + dt : 0f;
                if (onLimiter > 0.4f && gear < Gears.Length - 1) { gear++; onLimiter = 0f; }
                if (gear > before) { shiftCut = 1f; upshifted = true; }
                downshifted = gear < before;
                target = MathF.Max(e.idleRpm * 1.25f, wheels * Gears[gear]);
                if (throttle < 0.1f) target = MathF.Max(e.idleRpm, target * 0.92f);
            }
            target = MathF.Min(redline, target);
            rpm += (target - rpm) * MathF.Min(1f, dt * (target < rpm ? 12f : 8f));
            shiftCut = MathF.Max(0f, shiftCut - dt / 0.14f);

            // engine layers: pitch = firing frequency / layer frequency; cross-fade between ~42% and ~69% of the redline
            float firing = rpm * e.cylinders / 120f;
            engineLowPitch = firing / e.LowLayerHz;
            engineHighPitch = firing / e.HighLayerHz;
            float x = Clamp01((rpm - redline * 0.42f) / (redline * 0.27f));
            x = x * x * (3f - 2f * x);
            float load = active ? 0.62f + 0.38f * throttle : 0.45f;
            load *= 1f - 0.55f * shiftCut;
            engineLowVol = load * MathF.Cos(x * MathF.PI / 2f) * 0.9f;
            engineHighVol = load * MathF.Sin(x * MathF.PI / 2f) * 0.75f;
            float loadTone = active ? 0.35f + 0.65f * throttle * (1f - 0.6f * shiftCut) : 0.3f;
            engineCutoff = 450f + rpm * (0.18f + 0.32f * loadTone);

            // turbo: boost builds with revs under throttle (with lag), dumps on a shift or a lift. The whistle is
            // loudest while it spools up and settles once the boost is there, or it would be tiring to listen to.
            float boostTarget = active && throttle > 0.5f && shiftCut < 0.2f ? Clamp01((rpm / redline - 0.3f) / 0.4f) : 0f;
            float full = boost;
            boost += (boostTarget - boost) * MathF.Min(1f, dt * (boostTarget > boost ? 2.4f : 9f));
            bool lifted = lastThrottle > 0.5f && throttle < 0.5f;
            lastThrottle = throttle;
            bool dump = e.turbo > 0f && full > 0.4f;
            blowOffVol = dump && upshifted ? e.turbo * full : 0f;
            flutterVol = dump && lifted && !upshifted ? e.turbo * full : 0f;
            if (blowOffVol + flutterVol > 0f) boost *= 0.3f;
            float rising = Clamp01((boostTarget - boost) * 5f);
            spool += (rising - spool) * MathF.Min(1f, dt * (rising > spool ? 6f : 1.3f));
            turboVol = e.turbo * boost * (0.12f + 0.88f * spool);
            turboPitch = e.turboHz / 1000f * (0.36f + 0.46f * boost + 0.18f * rpm / redline + 0.012f * MathF.Sin(wob * 0.6f));

            Exhaust(dt, active, lifted, upshifted, downshifted);

            // tyres: from about 6° of drift, full at 45°
            float slip = Clamp01((sim.DriftDeg - 6f) / 39f);
            float speedK = Clamp01(sim.speed / 8f);
            wob += dt * 5f;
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
