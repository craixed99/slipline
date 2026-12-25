"""What lies where between streets and houses: driveways, forecourts, lawns, fields, water, rails; worked out tile by tile."""
import numpy as np
import shapely
import shapely.geometry as sg
from shapely import STRtree

from regions import area, polygons

ASPHALT = (0.475, 0.478, 0.485)  # the texture is light, so that markings can be painted with it
LAWN = (0.62, 0.70, 0.45)
SOIL, CROP, STRAW, MEADOW = (0.86, 0.70, 0.55), (0.60, 0.70, 0.44), (0.98, 0.88, 0.62), (0.68, 0.73, 0.48)
FIELD = {"meadow": MEADOW, "grass": MEADOW, "wood": (0.46, 0.48, 0.34), "forest": (0.46, 0.48, 0.34), "scrub": (0.54, 0.60, 0.38), "orchard": MEADOW, "allotments": (0.62, 0.65, 0.44),
         "playground": (0.86, 0.78, 0.64), "pitch": (0.58, 0.70, 0.42), "plant_nursery": (0.62, 0.58, 0.46), "cemetery": (0.60, 0.68, 0.44)}
PAVED = {"pedestrian", "school", "fire_station", "retail"}


def flat(geoms):
    """Only the polygons, one by one."""
    return [q for g in geoms for q in polygons(g)]


class Picker:
    """A set of shapes that can be asked for the part inside a box."""

    def __init__(self, geoms, data=None):
        self.g = np.array(geoms, object)
        self.data = data
        self.tree = STRtree(self.g) if len(geoms) else None

    def __call__(self, box):
        """Union of everything inside the box."""
        return area(shapely.intersection(self.g[self.tree.query(box, predicate="intersects")], box)) if self.tree else sg.Polygon()

    def each(self, box):
        return [(self.g[i], self.data[i]) for i in self.tree.query(box, predicate="intersects")] if self.tree else []


