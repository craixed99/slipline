# Slipline — endless portrait drifting for iPhone

A complete, playable portrait drifting game: hold left/right to throw the car
sideways down an endless winding mountain road, chain drifts for multipliers,
hug the edges for bonus points, and don't leave the tarmac.

- **Engine:** TypeScript + Three.js (only runtime dependency), built with Vite.
- **iOS:** wrapped as a native app with Capacitor 7 (Swift Package Manager, no CocoaPods).
- **Assets:** none. Cars, road, scenery, textures, icon and all audio are generated procedurally.

> **Unity rebuild in progress.** See [docs/drifto-reference.md](docs/drifto-reference.md) (research),
> [docs/unity-plan.md](docs/unity-plan.md) (architecture, migration, build pipeline) and
> [unity/BUGS.md](unity/BUGS.md). The Unity project lives in `unity/`. Its physics core is tested with
> `dotnet run -c Release --project unity/CoreTests`. This Three.js version stays live until the Unity one
> reaches parity.
>
> App icon: `branding/slipline-icon-source.png` (square crops in `branding/`, `public/`, the iOS asset
> catalog and `unity/Assets/Slipline/Branding/`).

## Develop from an iPhone (no computer needed)

All development runs in Claude Code cloud sessions; your phone is only the screen and the controller.

1. **Change the game:** open a Claude Code session on this repository from the Claude app and describe the change.
   Claude edits the code, runs `npm test` (physics bots and track checks), `npm run typecheck` and a headless
   iPhone-sized browser run, then commits and pushes to `main`.
2. **Play the latest build:** every push to `main` runs `.github/workflows/deploy.yml`, which runs the tests,
   builds, and deploys `dist/` to GitHub Pages. The address stays the same: `https://<owner>.github.io/slipline/`.
   Add it to your Home Screen in Safari (Share → Add to Home Screen) to get a full-screen, portrait app icon.
3. **Check which build you are on:** the developer overlay prints the commit hash and build time.

### Developer overlay

