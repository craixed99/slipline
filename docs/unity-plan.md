# Unity rebuild: architecture, migration and build pipeline

Status: **Stage 1 (research) done; Stages 2–3 (foundation, first physics scene) written.** The engine-free
physics core is tested here on every push. The Unity scenes and scripts have not been opened in Unity yet.
That happens on the first cloud build, which waits for the `UNITY_EMAIL` and `UNITY_PASSWORD` secrets (see "What's blocking" below).

## Engine and versions

| Item | Choice | Why |
|---|---|---|
| Engine | **Unity 6.7 LTS (6000.7.1f1)** | Latest LTS (released 9 Dec 2026). Unity's official CLI installs it on a GitHub runner, so it can be built in the cloud. |
| Render pipeline | URP, mobile asset made by the setup script: MSAA 4×, HDR, two shadow cascades with soft edges, 60 m shadow distance (100 m in High) | Mobile-first. |
| Input | Input System 1.20.2, with a legacy-input fallback in code | Required by the brief; the fallback keeps the project compiling whichever input backend a fresh project picks. |
| Language level | C# 9 | Unity's compiler level. The .NET test project is pinned to the same version, so code that builds in tests builds in Unity. |
| iOS minimum | iOS 15, iPhone only, portrait only, full screen | |

## Architecture

```
unity/
  Assets/Slipline/
    Core/          engine-free C# (asmdef: noEngineReferences)    ← unit-tested with dotnet
      Physics/     VehicleParams, DriftVehicleSim (handling law measured from Drifto recordings)
      Track/       TrackPath (centreline, room beside the road, projection queries; or flat ground without a road), TestCourse
      Town/        TownFile (reads the map), TownRoad (the closed lap as an endless road), ShowReel (the menu's scenes)
      Driving/     DriveSession (fixed 120 Hz stepping, surface, walls), SteerBot (planning driver for tests and the run-out), ShowDriver (clean drifts behind the menu), CameraArm (keeps the camera out of houses), Turntable (turning the car in the garage)
      Game/        DriftRun (rules of a run), DriftScorer
      Audio/       the engine's recordings (SoundBank, CarVoices), generated sounds and music, CarSoundModel
    Runtime/       Unity MonoBehaviours (asmdef refs Core + Input System)
      VehicleTuning      ScriptableObject: inspector tuning, live during play
      SliderSteering     one-thumb analog slider (dynamic/fixed), keyboard, gamepad
      VehicleController  runs DriveSession, interpolates, animates suspension and wheels
      Cars/              CarCatalog, CarVisual (the model: paint, wheels, lights)
      Town/              TownWorld (builds the town's meshes, nearest tiles first)
      Game/              GameManager (menu, choice of map, countdown, run, results), SaveSystem, Map
      UI/                GameUI (screens), HudView, UIKit
      Look/              SceneLook (light, air), FlatGround (the map "Test"), TyreEffects, ExhaustFlames
      Showroom           the garage: a photo studio in which a finger turns the car
      Audio/             CarAudio, GameSfx, MusicPlayer, SoundOut
      ChaseCamera        portrait framing presets, follows the car's nose
      DevHud             telemetry, slider visual, toggles, live tuning sliders (safe-area aware)
      MaterialLibrary    the car's materials, all with its own shader (Shaders/Car.hlsl)
    Shaders/             Town.hlsl, Studio.hlsl (shared by the shaders in Resources)
    Resources/Slipline/  car model, town map and textures, flat ground, studio, sound, fonts, material templates
    Editor/        ProjectSetup (portrait, iOS, URP, icon, scene, checks), GameTextures (import settings), BuildScript (CI builds)
    Branding/      AppIcon.png
  CoreTests/       .NET console project: physics and track checks (runs in CI)
  Packages/manifest.json, ProjectSettings/ProjectVersion.txt
```

Separation the brief asks for, and where each part lives now or later:

| Concern | Now | Later stage |
|---|---|---|
| Vehicle physics | Core/Physics | Tuned per car (Stage 6–7) |
| Vehicle input | Runtime/SliderSteering | Settings screen (Stage 7) |
| Camera | Runtime/ChaseCamera | Effects polish (Stage 6) |
| Road generation | Core/Track (test course) + Runtime/RoadBuilder | Endless procedural generator ported from `src/world/Track.ts` (Stage 5) |
| Environment | Ground plane only | Trees, rocks, rails, biomes (Stage 6) |
| Drift scoring | (none yet) | Core/Scoring, port of `src/game/Scoring.ts` adjusted to the research (Stage 5) |
| Audio | (none yet) | Runtime/Audio (Stage 6) |
| UI | DevHud (developer tool) | UI Toolkit screens (Stage 7) |
| Progression / save | (none yet) | Core/Progression + Runtime/SaveSystem (Stage 7) |

Rules the design follows:
- **Simulation is engine-free and fixed-step (120 Hz).** Rendering interpolates. Tests prove identical results at
  30/60/120 fps and with jittery frame times. The reference game shipped a "grip is frame-rate dependent" bug;
  this design can't have one.
- **Unity collision is not used for driving.** Road edges are analytic, from the track projection, which is
  cheaper and deterministic. Walls, hedges and houses are stored as the room beside each metre of the road.
- **Tuning is data.** `VehicleTuning` assets are editable in the inspector and live in-game (DevHud → Tune), and
  "Copy JSON" exports a tune from the phone.

