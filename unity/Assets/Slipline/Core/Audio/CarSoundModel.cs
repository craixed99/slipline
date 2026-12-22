using System;

namespace Slipline.Core
{
    /// <summary>
    /// Turns the car's state into sound parameters each frame: a simulated five-speed gearbox in the
    /// car's own rev range (revs climb, drop on each upshift with a short torque cut, and flare when the
    /// rear wheels spin up in a slide), engine layer pitches and the cross-fade between them, turbo boost
    /// and blow-off, and tyre, gravel and road noise levels. Engine-free, so the tests can render a drive.
    /// </summary>
    public sealed class CarSoundModel
    {
        static readonly float[] Ratios = { 0f, 3.2f, 2.1f, 1.5f, 1.15f, 0.92f };
        const float RpmPerKmh = 38f;

        public EngineProfile engine;
        public float rpm;
        public int gear = 1;
        public float boost;
        float shiftCut, wob, lastThrottle;

        // outputs (volumes 0..1, pitch as playback rate)
        public float engineLowVol, engineLowPitch, engineHighVol, engineHighPitch;
        /// <summary>Engine tone filter (Hz): muffled at idle and off the throttle, opening with revs and load.</summary>
        public float engineCutoff = 1200f;
        public float turboVol, turboPitch;
        public float screechVol, screechPitch, gravelVol, gravelPitch, roadVol, roadPitch;
        /// <summary>True for the one update in which the blow-off valve opens (upshift or lift off boost).</summary>
        public bool blowOff;
        public float blowOffVol;

        public CarSoundModel(EngineProfile engine = null) { SetEngine(engine); }

        public void SetEngine(EngineProfile e)
        {
            engine = e ?? EngineProfile.Default;
            rpm = engine.idleRpm;
            gear = 1; boost = 0f;
        }

        /// <param name="dt">Frame time (s).</param>
        /// <param name="sim">Car state.</param>
        /// <param name="throttle">0..1 applied throttle.</param>
        /// <param name="handbrake">0..1.</param>
        /// <param name="onGrass">Wheels off the tarmac.</param>
        /// <param name="active">False before the start and after a crash: the engine idles.</param>
        public void Update(float dt, DriftVehicleSim sim, float throttle, float handbrake, bool onGrass, bool active)
        {
            var e = engine;
            float redline = e.redlineRpm, upshift = redline - 350f, downshift = redline * 0.66f;
            // gearbox, scaled so each car reaches its current top speed (with the momentum boost it has built
            // up) near the top of fifth; the gearing stretches slowly as the boost grows
            float kmh = sim.speed * 3.6f;
            float scale = 107f / MathF.Max(60f, sim.p.topSpeed * sim.speedBoost * 3.6f) * (redline / 7600f);
            float wheelKmh = kmh * scale * (1f + sim.rearSliding * 0.35f * throttle);
            float target = e.idleRpm;
            bool upshifted = false;
            if (active)
            {
                int before = gear;
                while (gear < Ratios.Length - 1 && wheelKmh * Ratios[gear] * RpmPerKmh > upshift) gear++;
                while (gear > 1 && wheelKmh * Ratios[gear - 1] * RpmPerKmh < downshift) gear--;
                if (gear > before) { shiftCut = 1f; upshifted = true; }
                target = MathF.Max(e.idleRpm * 1.25f, wheelKmh * Ratios[gear] * RpmPerKmh);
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

            // turbo: boost builds with revs under throttle (with lag), dumps on a shift or a lift
            float boostTarget = active && throttle > 0.5f && shiftCut < 0.2f ? Clamp01((rpm / redline - 0.3f) / 0.45f) : 0f;
            float prevBoost = boost;
            boost += (boostTarget - boost) * MathF.Min(1f, dt * (boostTarget > boost ? 2.2f : 9f));
            bool lift = lastThrottle > 0.5f && throttle < 0.5f;
            blowOff = e.turbo > 0f && prevBoost > 0.45f && (upshifted || lift);
            blowOffVol = blowOff ? e.turbo * prevBoost : 0f;
            if (blowOff) boost *= 0.3f;
            lastThrottle = throttle;
            turboVol = e.turbo * boost * boost * 0.6f;
            turboPitch = e.turboHz / 1000f * (0.55f + 0.45f * boost);

            // tyres: from about 8° of slip, full at 35°; a locked rear (handbrake) screeches too
            float slip = Clamp01((sim.DriftDeg - 8f) / 27f);
            slip = MathF.Max(slip, sim.rearSliding * 0.6f);
            if (handbrake > 0.5f && sim.speed > 3f) slip = MathF.Max(slip, 0.75f);
            float speedK = Clamp01(sim.speed / 8f);
            wob += dt * 5f;
            screechVol = onGrass ? 0f : slip * slip * speedK * 0.85f;
            screechPitch = 0.92f + slip * 0.16f + 0.03f * MathF.Sin(wob);

            gravelVol = onGrass ? Clamp01(sim.speed / 10f) * 0.9f : 0f;
            gravelPitch = 0.8f + Clamp01(sim.speed / 30f) * 0.5f;

            float v = Clamp01(sim.speed / 40f);
            roadVol = v * v * 0.55f + v * 0.1f;
            roadPitch = 0.7f + v * 0.6f;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
