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

- Main menu (with the chosen car driving behind it), garage (car, paint, stats, unlocks), settings,
  records (top 10 per mode), pause and results screens. Built from code in `Runtime/UI`.
- Endless and start-to-finish modes (`ProceduralCourse`, `DriftRun`), drift scoring with multiplier and
  chains (`DriftScorer`, ported from the web game), handbrake button. Rules and generator are covered by
  `CoreTests`.
- Unverified on a real iPhone: multi-touch (steer with one thumb while holding the handbrake with the
  other), safe-area insets, and the pause-on-background behaviour.

## Graphics upgrade (22 Dec 2026)

- **Car models are the web game's six parametric cars, exported as glTF** (`npm run export-cars`, about
  35k triangles each) and imported by glTFast. They are original designs, not licensed manufacturer models.
  At load time every glTF material is converted to URP Lit (`MaterialLibrary.FromGltf`): glTFast's own
  shaders drew nothing in the first web build. Not converted: clear-coat (URP Lit has none), so paint
  reflections are a single smooth layer.
- **Rim styles and rim finishes from the web garage are not in Unity yet.** Each model carries its default
  rim. Paint colours work (dev HUD: Paint).
- **No custom shaders:** the car glass is opaque dark glass; no interior is modelled.
- **Smoke and skid marks use URP Particles/Unlit** (transparent, vertex-coloured) from Resources materials.
  Unverified on a phone.
- **Post-processing and HDR on WebGL** are capped to ~1700 px render height for phones. Real-device FPS is
  unmeasured.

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

## Open: physics and feel

- **The slider test bot can't take the R24 hairpin from about 100 km/h.** The full-lock bots can. Trace: the
  analog bot only half-commits (steer 0.3, angle limit 22°), and a half slide scrubs only 99 → 90 km/h. Two
  attempts to teach the bot to commit earlier made it worse and were reverted. Undecided until a human plays
  it: is the car too reluctant to scrub speed, or is the bot simply weak? Reported as KNOWN in CoreTests,
  not as a failure.
- **The slide starts between 30% and 40% slider.** Below that the car grips, and the drift begins at about 22°
  rather than growing from 0°. The breakaway point may need softening after hands-on testing.
- **Releasing the thumb centres the steering.** Whether the reference does this is unknown (checklist item 2
  in docs/drifto-reference.md).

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
  turbo whistle and blow-off). Kestrel S/C turbo straight six, Osprey Touring twin-turbo V8, Osprey
  Fastback twin-turbo V6, Kaze S turbo four with a big blow-off, Raijin GT race V6.
- `CarSoundModel`: 5-speed gearbox in each car's rev range, squeal from slip angle and handbrake, gravel off
  the tarmac, road and wind with speed.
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

## Drift speed (tuned after playtest feedback: "decelerates too much while drifting")

- Measured with `dotnet run -- --drift-study` in CoreTests. Before: a held full-lock slide went 54 -> 22 km/h
  in 3.5 s, 98 -> 47 km/h; a 60% steer drift 98 -> 80.
- Now: `slideScrub` 6 with `scrubCurve` 6 (balanced drifts up to ~35° barely scrub; only full lock near the
  angle limit brakes hard) and `slideDriveAssist` 0.6 (throttle pushes along the path while sliding).
  60% steer drift 98 -> 88 km/h (and gains speed from 54); full lock 98 -> 51, so a deep drift still slows
  you for a hairpin.
- Bots now pull the handbrake while turning into corners that are too fast; the sprint bot finishes with no
  resets. The slider bot's R24 hairpin miss is unchanged (known, see above).
- Needs a playtest on the phone: whether full-lock drifts still feel too slow.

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
- Bot check (CoreTests): all three start-to-finish courses reach the finish; downhill needs 3 resets on
  its 8 hairpins (hard level). Not yet checked by a person.
- Road materials are now cached per level and chunk meshes are freed (each run used to make new
  textures and leak its meshes).
- Menu background stays on the countryside.

## Car Park level and car-side HUD (Drifto recordings)

- Car Park: an original multi-storey car park with no road: one bare concrete deck, an 11 m aisle between
  rows of concrete pillars (hazard bands), parking bays with white lines, a low concrete barrier at the
  back of the bays (the run ends there), painted arrows, a ceiling with light
  strips, dark indoor light. Right-angle turns round the row ends, U-turns into the next aisle, chicanes.
- Pillars (`Core/Track/PillarField.cs`; one every 22 m per side, sides staggered, 2.4 m off the lane) are one list for both drawing and the crash check: hitting one
  ends an endless run ("HIT A PILLAR") or resets the car in start to finish. The inside of tight turns has
  no pillars (open row ends). Bot check: finishes the 3 km course with 8 resets.
- HUD: speed (left) and score with multiplier (right) are drawn beside the car and move with it; the top
  shows only the best score; the current drift's points stay under it.