The table above is the original plan. Since then every row has been built; see the folders above. The road is no longer
generated: the game's main map is a real town built by `tools/build-town`. The other one, "Test", is flat ground without a road.

## What was reused from the Three.js game

| Reused | How |
|---|---|
| Vehicle model and the play-tested tuning | Ported line by line to C# at first; replaced on 24 Dec 2026 by the law measured from Drifto recordings. |
| Car data sheets | Exported from `src/cars/cars.ts` by `npm run export-cars`; `VehicleParams.WithGameTune` turns them into handling. The Audi A4 B5 (id `osprey-95`) is Unity-only: its data sheet is in the same file (`HANDMADE`), its model comes from `tools/build-car`. |
| Road projection queries | `TrackPath` (same approach as `src/world/Track.ts`). |
| Bot drivers used as physics tests | The idea: `SteerBot` + `CoreTests` drive whole laps. |
| Game rules (grass grip and drag, off-road distance) | `DriveSession`. |
| Camera presets, HUD ideas, car designs | Reference only; reimplemented. |

The Three.js game stays untouched and keeps deploying at the site root until the Unity version reaches parity.

## Physics findings from this stage (measured by CoreTests)

**Superseded on 24 December 2026.** These numbers belong to the first Unity handling (a tyre model with a
stabiliser). The game now uses the law measured from Drifto recordings: see "Measured handling" in
[drifto-reference.md](drifto-reference.md).

| Check | Result |
|---|---|
| 0–100 km/h | 7.7 s (top speed 107 km/h) |
| Flick and release at 80 km/h | Rear steps out to 37°, recovers in 0.7 s, no spin |
| Flick and counter-steer | Recovers in 0.5 s, no spin |
| Hold full steer for 5 s | Settles at about 46°, no spin |
| Slider 40 / 60 / 80 / 100 % | 22° / 28° / 34° / 40° settled drift angle (was a switch: 2° then 40°) |
| Speed after 3 s of drift from 80 km/h | 77 km/h at 22°, 36 km/h at 40°: medium slides keep their speed, deep slides brake |
| Frame-rate independence | Identical to 0.000 m after 20 s at 30/60/120 fps and with jitter |
| Test course | Never overlaps (closest 47 m); curvature continuous; all six features present |
| Bots on the course (180 s) | Both full-lock bots complete it. The slider bot fails at the first R24 hairpin (see BUGS.md). |

Two changes came out of testing:
1. **Analog drift angle** (`analogAngle`, `minDriftFraction`, `analogCurve`, `analogPull`): the slider position
   sets how deep the slide may go. Without it, a slider behaves like an on/off switch.
2. **Progressive scrub** (`scrubCurve` = 3): with no brakes, sliding is the only way to slow down. Medium angles
   now keep speed and deep angles brake hard.

## Build pipeline (no personal computer)

```
iPhone → Claude Code cloud session → edit + dotnet CoreTests → push to GitHub
        → GitHub Actions: tests, web build, Unity WebGL build (unity-cli, Ubuntu runner)
        → a browser plays the build (tools/check-build.mjs); errors stop it from being published
        → GitHub Pages: https://poisoneleven.github.io/slipline/unity/  ← play in iPhone Safari
        → (later) Unity iOS build → Xcode on a macOS runner → TestFlight → install on iPhone
```

### What's blocking, and the options

1. **A Unity licence on the build machine. Chosen: free Unity Personal.**
   - The `unity-webgl` job uses [unity-cli](https://github.com/RageAgainstThePixel/unity-cli) (v4.2.7) on a
     GitHub Ubuntu runner. It installs the editor (version read from `ProjectVersion.txt`) plus the WebGL
     module through Unity's official CLI, then activates Personal headlessly with the Unity Licensing Client
     using the account's email and password. No licence file and no computer are needed.
   - Secrets (repo Settings → Secrets and variables → Actions): `UNITY_EMAIL`, `UNITY_PASSWORD`. Entered by
     the owner in GitHub only; never pasted into chat. The job is skipped until both exist.
   - **Risk:** two-factor sign-in on the Unity account may block headless activation (unity-cli does not
     document 2FA). Fallback: activate once in Unity Hub inside a GitHub Codespace with a browser desktop,
     then store the resulting `Unity_lic.ulf` as `UNITY_LICENSE` (unity-cli tries that file first).
   - Alternatives not used: a Pro/Plus serial (`UNITY_SERIAL`, paid); Unity Build Automation (pricing unchecked).
2. **Testing on a real iPhone (Stage 8).** A native build needs an Apple Developer Program membership
   ($99/year), signing set up with an App Store Connect API key, and a macOS build runner. Then TestFlight
   installs it on your phone. Until then, the WebGL build in Safari is the preview. Unity 6 supports mobile
   browsers, but its performance is not representative of a native build.

## Stage gates

| Stage | Done when |
|---|---|
| 2 Foundation | The first cloud build compiles the project and produces a WebGL build that loads in iPhone Safari. |
| 3 Physics scene | You can drive the test course with the slider on your phone. Telemetry and tuning work. |
| 4 Physics tuning | You sign off the feel after hands-on play against Drifto (the checklist in drifto-reference.md). Tunes are copied back as JSON. |
| 5 Gameplay | Endless generator, final camera, scoring. |
| 6 Visual quality | Real car model, environment, smoke, skid marks, audio. |
| 7 Polish | UI, garage, progression, customisation. |
| 8 iOS | TestFlight build profiled on iPhone at a stable 60 fps. |
