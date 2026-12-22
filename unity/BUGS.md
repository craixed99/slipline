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
- No endless procedural generator yet (test course only), no scoring, no audio, no game UI, no save system
  (only the chosen car and paint are remembered).
- Road-edge failure is a respawn in the test scene. Walls and rules come in Stage 5.
- No iOS signing or TestFlight pipeline (Stage 8; needs an Apple Developer account).
