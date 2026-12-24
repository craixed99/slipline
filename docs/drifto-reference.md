# Reference study: Drifto

Research date: 21 December 2026. Purpose: document what is actually known about how Drifto plays, so the Unity
rebuild can aim for the same *kind* of driving experience with original code, art, cars, tracks and name.

## How this was researched, and its limits

- **Which game:** the link supplied was a Roblox search page. The game named Drifto that matches the brief is
  **"Drifto: Infinite Drifting"** (iOS / Android, developer Jonathon "Johnny" Howe, company Unlucky Duck) and
  **"Drifto: Infinite Touge"** on Steam (released 18 June 2024). No Roblox game called Drifto turned up in search.
  If you meant a different game, tell me and this document will be redone.
- **What I could read:** the App Store listing and its reviews and version notes, the Google Play listing with
  reviews **and the developer's own replies**, and the Steam store data.
- **What I could NOT do:** play the game, or watch gameplay video. This cloud environment cannot run iOS apps,
  and I cannot view video. **Nothing below comes from hands-on play.** TouchArcade blocked automated access.
- **Labels used below:**
  - **[S] Stated:** said by the developer or the store listing.
  - **[R] Reported:** said by players in reviews; reliable when several agree, but may describe an older version.
  - **[I] Inferred:** my estimate from the above plus genre knowledge. Must be checked by playing.
  - **[?] Unknown:** not found anywhere; needs hands-on observation (see the checklist at the end).

The game has changed a lot over time (reviews complain about handling and scoring changes after updates), so
reported behaviour may describe old versions.

## Controls

| Question | Finding | Label |
|---|---|---|
| Available controls | One finger: "Throw a huge range of cars down … infinitely long roads with the tip of a single finger." | [S] App Store |
| Steering input type | A horizontal **slider**. Players describe "just having to swipe". | [R] several reviews |
| Analog or digital | Analog: the slider position sets the steering amount. Not tap or hold-left/hold-right. | [I] from "slider"; the exact mapping is [?] |
| Slider placement | Setting "dynamic slider": the slider appears wherever the thumb touches, instead of a fixed centred slider. One player asked for a "(partially) fixed control slider" instead of it appearing under the finger, and the developer agreed to add one. So both modes have existed. | [R] + developer reply |
| Other control settings | Steering sensitivity, control scheme and invert options. | [R] Softonic summary, unverified |
| Acceleration | Automatic. There is no throttle control. | [I] strong: single-finger control plus the brake findings below |
| Brake / handbrake | **None.** Players ask for a handbrake because "you can never slow down or anticipate an upcoming turn"; another says "No brakes make it so that the faster cars feel worse to handle", and the developer agreed. | [R] + developer reply |
| How a drift starts | Steering at speed: the rear steps out from steering alone, with no handbrake or brake. | [I] follows from no brake or handbrake |
| Counter-steer | Moving the slider the other way during a slide. Whether the game adds any automatic counter-steer help is unknown. | [I] / [?] |
| Releasing the finger | Unknown: does steering return to centre, or hold its last value? The request for a fixed slider "whenever I accidentally take my finger off" suggests lifting the finger changes steering. | [?] |
| Gamepad (Steam) | "Full controller support", "Gamepad Recommended". | [S] Steam |

## Driving behaviour

| Topic | Finding | Label |
|---|---|---|
| Drive feel | "fluid", "drift physics" praised; some find it "a bit too floaty"; "the depth is mastering … when to let the back end slide and when to grip up". | [R] |
| Regaining grip | "when you line up wheels after a drift car stops skidding right away and gains speed too fast". So grip comes back quickly once the car is straight, and speed lost while drifting comes back fast. | [R] older version |
| Speed and difficulty | Fast cars are hard: "when you buy a really fast car you feel that you'll never control it". With no brake, top speed is the main difficulty setting for each car. | [R] |
| Difficulty progression | **Grip drop-off as score rises**, confirmed by the developer: "I'm not keen on showing the grip dropoff … I want to remove it. I've been toying with other ways of increasing the difficulty." Players said that past about 10k score on one stage it becomes almost impossible not to crash. | [S] developer |
| Grip vs frame rate | An update note: "Fixed grip being framerate dependent". So the physics should run on a fixed timestep. | [S] version notes |
| Car differences | Cars differ in acceleration, handling and top speed ("a lot of acceleration but poor handling and top speed"). There are rally cars, kei cars, joke cars (bus, burger cart). | [S] developer + version notes |
| Elevation and jumps | Tracks have jumps ("Dock truck jump section", "Cars no longer phase through the ground after a big jump"). | [S] version notes |

