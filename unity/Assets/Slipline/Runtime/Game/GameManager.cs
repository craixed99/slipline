using System;
using Slipline.Core;
using UnityEngine;
#if SLIPLINE_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Slipline
{
    public class RunResult
    {
        public GameMode mode;
        public LevelId level;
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
    /// flow menu → countdown → run → results. Modes:
    ///  - Endless: a new procedural road every run; the run ends when you leave the road.
    ///  - Start to finish (Sprint): the same 3 km course every time, with a finish line.
    /// The menu shows the selected car drifting down a road on its own.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public enum State { Menu, Playing, Paused, Ending, Results }

        public const int SprintSeed = 20261222;
        public const float SprintLength = 3000f;
        const float StartS = 5f;

        public VehicleTuning tuning;
        [Tooltip("Default car from CarCatalog (kestrel-s, kestrel-c, osprey-t, osprey-f, kaze-s, raijin-gt).")]
        public string carId = "kestrel-s";

        public State state { get; private set; } = State.Menu;
        public GameMode mode = GameMode.Endless;
        public LevelId level = LevelId.Countryside;
        public DriftRun Run { get; private set; }
        public RunResult LastResult { get; private set; }
        public VehicleController Car => car;
        public ChaseCamera Chase => chase;
        public SliderSteering Steering => steering;
        public HandbrakeInput Handbrake => handbrake;
        public int CarIndex { get; private set; }
        public int PaintIndex => car != null && car.visual != null ? car.visual.PaintIndex : 0;
        public event Action<State> StateChanged;

        VehicleController car;
        SliderSteering steering;
        HandbrakeInput handbrake;
        CarAudio audio;
        GameSfx sfx;
        MusicPlayer music;
        public GameSfx Sfx => sfx;
        ChaseCamera chase;
        SceneLook look;
        RoadBuilder road;
        TyreEffects fx;
        GameObject markers;
        GameUI ui;
        DevHud dev;
        float endTimer;
        int menuSeed;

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
            level = (LevelId)Mathf.Clamp(save.level, 0, Levels.All.Length - 1);

            // car
            var carGo = new GameObject("Car");
            car = carGo.AddComponent<VehicleController>();
            car.tuning = tuning;
            steering = carGo.AddComponent<SliderSteering>();
            handbrake = carGo.AddComponent<HandbrakeInput>();
            car.steering = steering;
            car.handbrake = handbrake;
            audio = carGo.AddComponent<CarAudio>();
            audio.car = car;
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

            // chosen car (falls back to the default if it is locked)
            int idx = CarCatalog.IndexOf(save.car);
            if (idx < 0 || !SaveSystem.IsUnlocked(CarCatalog.Get(idx))) idx = Mathf.Max(0, CarCatalog.IndexOf(carId));
            CarIndex = idx;
            car.SetCar(CarCatalog.Get(CarIndex), SaveSystem.PaintFor(CarCatalog.Get(CarIndex).id));

            ui = new GameObject("GameUI").AddComponent<GameUI>();
            ui.Init(this);
            ApplySettings();
            EnterMenu();
        }

        // ------------------------------------------------------------------------------------
        // World

        public PillarField Pillars { get; private set; }

        void BuildWorld(TrackPath track, float startS, float startSpeed, LevelId lvl)
        {
            if (road != null) Destroy(road.gameObject);
            if (fx != null) Destroy(fx.gameObject);
            if (markers != null) Destroy(markers);
            Run = null;
            car.Init(track, startS, startSpeed);
            // car park: concrete beyond the lane (no grass slowdown), and pillars to avoid
            Pillars = lvl == LevelId.CarPark ? new PillarField(track) : null;
            if (Pillars != null)
            {
                // no road: the whole deck is drivable up to the barriers at the back of the bays
                car.Session.grassGrip = 1f; car.Session.grassDrag = 0f;
                car.Session.grassMargin = 5.6f; car.Session.offRoadLimit = 6.2f;
            }
            road = new GameObject("Road").AddComponent<RoadBuilder>();
            road.Init(track, car.transform, lvl, Pillars);
            look.SetLevel(lvl);
            road.BuildAll(car.Session.q.s);
            fx = TyreEffects.Create(car);
            chase.Snap();
        }

        void LateUpdate()
        {
            if (car != null && car.Session != null && road != null) road.Refresh(car.Session.q.s);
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
            menuSeed = UnityEngine.Random.Range(1, int.MaxValue);
            BuildWorld(ProceduralCourse.Endless(menuSeed), StartS, 18f, LevelId.Countryside);
            car.botDriving = true;
            car.controlsEnabled = true;
            car.respawnWhenOffRoad = true;
            steering.inputEnabled = false;
            steering.Release();
            handbrake.inputEnabled = false;
            SetState(State.Menu);
        }

        public void SelectMode(GameMode m)
        {
            mode = m;
            SaveSystem.Data.mode = (int)m;
            SaveSystem.Save();
        }

        public void SelectLevel(LevelId l)
        {
            level = l;
            SaveSystem.Data.level = (int)l;
            SaveSystem.Save();
        }

        public void StartRun() => StartRun(mode, level);

        public void StartRun(GameMode m, LevelId lvl)
        {
            SelectMode(m);
            SelectLevel(lvl);
            var info = Levels.Get(lvl);
            Time.timeScale = 1f;
            sfx.ResetCountdown();
            float finishS = 0f;
            TrackPath track;
            if (m == GameMode.Sprint)
            {
                track = ProceduralCourse.Sprint(info.sprintSeed, StartS + SprintLength, info.style);
                finishS = StartS + SprintLength;
                track.Ensure(finishS + 60f);
            }
            else track = ProceduralCourse.Endless(UnityEngine.Random.Range(1, int.MaxValue), 7000f, info.style);

            BuildWorld(track, StartS, 0f, lvl);
            markers = CourseMarkers.Create(track, StartS + 2.5f, m == GameMode.Sprint ? finishS : -1f);

            Run = new DriftRun(m, car.Session, StartS, finishS) { pillars = Pillars };
            var entry = CarCatalog.Get(CarIndex);
            Run.SetBody(entry.length, entry.width);
            car.Session.AfterStep = () => Run.Step(DriveSession.Dt);
            car.botDriving = false;
            car.controlsEnabled = false;
            car.respawnWhenOffRoad = false;
            steering.inputEnabled = true;
            steering.Release();
            handbrake.inputEnabled = true;
            SetState(State.Playing);
        }

        public void Restart() => StartRun(mode, level);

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
            if (state == State.Playing && Run != null)
            {
                car.controlsEnabled = Run.Controllable;
                sfx.Countdown(Run.countdown, Run.phase == RunPhase.Countdown);
                if (Run.Over)
                {
                    steering.Release();
                    steering.inputEnabled = false;
                    handbrake.inputEnabled = false;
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
            var rec = SaveSystem.Records(r.mode, level);
            var entry = CarCatalog.Get(CarIndex);
            long prevBestAny = SaveSystem.BestAnyMode;
            var res = new RunResult
            {
                mode = r.mode,
                level = level,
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
            res.rank = SaveSystem.AddRun(r.mode, level, new ScoreEntry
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

        /// <summary>Shows a car (garage browsing), locked or not. Returns its entry.</summary>
        public CarEntry PreviewCar(int index)
        {
            index = ((index % CarCatalog.All.Length) + CarCatalog.All.Length) % CarCatalog.All.Length;
            var entry = CarCatalog.Get(index);
            car.SetCar(entry, SaveSystem.PaintFor(entry.id));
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

        // dev overlay buttons
        public void NextCar() { PreviewCar(CarIndex + 1); ConfirmCar(); }
        public void NextPaint() { if (car.visual != null) SetPaint(car.visual.PaintIndex + 1); }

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
                if (state == State.Menu && ui.OnMainMenu) StartRun();
                else if (state == State.Results) Restart();
            }
            if (k.rKey.wasPressedThisFrame && (state == State.Results || state == State.Paused)) Restart();
#endif
        }
    }
}
