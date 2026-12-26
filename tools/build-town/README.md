# The town

Scripts that build the game's map, `Town/town.bytes` and its six textures, from open map data: the streets, houses, trees,
fences, waters, railways and heights of a real town, and a closed lap through it.

```bash
tools/build-town/build.sh     # downloads the map data once, then builds (about 2 minutes on four cores)
```

**The place** is described in `place.json`, which stays out of the repository because it says where the owner lives. Without
it the finished map in the game still works; only rebuilding needs it.

| Key | Meaning |
|---|---|
| `origin` | longitude, latitude of the middle of the map |
| `bbox` | west, south, east, north of the area to download |
| `loop` | points of the lap (longitude, latitude), in driving order; the lap follows the streets between them |
| `start` | where the lap starts, in metres after the first point |
| `old_town` | longitude, latitude, radius (m): half-timbered houses and old lamps here |
| `slow` | names of streets in a 30 km/h zone |
| `title` | name on the start gantry and on the town sign |
| `towers` | names of buildings on the horizon that have a shape of their own: `tv`, `pyramid` or `mast` |
| `notes` | credits for the map data; the game shows them in Settings |
| `survey` | optional: address and name of the state survey's coverages, `{"dgm1": [url, name], "dop": [url, name]}` |

| Script | Does |
|---|---|
| `fetch.py` | downloads the free map (Overture Maps, made from OpenStreetMap and others) |
| `fetch_official.py` | downloads the state survey's heights and aerial photos into `work/dgm1/` and `work/dop/` (see "Better data") |
| `streets.py`, `space.py`, `regions.py` | the smooth lap, wide enough for drifting; moves houses aside where that needs room |
| `terrain.py`, `heights_official.py`, `ground.py` | heights, smooth along and across the streets; kerbs |
| `solids_free.py`, `solids_official.py`, `houses.py` | shapes of the houses, their roofs, windows, doors and chimneys |
| `layout.py`, `yards.py`, `trees.py` | gardens, driveways, fields, hedges, fences, walls, trees |
| `street.py`, `props.py` | markings, signs, lamps, bus stops, parked cars, barriers across the side streets |
| `horizon.py` | what can be seen beyond the town: the hills and the towers of the next city, in their true directions |
| `room.py` | how far the car and the camera can go beside the road |
| `textures.py`, `atlas.py` | paints all textures; nothing is copied from photographs |
| `export.py`, `mesh.py` | writes `town.bytes`; the reader is `Core/Town/TownFile.cs` |
| `preview/shot.js` | pictures of the result without Unity |

**What is real and what is not:** streets, outlines of houses, waters, railways, bus stops, crossings and many trees are where
the map says. The free map knows the height of very few houses and the colour of almost none, so heights, roofs, windows and
colours are made up to suit each kind of house. The lap is 8.2 m wide, up to 10.2 m in corners, which is more than most of the real streets have, houses that would
stand in it are moved or cut back, and all side streets are closed.

**Barriers** across closed streets have a material of their own (`barrier`, painted with the atlas): the game lets them
dissolve where they stand between the camera and the car. Everything else beside the road is kept out of the camera's way by
`room.py`.

**Better data:** the state surveys publish 3D buildings (LoD2) and heights (DGM1). If `work/lod2/` holds LoD2 files in CityGML,
the houses get their real walls, heights and roofs from them (`solids_official.py`); if `work/dgm1/` holds DGM1 files (.xyz,
.asc or .tif), the ground is made from them, and from the free height tiles only where they end (`heights_official.py`); if
`work/dop/` holds aerial photos (DOP20), every roof gets the one of the game's colours that is most like the real one
(`photo_official.py`). No picture itself ends up in the game. `python fetch_official.py` downloads the heights and the photos
from the survey's web coverage services, which cut them to any box; tested only against a simulated service so far. Add the
survey's credit to `notes`.

**Licences:** the map data is under the ODbL: © OpenStreetMap contributors, Overture Maps Foundation. The heights are the
Terrain Tiles on AWS (Mapzen), produced using Copernicus data and information funded by the European Union (EU-DEM layers). `town.bytes` is a database
made from them, so it is under the ODbL as well. The credit in `notes` has to stay visible in the game.
