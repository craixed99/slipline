# Audi A4 B5 model (id `osprey-95`)

Scripts that build the car model `osprey-95.glb`. The other six cars come from the web game's parametric
builder (`npm run export-cars`); this one has its own shape, interior, lamps and wheels.

```bash
tools/build-car/build.sh          # writes unity/Assets/Slipline/Resources/Slipline/Cars/osprey-95.glb
```

**The shape** is in `shape.json`: smooth surfaces and the outlines of windows, lamps and panel gaps, in metres.
They were fitted to published dimensions and to points measured in photographs of a mid-nineties German sedan.
No photograph, manufacturer logo or badge is in this folder or in the model. The garage shows the real model name
because the owner wants it (private project); give the car its own name in `src/cars/cars.ts` before a public release.

| Script | Builds |
|---|---|
| `raised.py`, `surfaces.py` | the outer shape as smooth functions, from `shape.json` |
| `geo.py`, `mesh.py`, `kit.py` | tools: geometry, meshing, simplifying, tubes, boxes, edges |
| `cutbody.py` | the outer panels, cut along the measured lines |
| `shell.py` | painted panels with rounded edges, wheel arches, floor |
| `front.py`, `rear.py`, `sides.py`, `inside.py` | lamps and grille, tail and exhaust, windows and mirrors, cabin |
| `wheel.py` | tyre, rim, brake disc, caliper |
| `textures.py`, `glb.py` | tail lamp, plate and tyre pictures; the .glb writer |
| `assemble.py` | joins everything, bakes panel gaps and soft shading into the paint texture, writes the model |
| `check.py` | checks the finished file (normals, winding, texture positions) |

**What the game expects:** nodes `Body` and `WheelFL/FR/RL/RR`, each wheel with a child `Spin`; a material whose name
starts with `Paint` (garage colours) and one that starts with `TailLight` (brighter when braking). The origin is on the
ground below the centre of mass, 46 % of the wheelbase behind the front axle; this must match `frontWeight: 0.54` in
`src/cars/cars.ts`.

The game draws only the front of every surface. After a change, look at the model with back faces hidden: a surface that
faces the wrong way is invisible in the game, even if it looks fine in a 3D program.
