# Bugs, risks and unfinished work (Unity rebuild)

Updated with every milestone. Newest first within each section.

## Open: needs verification

- **Headless Personal licence activation is untested.** The `unity-webgl` job activates with the
  `UNITY_EMAIL`/`UNITY_PASSWORD` secrets through unity-cli. Two-factor sign-in may block it; the fallback is a
  one-time `Unity_lic.ulf` from Unity Hub in a Codespace, stored as `UNITY_LICENSE` (docs/unity-plan.md).

- **The Unity project has never been opened by Unity.** The runtime scripts compile against Unity's
  2021.3 reference API (the only one on NuGet), with one expected gap: `Resolution.refreshRateRatio`, which
  exists from 2022.2. The editor scripts (`ProjectSetup`, `BuildScript`) have not been compiled at all.
  Verified by: the first cloud Unity build (unity-webgl job).
- **The URP package version in `Packages/manifest.json` (17.7.0) is a best guess.** URP is a core package
  locked to the editor version and is not on the public registry. Unity should correct it to the bundled
  version on first open. If package resolution fails, set the version Unity reports.
- **`UniversalRenderPipelineAsset.Create(rendererData)` in ProjectSetup** relies on URP filling in default
  resources (post-processing data) for a renderer created in code. If the first build renders pink or warns
  about missing resources, create the URP asset from Unity's menu once and commit it instead.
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

- **Placeholder car:** box body, cylinder wheels. Correct dimensions, wheel positions, steering and suspension
  motion. Stage 6 replaces it with the detailed model.
- No endless procedural generator yet (test course only), no scoring, no audio, no smoke or skid marks, no
  game UI, no save system.
- Road-edge failure is a respawn in the test scene. Walls and rules come in Stage 5.
- No iOS signing or TestFlight pipeline (Stage 8; needs an Apple Developer account).
