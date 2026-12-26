using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// All sound of the player's car. The engine, its pops and bangs and its turbos are recordings (a sound bank per
    /// engine, made by tools/build-sound); tyres, road and thuds are generated in code (SynthBank).
    /// CarSoundModel reads from the car's motion what engine and tyres are doing, CarVoices picks the recordings
    /// for it, and <see cref="SoundOut"/> plays them.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        sealed class Recordings { public SoundBank bank; public SoundOut.Clip[] clips; }

        public VehicleController car;
        /// <summary>Shows a flame with each bang; optional.</summary>
        public ExhaustFlames flames;
        [Tooltip("Quieter engine while the results are up.")]
        public bool background;
        [Tooltip("No car sound at all (main menu and garage).")]
        public bool muted;

        static readonly Dictionary<string, Recordings> loaded = new Dictionary<string, Recordings>();
        static SoundOut.Clip screech, gravel, road, scrape, thud;

        SoundOut.Voice vTurbo, vScreech, vGravel, vRoad, vScrape;
        SoundOut.Group engine;
        SoundOut.Clip[] clips;
        CarVoices voices;
        readonly CarSoundModel model = new CarSoundModel();
        EngineProfile fitted;
        float bg = 0f; // the game starts on the (silent) menu
        float quiet; // time until the next thud may sound (s)
        bool touched;

        void Start()
        {
            if (screech == null)
            {
                screech = SoundOut.MakeClip("Screech", SynthBank.Screech(), SynthBank.Rate);
                gravel = SoundOut.MakeClip("Gravel", SynthBank.Gravel(), SynthBank.Rate);
                road = SoundOut.MakeClip("Road", SynthBank.Road(), SynthBank.Rate);
                scrape = SoundOut.MakeClip("Scrape", SynthBank.Scrape(), SynthBank.Rate);
                thud = SoundOut.MakeClip("Thud", SynthBank.Thud(), SynthBank.Rate);
            }
            // loops start at different points so they never line up
            vScreech = SoundOut.Loop(screech, SoundOut.Bus.Car, false, 0.37f);
            vGravel = SoundOut.Loop(gravel, SoundOut.Bus.Car, false, 0.61f);
            vScrape = SoundOut.Loop(scrape, SoundOut.Bus.Car, false, 0.22f);
            vRoad = SoundOut.Loop(road, SoundOut.Bus.Car, false, 0.83f);
        }

        /// <summary>Loads the recordings of the fitted car's engine.</summary>
        void FitEngine()
        {
            var profile = EngineProfile.For(car.Entry != null ? car.Entry.id : "");
            if (profile == fitted) return;
            fitted = profile;
            StopEngine();
            model.SetEngine(profile);
            if (!loaded.TryGetValue(profile.sounds, out var r))
            {
                var file = Resources.Load<TextAsset>("Slipline/Sound/" + profile.sounds);
                if (file == null) { Debug.LogError("no recordings of the engine: " + profile.sounds); return; }
                r = new Recordings { bank = SoundBank.Read(file.bytes) };
                Resources.UnloadAsset(file);
                r.clips = new SoundOut.Clip[r.bank.clips.Count];
                for (int i = 0; i < r.clips.Length; i++)
                {
                    var c = r.bank.clips[i];
                    r.clips[i] = SoundOut.MakeClip(c.name, c.samples, c.rate);
                    c.samples = null; // the player has its own copy
                }
                loaded[profile.sounds] = r;
            }
            clips = r.clips;
            voices = new CarVoices(r.bank);
            engine = SoundOut.LoopGroup(System.Array.ConvertAll(voices.loops, i => clips[i]), SoundOut.Bus.Car);
            if (voices.turbo >= 0) vTurbo = SoundOut.Loop(clips[voices.turbo], SoundOut.Bus.Car, false, 0.1f);
        }

        void StopEngine()
        {
            engine?.Stop(); vTurbo?.Stop();
            engine = null; vTurbo = null; voices = null;
        }

        void OnDestroy()
        {
            StopEngine(); vScreech?.Stop(); vGravel?.Stop(); vRoad?.Stop(); vScrape?.Stop();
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
            model.Update(dt, car.Sim, throttle, car.Session.onGrass, active, car.Session.touching);
            bg = Mathf.MoveTowards(bg, muted ? 0f : background ? 0.4f : 1f, dt * 2f);
            float slow = Mathf.Lerp(0.82f, 1f, Time.timeScale); // slow motion lowers everything a little
            float other = muted ? bg : Mathf.Min(1f, bg + 0.3f);

            if (voices != null)
            {
                voices.Update(model, bg, slow);
                engine.Set(voices.engine.volumes, voices.engine.pitches, model.engineCutoff, 0.02f);
                vTurbo?.Set(voices.turboVol, model.turboPitch * slow);
                foreach (var p in voices.plays) SoundOut.OneShot(clips[p.clip], SoundOut.Bus.Car, p.volume, p.pitch, p.delay);
            }
            if (flames != null && bg > 0f)
                foreach (var e in model.shots)
                    if (e.kind <= CarShot.Shift && e.strength > 0.25f) flames.Bang(e.strength); // a mere crackle shows nothing
            vScreech.Set(model.screechVol * CarVoices.Screech * other, model.screechPitch * slow, 0f, 0.06f);
            vGravel.Set(model.gravelVol * CarVoices.Gravel * other, model.gravelPitch * slow, 0f, 0.06f);
            vRoad.Set(model.roadVol * CarVoices.Road * other, model.roadPitch * slow, 0f, 0.1f);
            vScrape.Set(model.scrapeVol * CarVoices.Scrape * other, model.scrapePitch * slow, 0f, 0.05f);
            Thuds(dt, other, slow);
        }

        /// <summary>Wheels over a kerb, and the body against a wall (a crash has a sound of its own).</summary>
        void Thuds(float dt, float level, float slow)
        {
            quiet -= dt;
            float kerb = car.KerbHit, wall = car.Session.touching && !touched && !car.Session.hitWall ? car.Session.impact : 0f;
            touched = car.Session.touching;
            car.KerbHit = 0f;
            if (wall > 0.3f) SoundOut.OneShot(thud, SoundOut.Bus.Car, Mathf.Clamp(wall / 7f, 0.25f, 1f) * level, Random.Range(0.75f, 0.85f) * slow);
            else if (kerb > 0.3f && quiet <= 0f) SoundOut.OneShot(thud, SoundOut.Bus.Car, Mathf.Clamp01(kerb / 1.6f) * 0.5f * level, Random.Range(1.05f, 1.25f) * slow);
            else return;
            quiet = 0.11f;
        }
    }
}