Turn it on in **Settings → Developer overlay**, or open the game with `#debug` on the end of the URL
(the <kbd>`</kbd> key toggles it on a keyboard).

- **Stats:** FPS and worst frame time, draw calls and triangles, speed, drift and slip angles, yaw rate, steering,
  tire sliding, g-forces, inputs, surface and track position.
- **Tune:** sliders for the current car's grip, oversteer, drift and steering values. Changes apply instantly,
  are saved on the phone per car, and **Copy JSON** gives you the overrides to paste into a chat so they can be
  written into `src/cars/cars.ts`. **Reset car** goes back to the shipped values.
- **Bot drive:** the autopilot drives the run, so you can watch the physics and telemetry hands-free.

Note: Vite's live reload (`npm run dev`) only reaches a browser that can see the dev server, so it works when
you run the project on a computer. From a phone, the deployed build updates about a minute after each push.

## Run

```bash
npm install
npm run dev        # http://localhost:5173 — use browser devtools in an iPhone portrait viewport
npm test           # track-geometry validation + physics measurements (headless)
npm run build      # typecheck + production bundle in dist/
```

Desktop controls: `←/→` or `A/D` steer, `Space` handbrake, `Esc` pause, `Enter` start.

## Build for iPhone (on a Mac with Xcode 15+)

```bash
npm install
npm run ios        # build web bundle -> cap sync ios -> opens Xcode
```

In Xcode: pick your Team under *Signing & Capabilities*, choose a device, Run.
Already configured: portrait-only, iPhone-only, full screen, hidden status bar,
no WebView scrolling/bounce, original app icon and launch screen.
Bundle id: `com.slipline.drift` (change in `capacitor.config.json` + Xcode).

## Controls (touch)

| Input | Action |
|---|---|
| Hold left half | steer left |
| Hold right half | steer right |
| Hold both halves, or the DRIFT button | handbrake (optional button, toggle in Settings) |

Throttle is automatic, so the game is fully one-handed.

## Architecture

```
src/
  physics/CarPhysics.ts   custom vehicle dynamics (pure, no rendering deps)
  cars/cars.ts            6 cars: physics tuning + visual design parameters
  world/Track.ts          endless procedural road (pure math)
  game/Game.ts            fixed-step loop, camera, collisions, states
  game/Scoring.ts         drift scoring / multiplier / chain logic
  game/AutoPilot.ts       touch-style AI driver (menu attract mode + tests)
  render/car/*            parametric car body, wheels, PBR materials, decal textures
  render/TrackRenderer.ts streamed road chunks, rails, biome scenery, cones
  render/Effects.ts       skid marks, smoke/dirt/sparks particles, speed lines
  render/Theme.ts         4 biomes blended by distance
  audio/AudioEngine.ts    synthesized engine, gearbox, tyre screech, UI sounds
  input/Input.ts          multi-touch zones + keyboard
  ui/                     DOM menus/HUD (safe-area aware), CSS
tests/                    headless physics + track tests
tools/                    showroom renderer (visual QA), icon generator
```

### Driving physics

A bicycle model integrated at a fixed **120 Hz** with render interpolation:

- Nonlinear tyre curve (linear → peak → lower sliding grip). The falloff makes
  the rear break loose and *stay* loose until the angle comes back.
- Friction circle on the driven axle(s), so throttle eats lateral grip (power oversteer).
  AWD cars split drive to the front, which pulls them straight and stabilises them.
- Longitudinal weight transfer, speed-sensitive steering lock, finite steering rack speed.
- Caster/counter-steer assist: the front wheels self-align to the direction of travel,
  so input acts *relative to the slide*. Release recovers, hold settles, and the
  opposite direction counter-steers.
- Drift stabiliser and drift-angle damping: a held slide settles at ~40° instead of
  see-sawing or spinning.
- Sliding scrubs speed in proportion to the slip angle, so drifting is the brake
  and corners at speed need commitment.

Tuning was done with `tests/physics.test.ts`, which measures acceleration, step-steer
response, release and counter-steer recovery, and has touch-style bots drive 3-minute
runs on generated roads. Measured on the starter car: a tap gives a small slide
(5–15°), a held direction settles at ~40°, release recovers in ~1.5 s and
counter-steer in ~0.4 s, with no spontaneous spins.

### Scoring

Points accrue while sliding ≥13° on the road: angle × speed × consistency
(steady angle beats wobbling) × edge proximity (up to ×2 within 1.4 m of the
edge or rail) × duration. The pot banks 0.75 s after a drift ends, times the
multiplier. The multiplier grows every 1.6 s of drifting (faster when close to
the edge), up to ×10, and survives 2.2 s between drifts. Rails, cones, grass and
spins throw away the pending pot and reset the chain. Leaving the road ends the run.

### Cars

The Unity game's garage holds a single, hand-built car (`tools/build-car`). The web game has six:

Original designs that evoke real categories (no brand names, logos or
copied trade dress). Each uses real-world dimensions (length, width, height,
wheelbase, overhangs, wheel size) and matching mass; the physics axle positions
come from the model's wheelbase.

| Car | Category | Drive | Unlock (best score) |
|---|---|---|---|
| Kestrel S | German sports sedan | RWD | — |
| Kestrel C | German performance coupe | RWD | 12,000 |
| Osprey Touring | German super wagon | AWD | 25,000 |
| Osprey Fastback | German fastback coupe | AWD | 40,000 |
| Kaze S | Japanese drift coupe | RWD | 60,000 |
| Raijin GT | Japanese supercar | AWD | 90,000 |

Each car has 6 paints (PBR clear-coat), 4 rim designs and 5 rim finishes.
The front wheels show the real steering angle, all wheels spin with road speed,
and the body rolls and pitches on a spring-damper.

**Adding a car to the Unity game:** put the model into `unity/Assets/Slipline/Resources/Slipline/Cars/<id>.glb` (how its parts
have to be named: `tools/build-car/README.md`), add an entry to `HANDMADE` in `src/cars/cars.ts` and run
`node tools/export-cars/run.mjs`, which writes the game's car catalogue.

**Adding a car to the web game:** add a `makeCar(...)` entry in `src/cars/cars.ts` (metadata +
`CarDesign` + tuning), then check it with
`npx vite` → `/tools/showroom.html?car=<id>&view=0..7`.

### Performance

~90 draw calls and ~60k triangles in gameplay. No per-frame allocations in hot
paths. Road and scenery stream in 40 m chunks and are disposed behind the car.
The *High graphics* toggle controls shadows and the pixel-ratio cap (2.0 vs 1.4).
The production bundle is ~170 KB gzipped.