class Layout:
    def __init__(self, town, solids, doors, old_town):
        self.line = line = town["line"]
        self.asphalt = Picker(polygons(town["areas"]["asphalt"]))
        self.walk = Picker(polygons(town["areas"]["walk"]))
        far = shapely.distance(line, np.array([s.outline for s in solids], object))
        self.house = Picker([s.outline for s, d in zip(solids, far) if d < 75])
        self.front = Picker([s.outline.buffer(4.5) for s, d in zip(solids, far) if s.kind in ("office", "hall", "block") and d < 60])
        self.village = Picker([s.outline.buffer(5.0) for s, d in zip(solids, far) if d < 30 and old_town.intersects(s.outline)])
        self.paths, self.openings, self.ways = [], [], []  # driveways; where hedges and fences are interrupted; (start, direction, kind, length)
        street = town["areas"]["asphalt"].union(town["areas"]["walk"])
        shapely.prepare(street)
        steps = np.arange(0, 24.3, 0.2)
        for p, n, kind, width in doors:
            if line.distance(sg.Point(p)) > 60:
                continue
            hit = np.flatnonzero(shapely.contains_xy(street, p[0] + n[0] * steps, p[1] + n[1] * steps))
            if not len(hit):
                continue
            way = sg.LineString([p - n * 0.1, p + n * (steps[hit[0]] + 0.4)])
            if any(way.intersection(g).length > 0.4 for g in self.house.g[self.house.tree.query(way, predicate="intersects")]):
                continue
            half = {"door": 0.75, "garage": 1.55, "shop": 2.2}[kind]
            self.paths.append(way.buffer(half, cap_style="flat"))
            self.ways.append((p, n, kind, steps[hit[0]]))
            self.openings.append(way.buffer(half + 0.15, cap_style="flat"))
        self.path = Picker(self.paths)
        self.square = Picker(flat(g for g, p in town["land_use"] if p.get("class") in PAVED))
        self.lot = Picker(flat(g for g, p in town["infrastructure"] if p.get("class") == "parking"))
        self.rail = Picker([g.buffer(2.7, cap_style="flat") for g, _ in town["rails"]])
        shapes, tints, k = [], [], 0
        for g, p in town["land"] + town["land_use"]:
            c = p.get("class")
            tint = (CROP, SOIL, STRAW, MEADOW)[k % 4] if c == "farmland" else FIELD.get(c)
            k += c == "farmland"
            for q in polygons(g) if tint else []:
                shapes.append(q)
                tints.append((tint, c))
        order = np.argsort([g.area for g in shapes], kind="stable")  # small areas lie on top of large ones
        self.field = Picker([shapes[i] for i in order], [tints[i] for i in order])
        self.water = Picker(flat([g if "Polygon" in g.geom_type else g.buffer(1.3) for g, _ in town["water"] if g.geom_type != "Point"]))

    def tile(self, box):
        """The areas of one tile, without overlaps, as a dict."""
        cut = lambda a, b: area([a.difference(b)]) if not (a.is_empty or b.is_empty) else a
        both = lambda a, b: area([a.intersection(b)]) if not (a.is_empty or b.is_empty) else sg.Polygon()
        wide = box.buffer(6, join_style="mitre")
        near = self.line.distance(box) < 62
        out = {}
        asphalt, walk = self.asphalt(wide), self.walk(wide)
        house = self.house(wide)
        free = cut(wide, area([asphalt, walk, house]))
        if near:
            # the inner edge must not appear at the border of the tile, so buffers are made on the wide box and cut later
            out["gutter"] = cut(asphalt, asphalt.buffer(-0.28))
            out["asphalt"] = cut(asphalt, out["gutter"])
            out["kerb"] = both(walk, asphalt.buffer(0.15))
            out["walk"] = cut(walk, out["kerb"])
            ring = house.buffer(1.35, join_style="mitre")
            open_ = free.buffer(-0.8).buffer(0.95)
            narrow = cut(free, open_)
        else:
            out["asphalt"], out["walk"] = asphalt, walk
            ring = narrow = sg.Polygon()
        out["lot"] = both(self.lot(wide), free)
        free = cut(free, out["lot"])
        paved = both(area([self.path(wide), self.square(wide), self.front(wide), self.village(wide), narrow]), free)
        free = cut(free, paved)
        out["paved"], out["paved_wall"] = cut(paved, ring), both(paved, ring)
        out["bed"] = both(self.rail(wide), free)
        free = cut(free, out["bed"])
        fields = []
        for g, (tint, cls) in sorted(self.field.each(wide), key=lambda t: t[0].area):
            part = both(g, free)
            if part.area > 0.5:
                free = cut(free, part)
                fields.append((both(part, box), tint, cls))
        out["water"] = both(self.water(wide), free)
        free = cut(free, out["water"])
        out["lawn"], out["lawn_wall"] = cut(free, ring), both(free, ring)
        out = {k: both(v, box) for k, v in out.items()}
        out["fields"] = fields
        return out

    @staticmethod
    def lay(bag, g, k, t):
        """Turn the areas of tile k into meshes."""
        g.cover(bag, k, t["asphalt"], "asphalt", ASPHALT, 8.0, 0.0, 0.05, 14, soft=False)
        if "gutter" in t:
            g.cover(bag, k, t["gutter"], "paving", (0.60, 0.59, 0.57), 2.4, 0.0, 0.05, soft=False)
            g.cover(bag, k, t["kerb"], "asphalt", (0.86, 0.85, 0.83), 3.0, vary=0.03)
        g.cover(bag, k, t["walk"], "paving", (0.84, 0.82, 0.79), 3.0, vary=0.07)
        for part, soft in ((t["paved_wall"], True), (t["paved"], False)):
            g.cover(bag, k, part, "paving", (0.80, 0.72, 0.65), 2.4, vary=0.16, vary_size=17, angle=0.6, soft=soft)
        g.cover(bag, k, t["lot"], "asphalt", (0.52, 0.51, 0.50), 7.0, vary=0.08)
        g.cover(bag, k, t["bed"], "asphalt", (0.62, 0.55, 0.48), 2.6, vary=0.1, soft=False)
        for part, tint, _ in t["fields"]:
            g.cover(bag, k, part, "grass", tint, 5.0, vary=0.10, vary_size=26, soft=False)
        g.cover(bag, k, t["water"], "asphalt", (0.22, 0.32, 0.36), 9.0, 0.02, 0.03, soft=False)
        for part, soft in ((t["lawn_wall"], True), (t["lawn"], False)):
            g.cover(bag, k, part, "grass", LAWN, 5.0, vary=0.12, vary_size=15, soft=soft)