## Roads

| Topic | Finding | Label |
|---|---|---|
| Structure | Infinite, procedurally assembled roads ("Improved infinite road generation", "Fixed right turns never spawning"). The road is built from pieces, and the developer rebuilt the generator at least once. | [S] version notes |
| Stages | Touge (mountain), Wangan (highway: long straights, sharp turns), Dock, Rally, Raceway, Indusso, Tokyo, Carpark, Canyon, vaporwave. Each stage has its own feel. | [S]/[R] |
| Obstacles | "no rng obstacles that ruin your runs". Hazards are part of the stage, not random traffic. | [R] |
| Edges | A player asked for "guard rails", so at least some stages have none. A wrong-way indicator exists. | [R] / [S] |
| Width | Unknown. | [?] |

## Camera

| Topic | Finding | Label |
|---|---|---|
| Orientation | Portrait only. A reviewer asked for landscape as an option. | [R] |
| Presets | Close, Regular and Far. A player found Close best on the highway stage and Regular on the mountain stage. The App Store text has also mentioned other modes, including first person. | [R] / [S] |
| Framing complaint | "it's almost impossible to see the upcoming turn if your car is already turning and you can never get the camera to correctly follow the car". **Our camera should look ahead along the road, not just follow the car's nose.** | [R] |
| Height, angle, FOV, smoothing | Unknown. | [?] |

## Scoring and failure

| Topic | Finding | Label |
|---|---|---|
| Score inputs | Developer (2023): "The score is currently effected by drift angle and speed. There's also a hidden multiplier that gets built up while drifting." | [S] developer |
| Multiplier range | One version reached ×9; after an update players "can barely get past ×3". The tuning has changed over time. | [R] |
| Planned bonuses | The developer planned extra points for 360s, reverse entries, air time and gutter use. Unknown whether they shipped. | [S] plan |
| Exploit to avoid | "very easy to just swing side to side … racking up points". Small fishtailing should not score well. | [R] |
| Failure | A run ends on hitting a wall or obstacle ("start over after hitting a wall"; "bus instant death" bug). Later versions have a revive ("Fixed UI not showing after revive"). | [R] / [S] |
| Minimal UI option | A "minimalist game UI" shows only the score. | [R] |
| Economy | Coins per run and buying cars and stages; a rewarded ad doubles coins. No forced ads. | [R] |

## What this changes in our design

1. **Steering control:** our current game steers with **left/right screen halves**. That was an assumption, and it
   is not how Drifto works. The Unity version uses an **analog horizontal slider**: one thumb, dynamic by default
   (it centres where you touch), with a fixed option. Keyboard and gamepad map to the same analog value.
2. **No brake or handbrake in the main mode:** our drift button becomes an optional assist that is off by default.
   Throttle stays automatic.
3. **Difficulty comes from speed and grip, not narrowing roads:** each car's top speed and grip set its
   difficulty. A gentle grip drop-off over a run is the documented approach, and the developer disliked it, so it
   will be a tunable curve that can be switched off.
4. **Camera:** close, regular and far presets, plus **road look-ahead**, which fixes the camera complaint above.
5. **Scoring:** angle and speed, a multiplier that builds while drifting, and a minimum angle and duration so
   fishtailing doesn't pay. Reverse entries and similar bonuses can come later.
6. **Physics:** fixed timestep, independent of frame rate. Quick grip recovery when the car straightens, but
   speed should not jump back unrealistically.

