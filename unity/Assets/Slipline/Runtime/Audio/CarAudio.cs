using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Engine and tyre sound for the player's car. The loops are generated in code (SynthBank) for each
    /// car's engine profile, played on looping sources, and driven each frame by CarSoundModel from the
    /// car's state: two engine layers cross-faded and pitched by RPM through a simulated gearbox, turbo
    /// whistle and blow-off, tyre squeal from the slip angle and the handbrake, gravel rumble on the
    /// verge, and road and wind noise with speed.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        public VehicleController car;
        [Tooltip("Overall level; set from the Sound setting.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Quieter engine while the menu or results are up.")]
        public bool background;

        enum Ch { EngineLow, EngineHigh, Turbo, Screech, Gravel, Road, Count }
        static readonly float[] Mix = { 0.55f, 0.55f, 0.3f, 0.42f, 0.38f, 0.2f };

        static readonly Dictionary<string, AudioClip[]> engineClips = new Dictionary<string, AudioClip[]>();
        static AudioClip turbo, screech, gravel, road, blowOff;

        readonly AudioSource[] src = new AudioSource[(int)Ch.Count];
        AudioSource oneShot;
        readonly CarSoundModel model = new CarSoundModel();
        string engineId;
        float bg = 1f;

        void Awake()
        {
            if (screech == null)
            {
                turbo = Make("Turbo", SynthBank.TurboWhistle());
                screech = Make("Screech", SynthBank.Screech());
                gravel = Make("Gravel", SynthBank.Gravel());
                road = Make("Road", SynthBank.Road());
                blowOff = Make("BlowOff", SynthBank.BlowOff());
            }
            for (int i = 0; i < src.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.loop = true;
                s.playOnAwake = false;
                s.spatialBlend = 0f; // the camera follows the car, so plain stereo
                s.volume = 0f;
                s.priority = i < 2 ? 0 : 64;
                src[i] = s;
            }
            Loop(Ch.Turbo, turbo); Loop(Ch.Screech, screech); Loop(Ch.Gravel, gravel); Loop(Ch.Road, road);
            oneShot = gameObject.AddComponent<AudioSource>();
            oneShot.playOnAwake = false; oneShot.spatialBlend = 0f; oneShot.priority = 32;
        }

        void Loop(Ch ch, AudioClip clip)
        {
            var s = src[(int)ch];
            if (s.clip == clip) return;
            s.clip = clip;
            // start the loops at different points so they never line up
            s.timeSamples = ((int)ch * 15731) % clip.samples;
            s.Play();
        }

        public static AudioClip Make(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, SynthBank.Rate, false);
            c.SetData(data, 0);
            return c;
        }

        /// <summary>Loads (or generates once) the engine loops of the fitted car.</summary>
        void FitEngine()
        {
            string id = car.Entry != null ? car.Entry.id : "";
            if (id == engineId) return;
            engineId = id;
            var profile = EngineProfile.For(id);
            if (!engineClips.TryGetValue(id, out var clips))
            {
                clips = new[] { Make("EngineLow " + id, SynthBank.EngineLayer(profile, false)), Make("EngineHigh " + id, SynthBank.EngineLayer(profile, true)) };
                engineClips[id] = clips;
            }
            model.SetEngine(profile);
            Loop(Ch.EngineLow, clips[0]);
            Loop(Ch.EngineHigh, clips[1]);
        }

        void Update()
        {
            if (car == null || car.Sim == null) return;
            FitEngine();
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // the engine keeps running in slow motion; everything stops with the game when paused
            if (Time.timeScale == 0f) return;
            bool active = car.controlsEnabled;
            float throttle = active ? car.LastThrottle : 0f;
            model.Update(dt, car.Sim, throttle, car.LastHandbrake, car.Session.onGrass, active);
            bg = Mathf.MoveTowards(bg, background ? 0.4f : 1f, dt * 2f);

            float slow = Mathf.Lerp(0.82f, 1f, Time.timeScale); // slow motion lowers everything a little
            Set(Ch.EngineLow, model.engineLowVol, model.engineLowPitch * slow, dt);
            Set(Ch.EngineHigh, model.engineHighVol, model.engineHighPitch * slow, dt);
            Set(Ch.Turbo, model.turboVol, model.turboPitch * slow, dt);
            Set(Ch.Screech, model.screechVol, model.screechPitch * slow, dt);
            Set(Ch.Gravel, model.gravelVol, model.gravelPitch * slow, dt);
            Set(Ch.Road, model.roadVol, model.roadPitch * slow, dt);
            if (model.blowOff)
            {
                oneShot.pitch = Random.Range(0.94f, 1.06f) * (model.engine.turboHz / 3000f);
                oneShot.PlayOneShot(blowOff, model.blowOffVol * 0.5f * volume * bg);
            }
        }

        void Set(Ch ch, float vol, float pitch, float dt)
        {
            int i = (int)ch;
            var s = src[i];
            float target = vol * Mix[i] * volume * (i < 3 ? bg : Mathf.Min(1f, bg + 0.3f));
            // smooth over ~40 ms so level changes never click
            s.volume = Mathf.Lerp(s.volume, target, 1f - Mathf.Exp(-dt / 0.04f));
            s.pitch = Mathf.Clamp(pitch, 0.25f, 3f);
        }
    }
}
