using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Engine and tyre sound for the player's car. The loops are generated at startup (SynthBank), played
    /// on looping sources, and driven each frame by CarSoundModel from the car's state: two engine layers
    /// cross-faded and pitched by RPM through a simulated gearbox, tyre squeal from the slip angle and the
    /// handbrake, gravel rumble on the verge, and road and wind noise with speed.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        public VehicleController car;
        [Tooltip("Overall level; set from the Sound setting.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Quieter engine while the menu or results are up.")]
        public bool background;

        static AudioClip[] clips;
        readonly AudioSource[] src = new AudioSource[5];
        readonly CarSoundModel model = new CarSoundModel();
        static readonly float[] Mix = { 0.55f, 0.55f, 0.42f, 0.38f, 0.2f };
        float bg = 1f;

        void Awake()
        {
            if (clips == null)
            {
                clips = new[]
                {
                    Make("EngineLow", SynthBank.EngineLow()), Make("EngineHigh", SynthBank.EngineHigh()),
                    Make("Screech", SynthBank.Screech()), Make("Gravel", SynthBank.Gravel()), Make("Road", SynthBank.Road()),
                };
            }
            for (int i = 0; i < src.Length; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.clip = clips[i];
                s.loop = true;
                s.playOnAwake = false;
                s.spatialBlend = 0f; // the camera follows the car, so plain stereo
                s.volume = 0f;
                s.priority = i < 2 ? 0 : 64;
                // start the loops at different points so they never line up
                s.timeSamples = (i * 15731) % clips[i].samples;
                s.Play();
                src[i] = s;
            }
        }

        static AudioClip Make(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, SynthBank.Rate, false);
            c.SetData(data, 0);
            return c;
        }

        void Update()
        {
            if (car == null || car.Sim == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // the engine keeps running in slow motion; it stops with the game when paused
            if (Time.timeScale == 0f) return;
            bool active = car.controlsEnabled;
            float throttle = active ? car.LastThrottle : 0f;
            model.Update(dt, car.Sim, throttle, car.LastHandbrake, car.Session.onGrass, active);
            bg = Mathf.MoveTowards(bg, background ? 0.4f : 1f, dt * 2f);

            float slow = Mathf.Lerp(0.82f, 1f, Time.timeScale); // slow motion lowers everything a little
            Set(0, model.engineLowVol, model.engineLowPitch * slow, dt);
            Set(1, model.engineHighVol, model.engineHighPitch * slow, dt);
            Set(2, model.screechVol, model.screechPitch * slow, dt);
            Set(3, model.gravelVol, model.gravelPitch * slow, dt);
            Set(4, model.roadVol, model.roadPitch * slow, dt);
        }

        void Set(int i, float vol, float pitch, float dt)
        {
            var s = src[i];
            float target = vol * Mix[i] * volume * (i < 2 ? bg : Mathf.Min(1f, bg + 0.3f));
            // smooth over ~40 ms so level changes never click
            s.volume = Mathf.Lerp(s.volume, target, 1f - Mathf.Exp(-dt / 0.04f));
            s.pitch = Mathf.Clamp(pitch, 0.25f, 3f);
        }
    }
}
