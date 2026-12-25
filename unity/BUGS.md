# Bugs, risks and unfinished work (Unity rebuild)

Updated with every milestone. Newest first within each section.

## Open: needs verification

- **iPhone Safari is untested.** Verified only in headless Chromium at iPhone 13 size (software rendering, 2–3
  FPS there): the build loads, the scene runs, and a touch drag on the lower half steers (steer 1.00, drift
  starts). Real FPS, Safari's WebGL and touch behaviour need a phone.
- **`SuspendError: trying to suspend without WebAssembly.promising` on touchstart/touchend** (Chromium, Unity
  6.7 web runtime). It comes from Unity's own touch handler, not project code, and the game keeps running and
  steering. Safari has no native JSPI, so it may not occur there. Watch for it on the phone.
- **The web build is 44 MB uncompressed** (WebGL compression is off because GitHub Pages can't send the
  headers). First load on mobile data is slow; Safari caches it afterwards.

## Game modes, menus and scoring (22 Dec 2026)

- Main menu (with the car driving behind it), garage (car and paint; browsing, stats and unlocks appear as soon
  as the catalogue holds more than one car), settings,
  records (top 10 per mode), pause and results screens. Built from code in `Runtime/UI`.
- Endless and start-to-finish modes (`ProceduralCourse`, `DriftRun`), drift scoring with multiplier and
  chains (`DriftScorer`, ported from the web game). Rules and generator are covered by `CoreTests`.
- Unverified on a real iPhone: the pause-on-background behaviour.

## Graphics upgrade (22 Dec 2026)

