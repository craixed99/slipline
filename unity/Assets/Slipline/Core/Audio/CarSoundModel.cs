using System;

namespace Slipline.Core
{
    /// <summary>
    /// Turns the car's state into sound parameters each frame: a simulated five-speed gearbox (revs
    /// climb, drop on each upshift with a short torque cut, and flare when the rear wheels spin up in a
    /// slide), engine layer pitches and the cross-fade between them, and tyre, gravel and road noise
    /// levels. Engine-free, so the tests can render a drive to a WAV file.
    /// </summary>
    public sealed class CarSoundModel
    {
        static readonly float[] Ratios = { 0f, 3.2f, 2.1f, 1.5f, 1.15f, 0.92f };
        const float RpmPerKmh = 38f, Idle = 900f, Redline = 7600f, UpshiftAt = 7200f, DownshiftAt = 5200f;

        public float rpm = Idle;
        public int gear = 1;
        float shiftCut, wob;

        // outputs (volumes 0..1, pitch as playback rate)
        public float engineLowVol, engineLowPitch, engineHighVol, engineHighPitch;
        public float screechVol, screechPitch, gravelVol, gravelPitch, roadVol, roadPitch;

        /// <param name="dt">Frame time (s).</param>
        /// <param name="sim">Car state.</param>
        /// <param name="throttle">0..1 applied throttle.</param>
        /// <param name="handbrake">0..1.</param>
        /// <param name="onGrass">Wheels off the tarmac.</param>
        /// <param name="active">False before the start: the engine idles.</param>
        public void Update(float dt, DriftVehicleSim sim, float throttle, float handbrake, bool onGrass, bool active)
        {
            // gearbox, scaled so each car reaches its own top speed near the top of fifth
            float kmh = sim.speed * 3.6f;
            float scale = 107f / MathF.Max(60f, sim.p.topSpeed * 3.6f);
            float wheelKmh = kmh * scale * (1f + sim.rearSliding * 0.35f * throttle);
            float target = Idle;
            if (active)
            {
                int before = gear;
                while (gear < Ratios.Length - 1 && wheelKmh * Ratios[gear] * RpmPerKmh > UpshiftAt) gear++;
                while (gear > 1 && wheelKmh * Ratios[gear - 1] * RpmPerKmh < DownshiftAt) gear--;
                if (gear > before) shiftCut = 1f;
                target = MathF.Max(1100f, wheelKmh * Ratios[gear] * RpmPerKmh);
                if (throttle < 0.1f) target = MathF.Max(Idle, target * 0.92f);
            }
            target = MathF.Min(Redline, target);
            rpm += (target - rpm) * MathF.Min(1f, dt * (target < rpm ? 12f : 8f));
            shiftCut = MathF.Max(0f, shiftCut - dt / 0.14f);

            // engine layers: pitch = firing frequency / layer frequency; cross-fade 3200..5200 rpm
            float firing = rpm / 20f;
            engineLowPitch = firing / SynthBank.LowLayerHz;
            engineHighPitch = firing / SynthBank.HighLayerHz;
            float x = Clamp01((rpm - 3200f) / 2000f);
            x = x * x * (3f - 2f * x);
            float load = active ? 0.62f + 0.38f * throttle : 0.45f;
            load *= 1f - 0.55f * shiftCut;
            engineLowVol = load * MathF.Cos(x * MathF.PI / 2f) * 0.9f;
            engineHighVol = load * MathF.Sin(x * MathF.PI / 2f) * 0.75f;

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
