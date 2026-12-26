# Audi A4 B5 model (id `osprey-95`)

Scripts that build the car model `osprey-95.glb`. The other six cars come from the web game's parametric
builder (`npm run export-cars`); this one has its own shape, interior, lamps and wheels.

```bash
tools/build-car/build.sh          # writes osprey-95.glb and its pictures to unity/Assets/Slipline/Resources/Slipline/Cars
```

**The shape** is in `shape.json`: smooth surfaces and the outlines of windows, lamps and panel gaps, in metres.
They were fitted to published dimensions and to points measured in photographs of a mid-nineties German sedan.
No photograph is in this folder. The rear window is the one part that differs on purpose: the real glass is bowed by
20 cm, which looks bent from the game's high camera, so the owner wanted it straight (`rearscreen` in `surfaces.py`).

**Name and badge:** the garage shows the real model name, and the maker's rings are on the grille, the boot lid and the
wheel caps, because the owner wants them (private project). Both are trademarks: before the game is sold or put in a
store, set `BADGES = False` in `kit.py`, build the model again, and give the car its own name in `src/cars/cars.ts`.

| Script | Builds |
|---|---|
| `raised.py`, `surfaces.py` | the outer shape as smooth functions, from `shape.json` |
| `geo.py`, `mesh.py`, `kit.py` | tools: geometry, meshing, simplifying, tubes, boxes, edges |
| `cutbody.py` | the outer panels, cut along the measured lines |
| `shell.py` | painted panels with rounded edges, wheel arches, floor |
| `front.py`, `rear.py`, `sides.py`, `inside.py` | lamps and grille, tail and exhaust, windows and mirrors, cabin |
| `wheel.py` | tyre, rim, brake disc, caliper |
| `textures.py`, `glb.py` | tail lamp, plate and tyre pictures; the .glb writer |
| `assemble.py` | joins everything, bakes panel gaps and soft shading into the paint texture, writes the model and its pictures |
| `check.py` | checks the finished file (normals, winding, texture positions) |

**What the game expects:** nodes `Body` and `WheelFL/FR/RL/RR`, each wheel with a child `Spin`; a material whose name
starts with `Paint` (garage colours) and one that starts with `TailLight` (brighter when braking). Pictures are files of
their own next to the model, named after it and the material (`osprey-95-Paint.png`; `-glow` at the end for its light),
because Unity compresses only those. To open the complete car in another program, build it with the pictures inside:
`cd work && python ../assemble.py osprey-95 car.glb 2048 embed`.

**Few parts, few draw calls:** all materials without a picture (chrome, trim, lamps, rims, cabin) are one material, `Parts`,
with three tiny tables for colour, surface (red: how much of a plain surface's shine it has, little for grained plastic;
green: roughness; blue: metal) and light. The second texture coordinate of `Parts` says how much of the
surroundings a place sees (the wheels: on average while they turn), so that rims, grilles and wheel arches are dark
inside; the paint has the same in its picture. The whole car is 18 parts; as separate materials it was 45. The origin is on the
ground below the centre of mass, 46 % of the wheelbase behind the front axle; this must match `frontWeight: 0.54` in
`src/cars/cars.ts`.

The game draws only the front of every surface. After a change, look at the model with back faces hidden: a surface that
faces the wrong way is invisible in the game, even if it looks fine in a 3D program.
