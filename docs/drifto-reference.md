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
- **What I could NOT do:** play the game. This cloud environment cannot run iOS apps, and TouchArcade blocked
  automated access. **Nothing below comes from hands-on play.**
- **Added 22–24 December:** four screen recordings of Drifto supplied by the project owner, measured frame by
  frame. Those results are in "Measured from recordings" at the end and take precedence over the tables. The
  game's code and files were not looked at, only what is visible on screen.
- **Labels used below:**
  - **[S] Stated:** said by the developer or the store listing.
  - **[R] Reported:** said by players in reviews; reliable when several agree, but may describe an older version.
  - **[I] Inferred:** my estimate from the above plus genre knowledge. Must be checked by playing.
  - **[M] Measured:** from the recordings.
  - **[?] Unknown:** not found anywhere; needs hands-on observation (see the checklist at the end).

The game has changed a lot over time (reviews complain about handling and scoring changes after updates), so
reported behaviour may describe old versions.

## Controls

| Question | Finding | Label |
|---|---|---|
| Available controls | One finger: "Throw a huge range of cars down … infinitely long roads with the tip of a single finger." | [S] App Store |
| Steering input type | A horizontal **slider**. Players describe "just having to swipe". | [R] several reviews |
| Analog or digital | Analog: the slider position sets how fast the car turns, in exact proportion (143°/s at full slider). | [M] |
| Slider placement | Setting "dynamic slider": the slider appears wherever the thumb touches, instead of a fixed centred slider. One player asked for a "(partially) fixed control slider" instead of it appearing under the finger, and the developer agreed to add one. So both modes have existed. | [R] + developer reply |
| Other control settings | Steering sensitivity, control scheme and invert options. | [R] Softonic summary, unverified |
| Acceleration | Automatic. There is no throttle control. | [I] strong: single-finger control plus the brake findings below |
| Brake / handbrake | **None.** Players ask for a handbrake because "you can never slow down or anticipate an upcoming turn"; another says "No brakes make it so that the faster cars feel worse to handle", and the developer agreed. | [R] + developer reply |
| How a drift starts | From steering alone: once a turn needs more than about 4 m/s² of grip, the tail comes round smoothly. | [M] |
| Counter-steer | Moving the slider the other way during a slide. No automatic help: with the slider centred the car only straightens as fast as its tyres pull it round. | [M] |
| Releasing the finger | Unknown (the recordings never show it): does steering return to centre, or hold its last value? The request for a fixed slider "whenever I accidentally take my finger off" suggests lifting the finger changes steering. | [?] |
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
| Framing complaint | "it's almost impossible to see the upcoming turn if your car is already turning and you can never get the camera to correctly follow the car". The recordings show why: the view follows the car's nose. | [R] / [M] |
| Height, angle, FOV, smoothing | See "Camera" under "Measured from recordings". | [M] |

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
2. **No brake and no handbrake.** Throttle stays automatic.
3. **Difficulty comes from speed and grip, not narrowing roads:** each car's top speed and grip set its
   difficulty. A gentle grip drop-off over a run is the documented approach, and the developer disliked it, so it
   will be a tunable curve that can be switched off.
4. **Camera:** close, regular and far presets. Regular follows the car's nose exactly as measured.
5. **Scoring:** angle and speed, a multiplier that builds while drifting, and a minimum angle and duration so
   fishtailing doesn't pay. Reverse entries and similar bonuses can come later.
6. **Physics:** fixed timestep, independent of frame rate. Quick grip recovery when the car straightens, but
   speed should not jump back unrealistically.

## Still unknown (needs someone playing Drifto)

1. Lift your finger mid-corner: does the slider jump back to the middle, or stay where it was?
2. Hold the slider all the way to one side at speed: does the car spin round, or stop at some angle?
3. On a very long straight, does the car keep getting faster past 105 km/h? The project owner says it does; the
   recordings never drive straight for more than two seconds.
4. Is the reversed steering direction seen in the recordings Drifto's default, or the owner's setting?

## Sources

- App Store listing, reviews and version history: <https://apps.apple.com/us/app/id1643464834>
- Google Play listing, reviews and developer replies: <https://play.google.com/store/apps/details?id=com.UnluckyDuck.Drifto>
- Steam store data, "Drifto: Infinite Touge": <https://store.steampowered.com/app/2949020/>
- Softonic summary (secondary): <https://drifto.en.softonic.com/iphone>

## Measured from recordings

Four iPhone screen recordings supplied by the project owner (588×1280, 60 fps): a road (22 s), a car park (28 s),
a car park with a spiral ramp (43 s) and a car park with Drifto's drift-angle gauge switched on (20 s). The
speedometer, the slider, the angle gauge and the car's surroundings were read in every frame. The handling numbers
come from the third and fourth recording, which show the same car.