- **The garage holds one car, the Audi A4 B5** (owner's request, 25 Dec 2026). The six parametric cars of the web
  game were in it before; to bring one back, add it to `GARAGE` in `tools/export-cars/export.ts` and run
  `npm run export-cars`. Models are glTF, imported by glTFast. At load time every glTF material is converted to URP Lit (`MaterialLibrary.FromGltf`): glTFast's own
  shaders drew nothing in the first web build. Not converted: clear-coat (URP Lit has none), so paint
  reflections are a single smooth layer.
- **Rim styles and rim finishes from the web garage are not in Unity yet.** The model has one rim. Paint colours
  work (dev HUD: Paint).
- **Smoke and skid marks use URP Particles/Unlit** (transparent, vertex-coloured) from Resources materials.
  Unverified on a phone.
- **Post-processing and HDR on WebGL** are capped to ~1700 px render height for phones. Real-device FPS is
  unmeasured.

## Audi A4 B5, id `osprey-95` (25 Dec 2026)

- **Own model, built by scripts** (`tools/build-car`, about 118k triangles): a nineties sports sedan with the proportions
  and lines of a real German sedan of that time, measured from photographs and published dimensions. No badge or logo of its
  maker is on the car. The garage calls it by its real name at the owner's request (private project): rename it in `src/cars/cars.ts`
  before a public release. The photographs are not in the repository.
- Heavier than the web game's cars (35k triangles) but with fewer draw calls. Unmeasured on a phone.
- The rim, exhaust and lowered ride height are this car's own; the cabin is simplified (no instruments).

## Fixed (first Unity build, 22 Dec 2026)

- **First compile:** the project compiled and built for WebGL in the cloud with no errors (one CS0162 warning
  in SliderSteering, from the input-system branch). Headless Personal licence activation works once the Unity
  account has a real password. The URP version and `UniversalRenderPipelineAsset.Create` were fine.
- **Camera put the car below the screen:** the aim point was 10 m ahead and the camera 11 m back from it, so
  the camera sat almost above the car. The camera now sits behind the car and solves its pitch so the car is
  at a set screen height (`carScreenY`). Presets were raised so the portrait view shows the full road width.
- **"Can't add component because class 'CapsuleCollider' doesn't exist!":** engine-code stripping removed
  the collider classes `CreatePrimitive` adds. `Assets/link.xml` keeps them.

- **Touch in the browser (WebGL):** the slider reads `Touchscreen.primaryTouch`. Behaviour in iOS Safari is
  unverified until the first WebGL build.

## Crash at start right after an update (24 Dec 2026, iPhone)

- Seen as a screen full of `2362@wasm-function[2362]` lines. The function numbers belong to the previous build: the
  phone ran its code with the new build's data file. Every build used the same file names, GitHub Pages lets browsers
  keep files for 10 minutes, and Unity re-checks only the data file.
- Fixed when publishing (`tools/place-unity-build.sh`): each build gets a folder of its own, and the previous build
  stays online beside it. The page also reloads itself once if starting fails, and shows errors as one line.
- A cancelled or failed Unity build used to publish the site without the game (offline 15:05-15:15 UTC that day).
  Now only complete sites are published. `.github/workflows/restore.yml` puts an earlier build back online.

## Nothing glowed in builds (24 Dec 2026)

- Ceiling lamps, headlights, tail lights and the banner over the finish line use the emissive material templates, but Unity 6.7
  removed the `_EMISSION` keyword from them: URP now keeps it only with `RealtimeDirectEmission` set, and
  `ProjectSetup` set no flag. Found by reading the materials in the published `WebGL.data`.
- Fixed in `ProjectSetup`; the build now stops if the templates lose the keyword.

## Handling, camera and steering rebuilt from Drifto recordings (24 Dec 2026)

- The tyre-model car is gone. `DriftVehicleSim` now runs the handling law measured in the owner's recordings
  (docs/drifto-reference.md); CoreTests replays the recorded thumb movements and compares. What is measured and what
  is our own addition is listed at the end of that document.
- `SteerBot` is new: it plans 2.5 s ahead with the car's own law. In CoreTests it reacts 0.1 s late, like a quick
  player, and must finish every level.
- Corners were widened (see `ProceduralCourse`), so the start-to-finish courses are new. Records made before this
  date were set on the old courses with the old handling.
- The camera swings up to about 10 m off the road's centre in a drift. City buildings and trees stand far enough back
  for the Regular and Close camera; with Far it can still dip behind a building front now and then.
- Not yet judged by a person: the spin guard beyond 57° of drift, how the other five cars feel, and whether the
  corners suit a player as well as they suit the bot.
- Lifting the thumb centres the steering. Whether Drifto does this is unknown.

## Unfinished by design (later stages)

- **Placeholder car (fallback only now):** box body, cylinder wheels; used only if a car model fails to load.
- **No audio yet** in the Unity version (engine, tyres, UI sounds).
- **One start-to-finish course** (3 km, fixed seed). The code supports more (`ProceduralCourse.Sprint(seed, length)`).
- **No obstacles** (cones) or guardrail collisions yet: the rails are visual, and the run ends 4.2 m beyond the
  road edge.
- **Finish gantry has no lettering** (chequered banner only).
- **UI uses uGUI's legacy Text** with the built-in font: crisp enough on phones, but no custom typeface.
- Road-edge failure is a respawn in the test scene. Walls and rules come in Stage 5.
- No iOS signing or TestFlight pipeline (Stage 8; needs an Apple Developer account).

## Sound

- All sound is generated in code at startup (`Core/Audio/SynthBank.cs`, `SynthSfx.cs`), so there are no audio
  files to license.
- Engines: one `EngineProfile` per car (cylinders, exhaust resonances, rasp, V-engine burble, rev range,
  turbo, pops). The Audi A4 B5 has a tuned twin-turbo V6.
- `CarSoundModel`: 5-speed gearbox in each car's rev range, squeal from the drift angle, gravel off
  the tarmac, road and wind with speed.
- **Turbo, pops and bangs (25 Dec 2026).** The game holds the throttle open all the time, so there is no lift
  for a turbo to dump or an exhaust to pop on. The sound lifts where a driver would, read from the car's
  motion: flicking it in, swinging it over, catching it. Whistle while the boost builds, blow-off and a bang
  on upshifts, compressor flutter and a run of crackles on lifts, with flames (`ExhaustFlames`). It is sound and
  light only; the driving is unchanged. The balance was set by measuring a rendered drive, not by ear.
- `GameSfx`: countdown beeps and GO, multiplier ticks rising up a scale, banked-drift chimes (bigger at x5+ or
  5,000+), pot-lost tone, close-call whoosh, finish fanfare, crash.
- `dotnet run -- --wav out.wav` in CoreTests renders every car plus the effects for listening.
- Music (`SynthMusic.cs`): original loops in A minor (Am F C G), sequenced and synthesised in code at 22 kHz.
  Menu: 8 bars at 92 BPM, pads, bass, echoing arpeggio. Race: 16 bars at 122 BPM, drums, pumping pads,
  bass, arpeggio, lead melody in the second half. Cross-faded by `MusicPlayer`; quieter while paused. About
  0.15 s to generate on a desktop CPU; more in the browser (not measured on iPhone yet).
- Menu buttons click (confirm for Play/Retry/Resume/Select, a lower note for Back/Menu).
- Settings: Music and Sound, each Off / Quiet / Full.
- Not yet: wall-hit sounds (no wall collisions yet); only one race track and one menu track.
- Browsers start audio only after the first tap; Unity handles that.

## Sound playback in the web build (after "sounds buggy: cuts in and out, unrealistic", Home Screen app)

- Unity's web audio muted and restarted quiet looping sources and stepped volume/pitch once per frame.
  The web build now plays everything through `Plugins/WebGL/SliplineAudio.jslib` (own AudioContext,
  continuous loops, setTargetAtTime glides, a limiter, resume on the next touch after iOS interrupts audio).
  `Runtime/Audio/SoundOut.cs` is the C# side; outside WebGL it uses AudioSources with the same smoothing.
- Engine: a low-pass tone filter that opens with revs and throttle; warmer loops (less rasp). Tyre squeal
  lower and rougher.
- Safe area: `Plugins/WebGL/SliplinePage.jslib` reads CSS env(safe-area-inset-*) for the UI.
- Not verified on an iPhone yet.

## UI style (purple/coral overhaul)

- Font: Montserrat (SIL Open Font Licence, `Assets/Slipline/ThirdParty/Montserrat/OFL.txt`), Light/Medium/Bold
  cut from the variable font and subset to Latin; in `Resources/Slipline/Fonts`. The developer overlay keeps
  Unity's built-in font (it uses Greek letters).
- Style inspired by a reference screenshot of a commercial menu pack; nothing from the pack itself is used.
- Score digits are proportional in Montserrat, so a counting score shifts slightly sideways.

## "SuspendError: Suspending function called outside of a promising() context" on first tap (iOS 26 Safari)

- Unity 6.7's web runtime uses JS Promise Integration when the browser has it; touch handlers call into the
  game outside the promising entry point, which Safari rejects (Chrome logs it too). The page hides
  WebAssembly.promising/Suspending before the runtime loads, so Unity uses its own fallback. Checked in
  Chrome on the live build: 12 errors without, 0 with, taps work.

## Levels (Countryside, City, Downhill)

- Play opens a level select; each level has its own course style (`CourseStyle`), fixed start-to-finish
  seed (`Levels.cs`), scenery, light and records (countryside keeps the original record fields).
- Downhill: the road has a height profile (`TrackPath.Elevation`, always downhill, ~7% average, 208 m
  over the 3 km course); gravity along the slope acts on the car (`DriveSession.slopeGravity` 0.85). The
  physics stays 2D; the car, skid marks, smoke, start/finish lines, rails and scenery follow the height.
- Bot check (CoreTests): every start-to-finish course is finished without a reset.
- Road materials are now cached per level and chunk meshes are freed (each run used to make new
  textures and leak its meshes).
- Menu background stays on the countryside, on its own road (see "Menu car").

## Car Park level and car-side HUD (Drifto recordings)

- Car Park: an original multi-storey car park with no road: one bare concrete deck, an 11 m aisle between
  rows of concrete pillars (hazard bands), parking bays with white lines, a low concrete barrier at the
  back of the bays (the run ends there), painted arrows, a ceiling with light
  strips, dark indoor light. Right-angle turns round the row ends, U-turns into the next aisle, chicanes.
- Pillars (`Core/Track/PillarField.cs`; one every 22 m per side, sides staggered, 2.4 m off the lane) are one list for both drawing and the crash check: hitting one
  ends an endless run ("HIT A PILLAR") or resets the car in start to finish. The inside of tight turns has
  no pillars (open row ends).
- HUD: speed (left) and score with multiplier (right) are drawn beside the car and move with it; the top
  shows only the best score; the current drift's points stay under it.

## Menu car (24 Dec 2026)

- The car behind the menu and in the garage used to be driven by the planning bot on a random course. It
  corrected its steering all the time: about 100 reversals and 30 ups and downs of the drift angle per 10 s.
- Now `Core/Driving/ShowDriver.cs` works out the drift angle each bend needs and holds it, on
  `Core/Track/ShowRoad.cs`: an endless road of linked bends, drawn from an ideal drift of the reference car.
  Same handling and controls as in the game (steering only, full throttle). About 2 reversals per 10 s; the
  held angle varies by about 2 degrees. `CoreTests` ("menu drive") check this with three kinds of car.
- `ShowDriver` only suits flowing roads. The run-out after a finish and the overlay's Bot still use `SteerBot`.