## Hands-on checklist (please play Drifto for 10 minutes and answer)

Drifto is free on the App Store, so you can play it on your iPhone. These answers replace the [?] entries above.

1. Put your thumb down and slide it slowly sideways. Does steering scale with distance (analog), or snap fully to
   one side? Roughly how far (in thumb widths) is full lock?
2. Lift your finger mid-corner. Does the car straighten, or keep its last steering?
3. In Settings, list every control and camera option exactly as named.
4. On a straight, does the car speed up forever, or reach a fixed top speed? Roughly how many seconds to full
   speed?
5. Hold a small steering input at speed. Does the rear slide out on its own, or does it need a big, sudden input?
6. Mid-drift, move your thumb the other way. Does the car snap straight, or swing gently into the other
   direction?
7. Which kills the run: touching the road edge, leaving the road onto grass, or only hitting walls/objects?
8. What triggers the multiplier, what resets it, and what is the highest you've seen?
9. Screenshot gameplay on two stages (Touge and Wangan, if you have them). They help me match camera height,
   angle and how much road is visible. I'll only use them for proportions, never to copy art.

## Sources

- App Store listing, reviews and version history: <https://apps.apple.com/us/app/id1643464834>
- Google Play listing, reviews and developer replies: <https://play.google.com/store/apps/details?id=com.UnluckyDuck.Drifto>
- Steam store data, "Drifto: Infinite Touge": <https://store.steampowered.com/app/2949020/>
- Softonic summary (secondary): <https://drifto.en.softonic.com/iphone>

## Measured from a gameplay recording (22 Dec 2026)

Source: a 22-second iPhone screen recording of Drifto supplied by the project owner (588×1280, 60 fps),
read frame by frame at 2–4 frames per second using the speedometer Drifto shows next to the car. These
are **observed** values from one run of one car; angles are estimated by eye from the frames, ±5°.

| | Drifto (recording) | Slipline (Kestrel S, same test in CoreTests `--drifto-compare`) |
|---|---|---|
| Speed from 40 km/h, straight | 50 / 60 / 68 / 76 km/h at 0.5 / 1 / 1.5 / 2 s | 50 / 58 / 66 / 72 km/h |
| Top speed | ~100 km/h (plateau 99–101) | 106 km/h, still creeping up (112 parameter) |
| Drift entry | rear visibly out ~0.25–0.5 s after the steer | 8° at 0.5 s, 20° at 0.75 s |
| Held drift angle | ~25–35° | 25° (half steer), 33° (¾), 42° (full) |
| Speed in a long drift | rises ~4 km/h in the first second (80→85), then falls ~3.5 km/h per s (85→76.5 over 2.5 s) | ¾ steer: 82→69 over 3 s (−4.3 km/h/s); half steer: −0.7 km/h/s |
| Control | a horizontal slider near the bottom (about 80% down): a white dot follows the finger, a dark dot marks the centre | same idea (Slipline's slider) |
| Camera | low chase camera, about 20° down to the car, horizon about 28% from the top; follows the direction of travel, so the car's body is seen turned 25–35° in a drift; no roll (corrected after the second recording) | was high and steep, with a small roll in drifts |
| Car on screen | about 25% of the screen width (35–40% in the tightest frames), centred, about 57% down | about 15% of the screen width |
| Road | two lanes with a yellow centre line and white edge lines, guardrails, grass verge; **about 2.5–3.5 car widths wide (≈ 6–7 m)** | 13 m wide (about 7 car widths) |
| Scoring | points count up live during a drift (small numbers: 235 in a 22 s run); multiplier ×1 → ×2 at ~5.5 s → ×3 at ~17 s | drift "pot" banks when the drift ends |
| Run end | at 20 s, after the car ran wide at the edge; offers "Continue run?" (ad) | run ends when leaving the road |

Conclusions: Slipline's drift physics is already in Drifto's range (entry time, angle, speed loss). The large
differences are presentation and difficulty: Drifto's camera is about twice as close (car twice as big on
screen) and its road is about half as wide. Small physics differences: Drifto accelerates slightly harder
from 40–76 km/h and tops out at ~100 km/h.

