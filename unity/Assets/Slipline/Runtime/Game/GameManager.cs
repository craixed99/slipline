using System;
using Slipline.Core;
using UnityEngine;
using UnityEngine.Scripting;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Slipline
{
    public class RunResult
    {
        public GameMode mode;
        public bool finished;
        public string reason;
        public long score, previousBest;
        public int rank, drifts, bestMult, resets;
        public float distance, time, longestDrift, topSpeed, bestTime;
        public bool newBestTime;
        public string carName;
        public string unlocked; // display names of cars unlocked by this run, or null
    }

    /// <summary>
    /// The game: builds the scene at startup (the scene file only holds this component), and runs the
    /// flow menu → choice of map → countdown → run → results. The main map is a closed road through a town. Its modes:
    ///  - Endless: lap after lap until a crash.
    ///  - Start to finish (Sprint): one lap against the clock.
    /// The other one is flat ground without a road, for driving about as long as one likes (<see cref="Map"/>).
    /// Behind the menu the car drifts through the town on its own, in a series of scenes.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public enum State { Menu, Playing, Paused, Ending, Results }

        /// <summary>Metre of the lap where a run starts: just before the line.</summary>
        const float StartS = 5f;
        /// <summary>The town is there at least this far around the car when a scene opens; the rest follows (m).</summary>
        const float BuiltAhead = 260f;

        public VehicleTuning tuning;

        public State state { get; private set; } = State.Menu;
        public GameMode mode = GameMode.Endless;
        /// <summary>The map on the screen.</summary>
        public Map map { get; private set; }
        public DriftRun Run { get; private set; }
        public RunResult LastResult { get; private set; }
        public VehicleController Car => car;
        public ChaseCamera Chase => chase;
        public SliderSteering Steering => steering;
        public int CarIndex { get; private set; }
        public int PaintIndex => car != null && car.visual != null ? car.visual.PaintIndex : 0;
        public event Action<State> StateChanged;

        VehicleController car;
        SliderSteering steering;
        CarAudio audio;
        GameSfx sfx;
        MusicPlayer music;
        public GameSfx Sfx => sfx;
        ChaseCamera chase;
        SceneLook look;
        TownWorld town;
        FlatGround plain;
        Showroom garage;
        TyreEffects fx;
        GameUI ui;
        DevHud dev;
        float endTimer;
        int scene = -1, resets;
        float dark = 1f; // how far the picture is faded out (1 = black)
        bool cutting;    // fading out, for the next scene behind the menu

        public float LapLength => town.Road.Lap;
        /// <summary>Who made the map data; has to be shown in the game.</summary>
        public string MapNotes => town.Notes;

        void Awake()
        {
            // portrait only, full frame rate (60, or 120 on ProMotion iPhones)
            Screen.orientation = ScreenOrientation.Portrait;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
#if UNITY_WEBGL && !UNITY_EDITOR
            // browser: -1 draws on every display refresh (requestAnimationFrame). Any other value makes Unity
            // time frames with setTimeout, which judders. iPhone Safari refreshes web pages at 60 Hz.
            Application.targetFrameRate = -1;
#else
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Mathf.Clamp(Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value), 60, 120);
#endif

            if (tuning == null) tuning = VehicleTuning.CreateDefault();
            var save = SaveSystem.Data;
            mode = (GameMode)Mathf.Clamp(save.mode, 0, 1);
            town = TownWorld.Create();

            // car
            var carGo = new GameObject("Car");
            car = carGo.AddComponent<VehicleController>();
            car.tuning = tuning;
            steering = carGo.AddComponent<SliderSteering>();
            car.steering = steering;
            audio = carGo.AddComponent<CarAudio>();
            audio.car = car;
            audio.flames = ExhaustFlames.Create(car);
            sfx = gameObject.AddComponent<GameSfx>();
            music = gameObject.AddComponent<MusicPlayer>();

            // camera and look
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 700f;
            look = new GameObject("SceneLook").AddComponent<SceneLook>();
            look.Apply(cam);
            // (no ?? here: Unity objects override == null, which ?? ignores)
            chase = cam.gameObject.GetComponent<ChaseCamera>();
            if (chase == null) chase = cam.gameObject.AddComponent<ChaseCamera>();
            chase.target = car;
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            // chosen car (falls back to the first if it is locked)
            CarIndex = CarCatalog.IndexOf(save.car);
            if (!SaveSystem.IsUnlocked(CarCatalog.Get(CarIndex))) CarIndex = 0;
            car.SetCar(CarCatalog.Get(CarIndex), SaveSystem.PaintFor(CarCatalog.Get(CarIndex).id));

            ui = new GameObject("GameUI").AddComponent<GameUI>();
            ui.Init(this);
            ApplySettings();
            EnterMenu();
        }

        // ------------------------------------------------------------------------------------
        // World

        /// <summary>Puts the car on a map, at a metre of its road, as a fresh start: no smoke, marks or run left over.</summary>
        void Place(Map on, float s, float speed)
        {
            if (fx != null) Destroy(fx.gameObject);
            Run = null;
            car.Init(on.plain ? TrackPath.Plane() : town.Road.Drive(), s, speed);
            var entry = CarCatalog.Get(CarIndex);
            car.Session.bodyLength = entry.length; car.Session.bodyWidth = entry.width;
            bool other = map != on;
            map = on;
            town.gameObject.SetActive(!on.plain);
            if (!on.plain) town.BuildAround(s, BuiltAhead);
            else if (plain == null) plain = FlatGround.Create();
            if (plain != null) plain.gameObject.SetActive(on.plain);
            if (other) Reflect();
            fx = TyreEffects.Create(car);
            chase.Snap();
            cutting = false; dark = 1f; // and fade in
        }

        /// <summary>What the paint reflects: the surroundings behind the car, so that the car itself is not in the picture.</summary>
        void Reflect()
        {
            const float behind = 14f, high = 1.6f;
            var track = car.Session.track; float s = car.Session.q.s - behind;
            var p = track.PointAt(s);
            look.Reflect(map.plain ? car.RenderPosition - car.transform.forward * behind + Vector3.up * high
                                   : new Vector3(p.x, track.Z(s) + high, p.y));
        }

        void LateUpdate()
        {
            if (car == null || car.Session == null) return;
            if (map.plain) plain.Follow(car.RenderPosition);
            else town.LookFrom(car.Session.q.s);
            Shader.SetGlobalVector("_TownCar", car.RenderPosition); // nothing may stand between it and the camera
        }

        void OpenScene(int k)
        {
            scene = k % ShowReel.Scenes.Length;
            Place(Map.Town, ShowReel.Scenes[scene].from, ShowReel.StartSpeed(car.tuning.parameters, town.Road.Drive(), scene));
        }

        /// <summary>One scene after another behind the main menu. In the garage and the other screens the car just drives on.</summary>
        void PlayScenes()
        {
            if (!cutting && ui.OnMainMenu && car.Session.q.s > ShowReel.Scenes[scene].to) cutting = true;
            if (cutting && dark >= 1f) OpenScene(scene + 1);
        }

        /// <summary>Fades the picture in, or out before a cut.</summary>
        void Fade()
        {
            const float seconds = 0.35f;
            dark = Mathf.MoveTowards(dark, cutting ? 1f : 0f, Mathf.Min(Time.unscaledDeltaTime, 0.05f) / seconds);
            ui.SetFade(dark);
        }

        // ------------------------------------------------------------------------------------
        // Flow

        void SetState(State s)
        {
            state = s;
            // engine quieter behind the menu and results; everything stops while paused
            if (audio != null) { audio.background = s == State.Results; audio.muted = s == State.Menu; }
            ApplyVolumes();
            if (music != null)
            {
                music.track = s == State.Playing || s == State.Paused || s == State.Ending ? MusicPlayer.Track.Race : MusicPlayer.Track.Menu;
                music.paused = s == State.Paused;
            }
            StateChanged?.Invoke(s);
        }

        public void EnterMenu()
        {
            Time.timeScale = 1f;
            car.showDriving = true;
            car.botDriving = false;
            car.controlsEnabled = true;
            car.respawnWhenOffRoad = true;
            OpenScene(scene + 1);
            steering.inputEnabled = false;
            steering.Release();
            SetState(State.Menu);
        }

        public void SelectMode(GameMode m)
        {
            mode = m;
            SaveSystem.Data.mode = (int)m;
            SaveSystem.Save();
        }

        /// <summary>Starts a run on a map: in the town in the chosen mode, on flat ground without an end.</summary>
        public void StartRun(Map on)
        {
            Time.timeScale = 1f;
            sfx.ResetCountdown();
            Place(on, on.plain ? 0f : StartS, 0f);
            resets = 0;
            Run = on.plain ? new DriftRun(GameMode.Endless, car.Session, 0f, 0f)
                : new DriftRun(mode, car.Session, StartS, mode == GameMode.Sprint ? TownRoad.Line + LapLength : 0f)
                {
                    lapLength = LapLength, lineS = TownRoad.Line,
                };
            var entry = CarCatalog.Get(CarIndex);
            Run.SetBody(entry.length, entry.width);
            car.Session.AfterStep = () => Run.Step(DriveSession.Dt);
            car.botDriving = car.showDriving = false;
            car.controlsEnabled = false;
            car.respawnWhenOffRoad = false;
            steering.inputEnabled = true;
            steering.Release();
            SetState(State.Playing);
        }

        public void Restart() => StartRun(map);

        public void Pause()
        {
            if (state != State.Playing) return;
            Time.timeScale = 0f;
            steering.Release();
            SetState(State.Paused);
        }

        public void Resume()
        {
            if (state != State.Paused) return;
            Time.timeScale = 1f;
            SetState(State.Playing);
        }

        void OnApplicationPause(bool paused) { if (paused) Pause(); }
        void OnApplicationFocus(bool focus) { if (!focus) Pause(); }

        void Update()
        {
            ReadKeys();
            if (state == State.Menu) PlayScenes();
            Fade();
            if (state == State.Playing && Run != null)
            {
                car.controlsEnabled = Run.Controllable;
                if (Run.resets != resets) // crashed on the way to the finish: back on the road
                {
                    resets = Run.resets;
                    sfx.Crash();
                    chase.Snap();
                    dark = 0.9f;
                }
                sfx.Countdown(Run.countdown, Run.phase == RunPhase.Countdown);
                if (Run.Over)
                {
                    steering.Release();
                    steering.inputEnabled = false;
                    if (Run.phase == RunPhase.Finished)
                    {
                        // cruise past the line on autopilot
                        car.botDriving = true;
                        car.controlsEnabled = true;
                        car.respawnWhenOffRoad = true;
                        endTimer = 2.2f;
                        sfx.Finish();
                    }
                    else
                    {
                        Time.timeScale = 0.45f; // brief slow motion on the crash
                        sfx.Crash();
                        endTimer = 1.4f;
                    }
                    SetState(State.Ending);
                }
            }
            else if (state == State.Ending)
            {
                endTimer -= Time.unscaledDeltaTime;
                if (endTimer <= 0f) FinishRun();
            }
        }

        void FinishRun()
        {
            Time.timeScale = 1f;
            var r = Run;
            var rec = SaveSystem.Records(r.mode);
            var entry = CarCatalog.Get(CarIndex);
            long prevBestAny = SaveSystem.BestAnyMode;
            var res = new RunResult
            {
                mode = r.mode,
                finished = r.phase == RunPhase.Finished,
                reason = r.endReason,
                score = r.scorer.total,
                previousBest = rec.Best,
                drifts = r.scorer.driftCount,
                bestMult = r.scorer.bestMult,
                resets = r.resets,
                distance = r.Distance,
                time = r.time,
                longestDrift = r.scorer.longestDrift,
                topSpeed = r.topSpeed,
                carName = entry.displayName,
            };
            float prevBestTime = rec.bestTime;
            res.rank = SaveSystem.AddRun(r.mode, new ScoreEntry
            {
                score = res.score, car = entry.displayName, distance = res.distance, time = res.time,
                bestMult = res.bestMult, date = DateTime.Now.ToString("d MMM yyyy"),
            }, res.finished);
            res.bestTime = rec.bestTime;
            res.newBestTime = res.finished && (prevBestTime <= 0f || res.time < prevBestTime);

            // cars unlocked by this run
            string unlocked = null;
            foreach (var c in CarCatalog.All)
                if (c.unlockScore > prevBestAny && c.unlockScore <= SaveSystem.BestAnyMode)
                    unlocked = unlocked == null ? c.displayName : unlocked + ", " + c.displayName;
            res.unlocked = unlocked;

            LastResult = res;
            SetState(State.Results);
        }

        public void QuitToMenu() => EnterMenu();

        // ------------------------------------------------------------------------------------
        // Garage and settings

        /// <summary>Whether the car stands in the garage's studio instead of driving through the town.</summary>
        public bool InGarage => garage != null && garage.gameObject.activeSelf;
        /// <summary>Whether the player has found out that a finger turns the car there.</summary>
        public bool GarageKnown => garage != null && garage.Touched;

        public void OpenGarage()
        {
            if (garage == null) garage = Showroom.Create(car, Camera.main, look);
            if (fx != null) Destroy(fx.gameObject);
            town.gameObject.SetActive(false);
            chase.enabled = false;
            garage.Open();
            cutting = false; dark = 1f; // and fade in
        }

        /// <summary>Back to the town, where the car goes on drifting.</summary>
        public void CloseGarage()
        {
            garage.Close();
            look.Day();
            town.gameObject.SetActive(true);
            chase.enabled = true;
            OpenScene(scene);
        }

        /// <summary>Shows a car (garage browsing), locked or not. Returns its entry.</summary>
        public CarEntry PreviewCar(int index)
        {
            index = ((index % CarCatalog.All.Length) + CarCatalog.All.Length) % CarCatalog.All.Length;
            var entry = CarCatalog.Get(index);
            car.SetCar(entry, SaveSystem.PaintFor(entry.id));
            if (InGarage) garage.ShowCar();
            CarIndex = index;
            return entry;
        }

        /// <summary>Makes the previewed car the chosen one (if unlocked); otherwise goes back to the chosen one.</summary>
        public void ConfirmCar()
        {
            var entry = CarCatalog.Get(CarIndex);
            if (SaveSystem.IsUnlocked(entry))
            {
                SaveSystem.Data.car = entry.id;
                SaveSystem.Save();
            }
            else PreviewCar(Mathf.Max(0, CarCatalog.IndexOf(SaveSystem.Data.car)));
        }

        public void SetPaint(int index)
        {
            if (car.visual == null) return;
            car.visual.SetPaint(index);
            SaveSystem.SetPaint(car.visual.Entry.id, car.visual.PaintIndex);
        }

        // ------------------------------------------------------------------------------------
        // For the development overlay and the browser check (tools/check-build.mjs)

        public void NextPaint() { if (car.visual != null) SetPaint(car.visual.PaintIndex + 1); }

        /// <summary>Puts the car further along the road.</summary>
        public void Skip(float metres) { if (!map.plain) Jump(car.Session.q.s + metres); }

        /// <summary>A run in which the test driver goes on from a metre of the town's lap.</summary>
        [Preserve]
        public void Visit(float s)
        {
            if (state != State.Playing || map.plain) StartRun(Map.Town);
            Run.phase = RunPhase.Driving; Run.countdown = 0f;
            car.botDriving = car.controlsEnabled = true;
            Jump(s);
        }

        /// <summary>One of the scenes behind the main menu.</summary>
        [Preserve]
        public void ShowScene(float k) { if (state == State.Menu && !InGarage) OpenScene(Mathf.RoundToInt(k)); }

        void Jump(float s)
        {
            town.BuildAround(s, BuiltAhead);
            car.Session.Respawn(s, Mathf.Max(car.Sim.speed, 15f));
            chase.Snap();
            dark = 0f;
        }

        /// <summary>Sound and Music settings to the sound buses; the car and effects go quiet while paused.</summary>
        void ApplyVolumes()
        {
            var st = SaveSystem.Data.settings;
            float sound = new[] { 0f, 0.45f, 1f }[Mathf.Clamp(st.sound, 0, 2)];
            float musicVol = new[] { 0f, 0.5f, 1f }[Mathf.Clamp(st.music, 0, 2)];
            bool paused = state == State.Paused;
            SoundOut.SetBus(SoundOut.Bus.Car, paused ? 0f : sound, 0.06f);
            SoundOut.SetBus(SoundOut.Bus.Sfx, paused ? 0f : sound, 0.06f);
            SoundOut.SetBus(SoundOut.Bus.Ui, sound);
            SoundOut.SetBus(SoundOut.Bus.Music, musicVol, 0.3f);
        }

        public void ApplySettings()
        {
            var s = SaveSystem.Data.settings;
            steering.mode = (SliderSteering.SliderMode)Mathf.Clamp(s.steerMode, 0, 1);
            steering.halfWidth = GameSettings.SliderHalfWidths[Mathf.Clamp(s.sensitivity, 0, 2)];
            steering.invert = s.invertSteering;
            chase.preset = (ChaseCamera.Preset)Mathf.Clamp(s.camera, 0, 2);
            look.SetQuality(s.quality);
            ApplyVolumes();
            if (ui != null) ui.ApplySettings();

            bool wantDev = s.devOverlay || Application.absoluteURL.Contains("#debug");
            if (wantDev && dev == null)
            {
                dev = new GameObject("DevHud").AddComponent<DevHud>();
                dev.car = car; dev.chase = chase; dev.steering = steering; dev.bootstrap = this;
                dev.showReadout = false;
                dev.topOffset = Screen.height * 0.13f;
            }
            else if (!wantDev && dev != null) { Destroy(dev.gameObject); dev = null; }
        }

        void ReadKeys()
        {
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame)
            {
                if (state == State.Playing) Pause();
                else if (state == State.Paused) Resume();
            }
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
            {
                if (state == State.Menu && ui.OnMainMenu) StartRun(Map.Town);
                else if (state == State.Results) Restart();
            }
            if (k.rKey.wasPressedThisFrame && (state == State.Results || state == State.Paused)) Restart();
#endif
        }
    }
}
