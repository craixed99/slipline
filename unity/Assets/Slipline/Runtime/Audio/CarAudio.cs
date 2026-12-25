using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Engine and tyre sound for the player's car. The loops are generated in code (SynthBank) for each
    /// car's engine profile and played through <see cref="SoundOut"/>; CarSoundModel drives them from
    /// the car's state: two engine layers cross-faded and pitched by RPM through a simulated gearbox,
    /// a tone filter that opens with revs and throttle, turbo whistle, blow-off and flutter, pops and bangs
    /// from the exhaust (with its flames), tyre squeal from the drift angle, gravel rumble on the verge, and
    /// road and wind noise.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        public VehicleController car;
        /// <summary>Shows a flame with each bang; optional.</summary>
        public ExhaustFlames flames;
        [Tooltip("Quieter engine while the results are up.")]
        public bool background;
        [Tooltip("No car sound at all (main menu and garage).")]
        public bool muted;

        static readonly float[] Mix = { 0.6f, 0.6f, 0.28f, 0.4f, 0.38f, 0.22f };
        static readonly Dictionary<string, SoundOut.Clip[]> engineClips = new Dictionary<string, SoundOut.Clip[]>();
        static SoundOut.Clip turbo, screech, gravel, road, blowOff, flutter;
        static SoundOut.Clip[] pops;

        SoundOut.Voice engLow, engHigh, vTurbo, vScreech, vGravel, vRoad;
        readonly CarSoundModel model = new CarSoundModel();
        string engineId;
        float bg = 0f; // the game starts on the (silent) menu

        void Start()
        {
            if (screech == null)
            {
                turbo = SoundOut.MakeClip("Turbo", SynthBank.TurboWhistle(), SynthBank.Rate);
                screech = SoundOut.MakeClip("Screech", SynthBank.Screech(), SynthBank.Rate);
                gravel = SoundOut.MakeClip("Gravel", SynthBank.Gravel(), SynthBank.Rate);
                road = SoundOut.MakeClip("Road", SynthBank.Road(), SynthBank.Rate);
                blowOff = SoundOut.MakeClip("BlowOff", SynthBank.BlowOff(), SynthBank.Rate);
                flutter = SoundOut.MakeClip("Flutter", SynthBank.Flutter(), SynthBank.Rate);
                pops = System.Array.ConvertAll(SynthBank.Pops(), p => SoundOut.MakeClip("Pop", p, SynthBank.Rate));
            }
            // loops start at different points so they never line up
            vTurbo = SoundOut.Loop(turbo, SoundOut.Bus.Car, false, 0.1f);
            vScreech = SoundOut.Loop(screech, SoundOut.Bus.Car, false, 0.37f);
            vGravel = SoundOut.Loop(gravel, SoundOut.Bus.Car, false, 0.61f);
            vRoad = SoundOut.Loop(road, SoundOut.Bus.Car, false, 0.83f);
        }

        /// <summary>Loads (or generates once) the engine loops of the fitted car.</summary>
        void FitEngine()
        {
            string id = car.Entry != null ? car.Entry.id : "";
            if (id == engineId && engLow != null) return;
            engineId = id;
            var profile = EngineProfile.For(id);
            if (!engineClips.TryGetValue(id, out var clips))
            {
                clips = new[]
                {
                    SoundOut.MakeClip("EngineLow " + id, SynthBank.EngineLayer(profile, false), SynthBank.Rate),
                    SoundOut.MakeClip("EngineHigh " + id, SynthBank.EngineLayer(profile, true), SynthBank.Rate),
                };
                engineClips[id] = clips;
            }
            engLow?.Stop(); engHigh?.Stop();
            engLow = SoundOut.Loop(clips[0], SoundOut.Bus.Car, true, 0f);
            engHigh = SoundOut.Loop(clips[1], SoundOut.Bus.Car, true, 0.5f);
            model.SetEngine(profile);
        }

        void OnDestroy()
        {
            engLow?.Stop(); engHigh?.Stop(); vTurbo?.Stop(); vScreech?.Stop(); vGravel?.Stop(); vRoad?.Stop();
        }

        void Update()
        {
            if (car == null || car.Sim == null || vRoad == null) return;
            FitEngine();
            // the sound stops with the game when paused (the car bus is muted), and carries on in slow motion
            if (Time.timeScale == 0f) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            bool active = car.controlsEnabled;
            float throttle = active ? car.LastThrottle : 0f;
            model.Update(dt, car.Sim, throttle, car.Session.onGrass, active);
            bg = Mathf.MoveTowards(bg, muted ? 0f : background ? 0.4f : 1f, dt * 2f);
            float slow = Mathf.Lerp(0.82f, 1f, Time.timeScale); // slow motion lowers everything a little
            float other = muted ? bg : Mathf.Min(1f, bg + 0.3f);

            engLow.Set(model.engineLowVol * Mix[0] * bg, model.engineLowPitch * slow, model.engineCutoff);
            engHigh.Set(model.engineHighVol * Mix[1] * bg, model.engineHighPitch * slow, model.engineCutoff);
            vTurbo.Set(model.turboVol * Mix[2] * bg, model.turboPitch * slow);
            vScreech.Set(model.screechVol * Mix[3] * other, model.screechPitch * slow, 0f, 0.06f);
            vGravel.Set(model.gravelVol * Mix[4] * other, model.gravelPitch * slow, 0f, 0.06f);
            vRoad.Set(model.roadVol * Mix[5] * other, model.roadPitch * slow, 0f, 0.1f);
            SoundOut.OneShot(blowOff, SoundOut.Bus.Car, model.blowOffVol * 0.5f * bg, Random.Range(0.9f, 1.02f) * slow);
            SoundOut.OneShot(flutter, SoundOut.Bus.Car, model.flutterVol * 0.55f * bg, Random.Range(0.94f, 1.06f) * slow);
            if (model.bang > 0f && bg > 0f)
            {
                var pop = pops[SynthBank.PopFor(model.bang, Random.value)];
                SoundOut.OneShot(pop, SoundOut.Bus.Car, (0.35f + 0.75f * model.bang) * bg, Random.Range(0.9f, 1.12f) * slow);
                if (flames != null) flames.Bang(model.bang);
            }
        }
    }
}