### Applied to Slipline (22 Dec 2026)

- Camera: Regular preset 7.6 m up, 6.2 m back, car centred ~60% down the screen; no roll; follows the
  direction of travel more (road bias 0.55 → 0.3).
- Road: 13 m → 7.4 m wide on every level.
- Handling: every car's drive force ×1.18 and top speed ×0.92 (`VehicleParams.WithGameTune`):
  40→75 km/h in 2 s, top ~100 km/h.
- Scoring: points count into the total live while drifting; losing control keeps the points and resets
  the multiplier; the multiplier rises slowly (x2 after 4 s of drift, x3 after 12 s, x4 after 24 s).

### Second recording (22 Dec 2026, 28 s, a multi-storey car park level)

- Same car, same HUD. Speed and score are drawn next to the car (speed on its left, score and multiplier on
  its right) and move with it.
- Camera measured on straight frames of both recordings: horizon about 28% from the top, car about 25% of
  the screen width, 57% down. That is a low camera (about 20° down to the car), not the steep one first
  estimated; Slipline's camera was changed to match (Regular: 4.7 m up, 12.1 m back, 65° FOV).
- Multiplier: x2 at about 5.5 s, x3 at about 12 s of mostly continuous drifting; it fell back one step
  (x3 → x2) during a stretch of grip driving and climbed again, rather than resetting to x1.
- Speeds while drifting stay between 70 and 100 km/h; the run ended at 26 s on hitting a pillar (score 525).
- The level is an open car park with pillars and painted arrows instead of a road with edges.

### Momentum (owner's observation, 22 Dec 2026)

The project owner reports that in Drifto the car keeps accelerating the longer you don't drift. Slipline now
builds a top-speed bonus while the car grips (+2% of top speed per second, up to +50%: about 100 km/h
normally, up to ~150 km/h after a long run without drifting); drifting or the handbrake takes it away
(−25% per second). Parameters: `gripSpeedGain`, `maxSpeedBoost`, `driftSpeedLoss` in VehicleParams.
The rate and the cap are estimates; Drifto's own values are unknown.

### Drift line (owner feedback, 23 Dec 2026)

"Sliding off the track" in drifts: a held drift ran too wide for the narrow roads (radius 40 m at ¾ steer,
75 km/h). Added `driftCarve` (0.7/s): while sliding (from about 9° of drift angle), the whole car turns
further into the corner in proportion to the drift angle, keeping drift angle and speed. A held ¾-steer
drift now holds a 23 m line at 75 km/h (half steer 28 m, full steer 16 m). Tunable live in the Tune panel.

### Camera in drifts (both recordings, frame by frame, 23 Dec 2026)

- During a held drift the smoke and skid trails run straight down the screen and the car's body is seen
  turned 20–35°: the camera faces the direction of travel, not the nose and not the road ahead.
- On drift entry the trails lean 25–30° for a moment, then straighten: the camera turns after the car with
  a short lag (estimate 0.2–0.4 s).
- No roll; the horizon stays level. The car stays roughly centred left-right, drifting a little toward the
  inside of the turn.
- Slipline: road bias 0 (was 0.3), yaw smoothing 4/s (time constant 0.25 s), speed FOV +3° (was +6°), no
  roll. The lag is estimated from 5–10 fps frames.

### Drift start and depth (owner feedback, 24 Dec 2026)

"Leans way too much into the drift, initiates the drift way too early." Changes (`VehicleParams.WithGameTune`):
rear grip +0.1 (drift now starts at 50% steering instead of 40%, after ~0.85 s instead of ~0.6 s at
80 km/h), drift angle cap ×0.8 (now about 22–36°, Drifto 25–35°), drift carve 1.0 to keep the tight line
(¾ steer: 22 m at 78 km/h). Body lean (visual roll) cut from 3.2° to 1.2° per g, max 3°.