### Measured handling

Drifto's car keeps two directions apart: where the nose points and where the car travels. The drift angle is what
lies between them. Four rules describe everything seen in the recordings:

1. **The slider turns the nose.** Turn rate = slider position × 143°/s. Exactly in proportion, with no delay, and the
   same at every speed above about 36 km/h and at every drift angle. Full slider is 0.447 of the screen width from
   the centre; the owner uses up to about 60% of that.
2. **The engine pushes along the nose:** 9.0 m/s² × (1 − (speed / 107.6 km/h)^3.1).
3. **The tyres pull the direction of travel towards the nose:** 4.3 + 17.3 × sin(drift angle)^1.5 m/s². A turn that
   needs less than 4.3 m/s² therefore doesn't slide at all, and a deeper drift turns tighter.
4. **Sliding costs speed:** 22.5 × sin(drift angle)^3.15 m/s². Next to nothing at 20°, 2.5 m/s² at 30°, 7.6 m/s² at
   45°, 11 m/s² at 53°. A deep drift is the only brake.

**How well it fits.** Started once at the beginning and given nothing but the recorded slider, these rules follow the
fourth recording for 17 s to within 0.5° of drift angle and 0.6 km/h (rms; 1.6° at worst), and the third for 41 s to
within 1.6 km/h. `CoreTests` repeats both comparisons with the game's own code on every run (data in
`unity/CoreTests/recordings`).

| Slider held for 2.5 s from 85 km/h | 5% | 10% | 15% | 20% | 25% | 30% | 35% | 40% |
|---|---|---|---|---|---|---|---|---|
| Drift angle | grips | 10° | 20° | 29° | 36° | 42° | 46° | 48° |

**Limits.** The recordings reach 53° of drift and 60% slider. Beyond that the rules are extrapolated. The spiral ramp's
slope (1.5 m/s²) was fitted, not seen. Other Drifto cars will differ; the first recording's car accelerated less.

**Corners in the recordings:** entered at about 100 km/h, slowing the car to 65–80 km/h; mean radius of the car's
path 27–45 m, turns of 60–170°.

### Controls

- A bar about 80% of the way down the screen with a fixed centre; a dot follows the finger.
- **Moving the dot left turns the car right**, in all four recordings, as if pushing the car's tail.
- The dot is drawn about 55 ms later than the car reacts.

### Camera

- **The view follows the car's nose**, about 0.085 s behind. In a drift the car is still seen almost from behind while
  the road and the smoke swing out to the side. (An earlier version of this document said that the camera follows the
  direction of travel. That was wrong.)
- The camera itself swings round behind the car slightly later, about 0.13 s.
- 8.3 m behind the car and 3.8 m up at every speed (a ratio of 2.17, sized from the car), tilted 20° down, no roll.
- The view widens with speed: vertical field of view 63° + 0.17° per km/h, about 81° at 103 km/h.
- The car's body leans outward about 1.7° per g, about 3° at most.

### Scoring and the rest

- Points count up live during a drift (small numbers: 235 in a 22 s run). Multiplier ×2 at about 5.5 s and ×3 at
  12–17 s of mostly continuous drifting; it drops back one step at a time.
- Speed is shown on the car's left, score and multiplier on its right.
- Smoke starts at 5–6° of drift.
- The road is about 2.5–3.5 car widths wide. The car park has no road edges; the runs ended at a pillar.

## What Slipline does with this

**Same as measured:** the four rules (`DriftVehicleSim`; Kestrel S has exactly these numbers except for the acceleration
below, the other cars differ by up to about 15% according to their data sheets), the Regular camera, the slider's range at Medium sensitivity, smoke
onset, body lean.

**Different on purpose:** *acceleration.* Every car gains speed 25% slower than measured: 0–100 km/h takes 5.5 s
instead of 4.2 s, and the speed build-up below is slower by the same share. The owner asked for this on 24 December. Top
speed, drift angles and the speed lost in deep drifts are as measured (`VehicleParams.acceleration`, 1 = Drifto).

**Our own, because Drifto's behaviour isn't known:**

- *Spin guard:* past 57° of drift, steering further into the slide fades out, so the car can't pass 83°.
- *Speed build-up:* after 2 s without drifting the top speed grows by 1.5% per second, up to +35%; drifting takes it
  away. The owner reports that Drifto's car keeps getting faster; the rate and the limit are guesses.
- *Lifting the thumb* centres the steering.
- *Steering direction* is a setting. Drifto as recorded = Invert steering "On"; Slipline's default is "Off" (dot left
  = car turns left). The slider with a fixed centre is the default since 24 December, as in Drifto.
- *Grass* has 62% of the grip. *Slopes* pull with 85% of gravity.
- *Corner sizes* (21 m and up in the car park, 26 m and up elsewhere) were widened to suit this handling.
