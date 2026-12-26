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
  records (top 10), pause and results screens. Built from code in `Runtime/UI`.
- A run goes on lap after lap until a crash (`DriftRun`). There was a second mode, one lap from start to finish against the
  clock; it was removed at the owner's request on 26 Dec 2026 and is in the history up to `c63080d`.
- Drift scoring with multiplier and chains (`DriftScorer`, ported from the web game). Rules and generator are covered by `CoreTests`.
- Unverified on a real iPhone: the pause-on-background behaviour.

## Graphics upgrade (22 Dec 2026)

- **The garage holds one car, the Audi A4 B5** (owner's request, 25 Dec 2026). The six parametric cars of the web
  game were in it before; to bring one back, add it to `GARAGE` in `tools/export-cars/export.ts` and run
  `npm run export-cars`. Models are glTF, imported by glTFast. At load time every glTF material is converted to the car's own shader (`MaterialLibrary.FromGltf`,
  see "Car material"): glTFast's own shaders drew nothing in the first web build.
- **Rim styles and rim finishes from the web garage are not in Unity yet.** The model has one rim. Paint colours
  work (dev HUD: Paint).
- **Smoke and skid marks use URP Particles/Unlit** (transparent, vertex-coloured) from Resources materials.
  Unverified on a phone.
- The picture is drawn at most about 1700 px high on phones and enlarged from there. Real-device FPS is unmeasured.

## Audi A4 B5, id `osprey-95` (25 Dec 2026)

- **Own model, built by scripts** (`tools/build-car`, about 106k triangles): a nineties sports sedan with the proportions
  and lines of a real German sedan of that time, measured from photographs and published dimensions. The photographs are not
  in the repository.
- **Name and badge.** The garage calls it by its real name, and the maker's rings are on the grille, the boot lid and the wheel
  caps, both at the owner's request (private project). They are trademarks: before a public release or a store entry set `BADGES = False`
  in `tools/build-car/kit.py`, build the car again and rename it in `src/cars/cars.ts`.
- **Rear window (26 Dec 2026).** Its edges used to follow the bulge of the body and looked bent from behind (up to 10 cm off a
  straight line). It is now a pane of its own with straight edges, as on the real car (within 3 cm).
- Heavier than the web game's cars (35k triangles). It is drawn as 18 parts instead of 45 since 26 Dec 2026, and its four
  pictures are compressed files of their own (they took 30 MB of the build inside the model, half of everything). Unmeasured
  on a phone.
- The rim, exhaust and lowered ride height are this car's own; the cabin is simplified (no instruments).

## Sound of the Audi (26 Dec 2026)

- **The engine, its pops and bangs are real recordings now** (a tuned RS4 with a V6 biturbo; sources and licences in
  `tools/build-sound/README.md`), played as loops at 15 speeds that stay in step with each other. So is the
  hiss and whistle of the blow-off valve (an HKS valve on another car; the air below 1.5 kHz is added, the car covers it there).
  The turbo's whistle and flutter are still made from noise: no free recording was found that has them without an engine on top.
- The driving is unchanged. The game holds the throttle open all the time, so the sound lifts where a driver would: flicking the
  car into a slide, swinging it over, catching it (`CarSoundModel`).
- Judged by measurements only (loudness, tone, timing against the RS4 recording), never by ear, and not on a phone.
- The car no longer runs through the compressor it shared with music and effects, where each bang would have pushed the music down.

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
  player, and must finish the lap.
- Not yet judged by a person: the spin guard beyond 57° of drift, how the other five cars feel, and whether the
  corners suit a player as well as they suit the bot.
- Lifting the thumb centres the steering. Whether Drifto does this is unknown.

## Unfinished by design (later stages)

