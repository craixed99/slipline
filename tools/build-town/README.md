# The town

Scripts that build the game's map, `Town/town.bytes` and its six textures, from open map data and official survey data: the
streets, houses, trees, fences, waters, railways and heights of a real town, and a closed lap through it.

```bash
tools/build-town/build.sh     # downloads the map data once, then builds (about 4 minutes on four cores)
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
| `survey` | optional: where the state survey keeps its data: `dgm1`, `dom1` and `dop`: `[address, name]` of a web coverage; `lod2`: `[address of the list of downloads, name, name, …]` |

| Script | Does |
|---|---|
| `fetch.py` | downloads the free map (Overture Maps, made from OpenStreetMap and others) |
| `fetch_official.py` | downloads the state survey's houses, heights and aerial photos (see "Survey data") |
| `streets.py`, `space.py`, `regions.py` | the smooth lap, wide enough for drifting; moves houses aside where that needs room |
| `terrain.py`, `heights_official.py`, `ground.py` | heights, smooth along and across the streets; kerbs |
| `solids_free.py`, `solids_official.py`, `houses.py` | shapes of the houses, their roofs, windows, doors and chimneys |
| `photo_official.py`, `trees_official.py` | colours of the roofs, from the aerial photos; where the trees stand, from the surface model |
| `layout.py`, `yards.py`, `trees.py` | gardens, driveways, fields, hedges, fences, walls, trees |
| `street.py`, `props.py` | markings, signs, lamps, bus stops, parked cars, barriers across the side streets |
| `horizon.py` | what can be seen beyond the town: the hills and the towers of the next city, in their true directions |
| `room.py` | how far the car and the camera can go beside the road |
| `textures.py`, `atlas.py` | paints all textures; nothing is copied from photographs |
| `export.py`, `mesh.py` | writes `town.bytes`; the reader is `Core/Town/TownFile.cs` |
| `preview/shot.js` | pictures of the result without Unity |

**What is real and what is not:** with the survey data, the walls, heights and roof shapes of all houses, the colours of their
roofs, the ground, and place and height of every tree above 2.6 m are real. So are streets, waters, railways, bus stops and
crossings. Windows, doors, chimneys, the colours of the walls, hedges, fences, bushes and parked cars are made up to suit each
kind of house, because no open data knows them. The lap is 8.2 m wide, up to 10.2 m in corners, which is more than most of the
real streets have: the houses and trees beside it are moved aside for that, few are left out, and all side streets are closed.
Without survey data, the free map gives only the outlines of the houses and some of the trees; the rest is made up as well.

**Barriers** across closed streets have a material of their own (`barrier`, painted with the atlas): the game lets them
dissolve where they stand between the camera and the car. Everything else beside the road is kept out of the camera's way by
`room.py`.

**Survey data:** the German state surveys publish 3D houses, heights and aerial photos. `fetch_official.py` downloads what
`survey` in `place.json` names; files that were downloaded by hand work as well. Each kind is used if its folder is there:

| Folder | Holds | Gives |
|---|---|---|
| `work/lod2/` | houses (LoD2) in CityGML | walls, heights and roofs of the houses (`solids_official.py`) |
| `work/dgm1/` | terrain model (DGM1), .xyz, .asc or .tif | the ground; the free height tiles only where it ends (`heights_official.py`) |
| `work/dop/` | aerial photos (DOP20) | one colour for every roof, without the haze and light of the day (`photo_official.py`) |
| `work/dom1/` | surface model (DOM1), as DGM1 | the trees: what stands above the ground, is no house and looks green in the photos (`trees_official.py`) |

No picture itself ends up in the game.

**Licences:** the map data is under the ODbL: © OpenStreetMap contributors, Overture Maps Foundation. The survey data used here
is under dl-de/zero-2-0, which allows everything and asks for no credit; other states ask for one. The heights further away are the
Terrain Tiles on AWS (Mapzen), produced using Copernicus data and information funded by the European Union (EU-DEM layers). `town.bytes` is a database
made from them, so it is under the ODbL as well. The credit in `notes` has to stay visible in the game.