- **Placeholder car (fallback only now):** box body, cylinder wheels; used only if a car model fails to load.
- **UI uses uGUI's legacy Text** with the built-in font: crisp enough on phones, but no custom typeface.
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
- Music (`SynthMusic.cs`): one original loop for the main menu and its screens, 8 bars in A minor (Am F C G) at 92 BPM with pads,
  bass and an echoing arpeggio, sequenced and synthesised in code at 22 kHz. None from the start of a run until the player is back
  in the menu (owner's wish, 26 Dec 2026).
- Menu buttons click (confirm for Play/Retry/Resume/Select, a lower note for Back/Menu).
- Settings: Music and Sound, each Off / Quiet / Full.
- Walls and kerbs: a thud, and a scraping loop as long as the car rubs along a wall.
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

## The town map (26 Dec 2026)

- A closed lap of 6.1 km through a real town, rebuilt from open map data and official survey data by `tools/build-town` (read its
  README for what is real and what is made up): 6,700 houses with their measured walls, heights and roofs, the colours of the roofs,
  the ground, and 6,800 trees where they really stand. Windows, doors and the colours of the walls are made up. It replaced the four generated levels at the owner's request; their code is in the history up to
  `ff5e317`.
- Records start afresh with this map; those of the earlier ones stay in the save file, unseen.
- **Walls stop the car.** Every metre of the lap knows the distance to the first wall, hedge, post or house on both sides
  (`roomL/R`, at most 6 m). Brushing along one costs speed and the current drift; hitting one hard (`DriveSession.CrashSpeed`) is a crash: the end of
  the run.
- Stretches used twice by the lap look different each time: 21 barriers open and close behind the player's back (`TownWorld.LookFrom`).
- The camera swings out less where a house or tree is in the way (`CameraArm`). It never goes into a house in the tests. Barriers and
  leaves dissolve where they stand between the camera and the car.
- The town is one file (15 MB) and one mesh per 128 m tile and layer. The tiles near the car are built first, the rest in the background over the next seconds.
- `CoreTests` drives six whole laps, two of them with a driver who reacts in 0.18 s.
- Trees beside the lap keep their crowns out of the camera's way (`yards.real_trees`): with the smallest change that is enough they
  step back, are slimmer, or stand above or below the camera. Without that it was turned aside for 31 % of a wild lap, now 23 %
  (22 % with the made-up trees before).
- **Open:** the owner reports less than 60 FPS on an iPhone 16 Pro Max (26 Dec 2026, no number yet). Not measured: memory, and how the
  walls feel in the hand.

## The map "Test" (26 Dec 2026)

- Play leads to the choice of map again: the town, or a plain, flat surface without a road, an edge or anything standing on it.
- There is nothing to crash into, so a run lasts until the player leaves through the pause menu. It is always free driving,
  whichever mode is chosen for the town, points only count for the display, and nothing is saved as a record.
- For the rules it is a road wider than anybody can drive (`TrackPath.Plane`). `CoreTests` drives on it for a quarter of an hour:
  the car moves exactly as it does without any map.
- The ground is one mesh that moves along with the car in steps of its pattern (`Runtime/Look/FlatGround.cs`,
  `Resources/Slipline/Test/Ground.shader`). The joints between the slabs are there to show speed and direction.

## Garage (26 Dec 2026)

- The car stands still in a dark photo studio (`Runtime/Showroom.cs`, `Shaders/Studio.hlsl`) and is turned with a finger. A drag
  across the screen is half a turn, a push runs out softly, pulling down shows the car from above, two fingers zoom to the place
  between them. How it turns is engine-free (`Core/Driving/Turntable.cs`) and covered by `CoreTests`, which also check that the
  whole car is in the picture from every side.
- The town is switched off meanwhile. The studio has lamps that only the paint reflects, a light and shadow of its own, and a floor
  with a faint mirror image (a second copy of the car, upside down: twice the triangles of the car, but nothing else is drawn).
- Black paint was 70 % metal and looked grey; it is lacquer now. Silver was 85 % metal and looked dark; it is 60 % now.

## Car material (26 Dec 2026)

- **White dots and jagged edges on chrome** (wheels, rings, exhaust tips, bumper edges), all over the game: Unity's Lit shader
  gives a thin curved part a highlight so narrow that it changes from pixel to pixel between lamp-white and black. The car has
  its own shader now (`Shaders/Car.hlsl`): the same light formulas, but highlights get wider where a surface turns quickly within
  a pixel, and nothing gets much brighter than white. It also gives the paint a clear coat and lights the mirror image in the
  garage like the car itself.
- It has no switches (keywords) of its own, so the material templates that kept Lit's variants in the build are gone, and with
  them the reason why nothing glowed (see "Nothing glowed in builds").
- **Tone mapping, colour grading and bloom never ran in any build.** A renderer made by a script has no post-process data
  (`UniversalRendererData.postProcessData`), and Unity then skips all of it without a message. All colours were judged on
  pictures from real builds, so they are right as they are; the settings that did nothing are removed. Switching such effects on
  would cost time per picture on the phone and would mean balancing all colours again.
- The garage's lamps fade out towards their edges: windows showed the old, evenly bright ones as flat grey plates.
- **A rim glowed under the car** in the floor's reflection, and the grille looked flat: only the paint knew where the car hides
  the light. Now all parts do (see `tools/build-car/README.md`), and the mirror image has no glaring spots.
- **The black pillars between the side windows looked light grey** when the garage's main light hit them: satin plastic shone as
  much as a smooth surface. The model now says how much of that shine each material has (red channel of its surface table).

## Shadows (26 Dec 2026)

- **Edges looked like stairs** since the first build: a render pipeline asset made by a script has soft shadows switched off
  (`m_SoftShadowsSupported`), and the lights' own setting is ignored then. `ProjectSetup` switches them on.
- The first of the two shadow pictures now covers only the 17 m round the car, and is larger in High graphics (4096).

## Browser check (26 Dec 2026)

- Every build is played by a real browser before it goes online (`tools/check-build.mjs`, job `browser-check`): it drives, opens the
  menus, turns the car in the garage, and fails on any error message, on a picture that does not change or on text that does not fit.
  The pictures are in the job's log; `node tools/check-build.mjs --from-log <log> <folder>` takes them out.
  The same check plays a game that is already online: `node tools/check-build.mjs <address> <folder> screens`.
- A build of another branch runs the same checks and more pictures, but is not published:
  `gh workflow run deploy.yml --ref <branch>`.
- It uses a computer's browser with software rendering: it says nothing about speed or about Safari.

## Menu car (24 Dec 2026)

- The car behind the menu used to be driven by the planning bot on a random course. It
  corrected its steering all the time: about 100 reversals and 30 ups and downs of the drift angle per 10 s.
- Now `Core/Driving/ShowDriver.cs` works out the drift angle each bend needs and holds it. Since the town map it shows seven
  scenes from the lap (`Core/Town/ShowReel.cs`), with a fade between them. Same handling and controls as in the game
  (steering only, full throttle). `CoreTests` check the scenes: bends held to within 4 degrees, at most 1.5 m from the middle.
- `ShowDriver` only suits flowing roads. The run-out after a finish and the overlay's Bot still use `SteerBot`.
