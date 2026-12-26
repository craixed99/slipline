"""Gardens: hedges, fences and walls along the property lines, trees, bushes, parked cars."""
import math
import random

import numpy as np
import shapely
import shapely.geometry as sg
from shapely import STRtree
from shapely.ops import substring

import atlas
import props
from ground import noise
from regions import polygons
from trees import CAMERA, WIDTH, Planter, reach

PLAIN = atlas.uv("hall", 11)[:2]
EDGE = 0.34  # hedges and fences stand this far outside of the pavement (m)
DETAIL = 60.0  # and only this close to the loop
BESIDE = (4.0, 3.0, 2.2, 1.6)  # room between the asphalt and a crown at the height of the camera: the first that can be had (m)
HEDGES = [(0.30, 0.42, 0.18), (0.36, 0.47, 0.20), (0.26, 0.38, 0.19), (0.42, 0.50, 0.24), (0.33, 0.42, 0.24), (0.45, 0.27, 0.22)]
WOOD = [(0.62, 0.48, 0.34), (0.50, 0.36, 0.24), (0.78, 0.74, 0.68), (0.40, 0.42, 0.40), (0.34, 0.24, 0.18), (0.92, 0.91, 0.88)]
METAL = [(0.20, 0.30, 0.24), (0.24, 0.26, 0.28), (0.60, 0.62, 0.63), (0.12, 0.13, 0.14)]
WALLS = [(0.86, 0.84, 0.80), (0.78, 0.74, 0.68), (0.66, 0.64, 0.61), (0.90, 0.86, 0.76), (0.62, 0.42, 0.33)]
NEW = [("hedge", 38), ("wall", 12), ("wallfence", 12), ("pickets", 9), ("lattice", 7), ("bars", 14), ("low", 8)]
OLD = [("hedge", 26), ("wall", 34), ("wallfence", 12), ("pickets", 16), ("bars", 6), ("low", 6)]


def lines(g):
    if g.is_empty:
        return []
    return [g] if g.geom_type == "LineString" else [q for p in getattr(g, "geoms", []) for q in lines(p)]


def pick(rng, table):
    return rng.choices([t[0] for t in table], [t[1] for t in table])[0]


class Yards:
    def __init__(self, bag, town, plan, solids, old_town, mouths, solid):
        """mouths: lines across side streets that are closed; solid: list that collects what a car cannot pass."""
        self.bag, self.town, self.plan, self.solids, self.old_town, self.solid = bag, town, plan, solids, old_town, solid
        self.line, self.ground = town["line"], town["terrain"].ground
        self.street = town["areas"]["asphalt"].union(town["areas"]["walk"])
        self.outline = np.array([s.outline for s in solids], object)
        self.houses = STRtree(self.outline)
        self.mouths = mouths
        self.shapes = []  # hedges and fences

    def z(self, p):
        return self.ground(np.asarray(p)[..., 0], np.asarray(p)[..., 1])

    # ---------------------------------------------------------------- property lines
    def borders(self):
        line = self.line
        near = self.houses.query(line, predicate="dwithin", distance=DETAIL + 8)
        cut = shapely.union_all([g.buffer(0.75) for g in self.outline[near]] + self.plan.openings + list(self.plan.rail.g) + [g.buffer(1.2) for g in self.plan.water.g if line.distance(g) < DETAIL])
        edge = self.street.buffer(EDGE).boundary.intersection(line.buffer(DETAIL)).difference(cut)
        whole = shapely.line_merge(shapely.union_all(lines(edge)))
        for g in lines(whole):
            if g.length < 0.9:
                continue
            m = max(2, int(g.length / 1.0))
            at = [g.interpolate((k + 0.5) / m, normalized=True) for k in range(m)]
            q = self.houses.query_nearest(at, max_distance=20, all_matches=False)
            owner = np.full(m, -1)
            owner[q[0]] = q[1]
            owner = self.calm(owner)
            start = 0
            for k in range(1, m + 1):
                if k == m or owner[k] != owner[start]:
                    a, b = start / m, k / m
                    part = substring(g, a, b, normalized=True)
                    if part.geom_type == "LineString" and part.length > 0.8:
                        self.border(part, int(owner[start]), line.distance(at[(start + k - 1) // 2]))
                    start = k

    @staticmethod
    def calm(owner, shortest=4):
        """Runs shorter than a few metres join their neighbour."""
        o = owner.copy()
        edges = np.flatnonzero(np.diff(o)) + 1
        runs = np.split(np.arange(len(o)), edges)
        for k, r in enumerate(runs):
            if len(r) < shortest and len(runs) > 1:
                o[r] = o[runs[k - 1][0]] if k else o[runs[1][0]]
        return o

    def border(self, g, house, away):
        """One property's hedge, fence or wall along g."""
        rng = random.Random(house * 31 + 7 if house >= 0 else int(g.length * 100))
        main = away < 9.5
        if house < 0:
            if not main:
                return
            p = g.interpolate(0.5, normalized=True)
            cls = {c for f, (_, c) in self.plan.field.each(p.buffer(6))}
            kind = "hedge" if cls & {"cemetery", "allotments", "park", "village_green", "plant_nursery"} else "bars" if cls & {"school", "kindergarten", "pitch", "playground"} else "rail"
            if kind == "rail" and g.length < 7:
                kind = "low"
        else:
            old = self.old_town.intersects(self.outline[house])
            kind = pick(rng, OLD if old else NEW)
            if self.solids[house].kind in ("office", "hall"):
                kind = rng.choice(["hedge", "bars", "low", "low"])
        step = 1.0 if away < 25 else 2.0
        c = np.asarray(shapely.segmentize(g.simplify(0.04), step).coords)
        keep = np.r_[True, np.linalg.norm(np.diff(c, axis=0), axis=1) > 0.05]
        c = c[keep]
        if len(c) < 2:
            return
        z = self.z(c) + 0.1
        half = 0.12
        if kind == "hedge":
            half = self.hedge(c, z, rng)
        elif kind == "rail":
            self.rail(c, z)
        elif kind in ("wall", "wallfence", "low"):
            h = {"wall": rng.uniform(0.7, 1.25), "wallfence": rng.uniform(0.35, 0.55), "low": 0.32}[kind]
            col = props_tint(rng, rng.choice(WALLS))
            w = 0.13 if kind != "low" else 0.10
            u = (PLAIN, atlas.uv("attic", 7))[0]
            self.bag.extrude("atlas", c, z, [(w, -0.25, 0, 0.55), (w, h * 0.5, 0, 0.92), (w, h, 0, 1.0)], 3.0, col, u, False)
            self.bag.extrude("atlas", c, z, [(-w, h, 0, 1.0), (-w, h * 0.5, 0, 0.92), (-w, -0.25, 0, 0.55)], 3.0, col, u, False)
            k = w + (0.04 if kind != "low" else 0.0)
            cap = tuple(v * 0.80 for v in col) if kind != "low" else col
            self.bag.extrude("atlas", c, z + h, [(w, -0.001, 0, 0.7), (k, 0, 0, 0.8), (k, 0.06, 0, 1), (-k, 0.06, 0, 1), (-k, 0, 0, 0.8), (-w, -0.001, 0, 0.7)][::1], 3.0, cap, PLAIN, True)
            for e in (0, -1):  # ends of the wall
                self.bag.box("atlas", (c[e][0], c[e][1], z[e] - 0.25), (2 * k, 2 * k, h + 0.37), math.atan2(*(c[1] - c[0])[::-1]) if e == 0 else math.atan2(*(c[-1] - c[-2])[::-1]), PLAIN * 2, cap)
            if kind == "wallfence":
                self.fence(c, z + h + 0.06, rng, rng.choice(["bars", "railing", "pickets"]), 0.75)
        else:
            self.fence(c, z, rng, kind, rng.uniform(0.95, 1.25))
        shape = sg.LineString(c).buffer(half, cap_style="flat")
        self.shapes.append(shape)
        if away < 20:
            self.solid.append(shape)

    def hedge(self, c, z, rng, height=None):
        h = height or rng.uniform(1.0, 1.75)
        w = rng.uniform(0.28, 0.36)
        col = np.array(props_tint(rng, rng.choice(HEDGES), 0.08))
        n = len(c)
        shape = [(1.0, -0.15), (1.04, 0.45), (0.92, 0.93), (0.62, 1.0), (-0.62, 1.0), (-0.92, 0.93), (-1.04, 0.45), (-1.0, -0.15)]
        v = [0.01, 0.25, 0.455, 0.49, 0.30, 0.27, 0.13, 0.01] if False else [0.01, 0.25, 0.45, 0.49, 0.30, 0.455, 0.25, 0.01]
        profile = [(-o * w, (k if k > 0 else 0) * h + min(k, 0), t, s) for (o, k), t, s in zip(shape, v, (0.42, 0.78, 0.98, 1, 1, 0.98, 0.78, 0.42))]
        s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))]
        jit = np.zeros((len(profile), n, 3))
        for i, (o, k) in enumerate(shape):
            if k > 0:
                a = noise(c[:, 0] * 1.7 + i * 3.1, c[:, 1] * 1.7, 1.0) - 0.5
                b = noise(c[:, 0] * 1.3 - i * 5.3, c[:, 1] * 1.3, 1.0) - 0.5
                jit[i] = np.stack([a * 0.11, b * 0.11, (a + b) * 0.07 * (k > 0.8)], -1)
        tone = 0.88 + 0.24 * noise(c[:, 0], c[:, 1], 2.3)
        self.bag.extrude("leaf", c, z, profile, 2.05 * h, np.clip(col[None] * tone[:, None], 0, 1), None, True, jit)
        return w

    def fence(self, c, z, rng, kind, h):
        col = props_tint(rng, rng.choice(WOOD if kind in ("pickets", "lattice") else METAL), 0.05)
        length = {"pickets": 1.55, "lattice": 1.5, "bars": 2.0, "railing": 1.8}[kind]
        lift = np.interp  # heights follow the given z, which may lie on a wall
        s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))]
        zz = lambda p: lift(np.linspace(0, s[-1], len(p)), s, z)
        p, g = props.panels(self.bag, kind, c, zz, h, col, length)
        post = (0.05, 0.05) if kind in ("bars", "railing") else (0.09, 0.09)
        for (x, y), q in zip(p, g):
            self.bag.box("atlas", (x, y, q - 0.1), (*post, h + 0.16), 0, PLAIN * 2, tuple(v * 0.85 for v in col))

    def rail(self, c, z):
        """A steel crash barrier with posts."""
        col = (0.66, 0.68, 0.70)
        self.bag.extrude("atlas", c, z, [(0.0, 0.42, 0, 0.7), (-0.055, 0.47, 0, 0.85), (-0.055, 0.53, 0, 1), (0.0, 0.58, 0, 0.75), (-0.055, 0.63, 0, 0.9), (-0.055, 0.69, 0, 1), (0.0, 0.74, 0, 1)], 3.0, col, PLAIN, False)
        self.bag.extrude("atlas", c, z, [(0.0, 0.74, 0, 1), (0.03, 0.58, 0, 0.8), (0.0, 0.42, 0, 0.6)], 3.0, col, PLAIN, False)
        g = sg.LineString(c)
        for k in range(int(g.length / 2.0) + 1):
            p = g.interpolate(k * 2.0)
            self.bag.box("atlas", (p.x, p.y, float(self.ground(np.array([p.x]), np.array([p.y]))[0]) - 0.1), (0.1, 0.06, 0.78), 0, PLAIN * 2, (0.5, 0.52, 0.53))

    # ---------------------------------------------------------------- trees
    def plant(self, seed=21):
        town, rng = self.town, np.random.default_rng(seed)
        street = self.street
        shapely.prepare(street)
        blocks = [g for g in self.outline] + self.shapes + self.plan.paths + [g for g in self.plan.rail.g] + [g for g in self.plan.lot.g]
        plan = Planter(STRtree(np.array(blocks, object)), seed)

        def ok(x, y, clear):
            return not shapely.dwithin(street, sg.Point(x, y), max(0.95, clear))

        def put(x, y, kind, h, clear=None, apart=None, road=0.95):
            if ok(x, y, road):
                plan.add(x, y, kind, h, 0.42 * WIDTH[kind] * h if clear is None else clear, apart)

        u = rng.uniform
        real = town.get("trees")
        if real is not None:
            self.real_trees(plan, real, rng)
        for g, p in town["land"] if real is None else ():
            c = p.get("class")
            if c == "tree":
                put(g.x, g.y, rng.choice(["round", "round", "oval"]), u(9, 15), 0.8)
            elif c == "tree_row":
                kind = rng.choice(["round", "oval", "column"])
                for s in np.arange(2, g.length, 8.0 if kind != "column" else 4.0):
                    q = g.interpolate(s)
                    put(q.x, q.y, kind, u(8, 12) if kind != "column" else u(6, 11), 0.8, 3)
        spacing = {"wood": (7.5, ["round", "round", "oval", "conifer"], (11, 19)), "forest": (8.5, ["round", "conifer", "conifer", "oval"], (14, 22)), "scrub": (5.0, ["bush", "bush", "small"], (2.0, 5.0)),
                   "orchard": (9.5, ["small"], (4.0, 6.0)), "allotments": (12.0, ["small", "small", "bush", "conifer", "blossom"], (2.4, 5.5)), "park": (19.0, ["round", "round", "oval", "conifer"], (9, 17)),
                   "village_green": (13.0, ["round", "small", "blossom"], (6, 11)), "cemetery": (12.0, ["round", "conifer", "column", "column", "oval"], (5, 13)), "playground": (12.0, ["round", "small"], (6, 11)),
                   "garden": (12.0, ["round", "small"], (6, 11)), "plant_nursery": (9.0, ["small", "bush"], (2, 4)), "school": (18.0, ["round", "oval"], (9, 14)), "kindergarten": (14.0, ["round", "small"], (6, 12))}
        for g, p in town["land"] + town["land_use"] if real is None else ():
            if p.get("class") not in spacing:
                continue
            gap, kinds, (h0, h1) = spacing[p["class"]]
            for poly in polygons(g):
                d = self.line.distance(poly)
                if d > 620:
                    continue
                x0, y0, x1, y1 = poly.bounds
                far = 1.0 if d < 200 else 1.35
                n = int(min(60000, (x1 - x0) * (y1 - y0) / (gap * far) ** 2 * 1.6))
                q = np.stack([u(x0, x1, n), u(y0, y1, n)], -1)
                shapely.prepare(poly)
                q = q[shapely.contains_xy(poly, q[:, 0], q[:, 1])]
                away = shapely.distance(self.line, shapely.points(q)) if len(q) else np.zeros(0)
                for (x, y), a in zip(q, away):
                    if a < 640:
                        k = kinds[rng.integers(len(kinds))]
                        h = u(h0, h1) * (0.35 if k == "bush" and h1 > 6 else 1)
                        put(x, y, k, h, min(3.0, 0.4 * WIDTH[k] * h), gap * far * 0.8)
        for g, p in town["water"] if real is None else ():  # alders along the streams
            if g.geom_type == "LineString" and self.line.distance(g) < 500:
                for s in np.arange(3, g.length, 7.0):
                    if rng.random() < 0.7:
                        q = g.interpolate(s)
                        a = u(0, 6.28)
                        put(q.x + math.cos(a) * 3, q.y + math.sin(a) * 3, "oval" if rng.random() < 0.7 else "bush", u(7, 12) if rng.random() < 0.7 else 3, 1.0, 4)
        public = STRtree(np.array([q for g, p in town["land"] + town["land_use"] for q in polygons(g) if p.get("class") in ("farmland", "meadow", "pitch", "track", "railway", "industrial")], object))
        away = shapely.distance(self.line, self.outline)
        for i in np.argsort(away, kind="stable"):  # gardens
            s, d = self.solids[i], away[i]
            if d > 620 or s.kind in ("garage", "shed", "hall") or s.outline.area < 45:
                continue
            x, y = s.outline.centroid.coords[0]
            r = math.sqrt(s.outline.area / math.pi)
            old = self.old_town.intersects(s.outline)
            many = (13 if d < 45 else 7 if d < 120 else 3 if d < 330 else 2) * (0.6 if old else 1)
            if real is not None:  # only what is too low for the surface model
                many = 7 if d < 45 else 3 if d < 120 else 0
            for _ in range(int(many)):
                a, b = u(0, 6.283), r + u(1.0, 11.0)
                k = "bush" if real is not None else rng.choice(["small", "round", "conifer", "column", "blossom", "bush", "oval"], p=[0.22, 0.10, 0.07, 0.10, 0.03, 0.40, 0.08] if d < 120 else [0.34, 0.24, 0.12, 0.05, 0.04, 0.05, 0.16])
                h = {"small": u(3.4, 6.2), "round": u(7, 12), "oval": u(8, 13), "conifer": u(5, 14), "column": u(2.4, 4.6), "blossom": u(3.5, 5.5), "bush": u(0.9, 2.1)}[k]
                q = sg.Point(x + math.cos(a) * b, y + math.sin(a) * b)
                if len(public.query(q, predicate="within")):
                    continue
                put(q.x, q.y, str(k), h, 0.45 * WIDTH[k] * h, 0.55 * WIDTH[k] * h if k == "bush" else None, 1.05 if k != "bush" else 0.5 * WIDTH[k] * h + 0.45)
        t = np.array(plan.list)
        z = self.ground(t[:, 0], t[:, 1])
        self.trees = np.c_[t[:, :2], z, t[:, 2:]]
        trunk = [sg.Point(x, y).buffer(0.25, 2) for x, y, k, a in zip(t[:, 0], t[:, 1], t[:, 4], shapely.distance(self.line, shapely.points(t[:, :2]))) if a < 14 and k < 6]
        self.solid += trunk
        return self.trees


    def real_trees(self, plan, real, rng):
        """Trees where the surface model shows them. One that would stand in the widened street or on a path steps aside, and
        one beside the road keeps its crown out of the camera's way with the smallest change that is enough: a few steps
        back, a slimmer crown, or a height that brings the crown above the camera or below it."""
        away = shapely.distance(self.line, shapely.points(real[:, :2]))
        half = self.town["loop"]["half"]
        steps = np.array([(0.0, 0.0)] + [(r, a) for r in (0.8, 1.6, 2.6, 3.8, 5.0) for a in (0, 0.6, -0.6, 1.3, -1.3, 2.2, -2.2, 3.14)])
        low, high = CAMERA[0] - 0.1, 14.3  # crowns of such trees are below the camera, or above it
        lost = 0

        def place(x, y, k, h, out, near):
            q = np.c_[x + np.cos(out + steps[:, 1]) * steps[:, 0], y + np.sin(out + steps[:, 1]) * steps[:, 0]]
            clear = lambda kind, tall: min(1.5, 0.3 * WIDTH[kind] * tall)
            if not near:
                return any(plan.add(*q[i], k, h, clear(k, h), 1.0) for i in range(9))
            dots = shapely.points(q)
            free = ~shapely.dwithin(self.street, dots, 0.95)
            edge = shapely.distance(self.line, dots) - half[shapely.line_locate_point(self.line, dots).astype(int) % len(half)]
            kinds = [k] + (["oval"] if k in ("round", "small", "blossom") else [])
            talls = [h, 0.8 * h] + ([low] if h < 7 else []) + ([high] if 10.5 < h < high else [])
            ways = [(steps[i, 0] + 0.7 * (kind != k) + 5 * abs(math.log(t / h)), edge[i] - reach(kind, t), i, kind, t)
                    for i in np.flatnonzero(free) for kind in kinds for t in talls]
            ways.sort(key=lambda w: w[0])
            for room in BESIDE:
                for _, r, i, kind, t in ways:
                    if r > room and plan.add(*q[i], kind, t, clear(kind, t), 1.0):
                        return True
            return False

        for (x, y, h, crown, needles), d in zip(real, away):
            r = crown / h
            if needles:
                k = "conifer" if r > 0.3 or h > 7 else "column"
            elif h < 6.5:
                k = "column" if r < 0.36 else "blossom" if rng.random() < 0.05 else "small"
            else:
                k = "round" if r > 0.63 else "oval"
            q = self.line.interpolate(self.line.project(sg.Point(x, y)))
            lost += not place(x, y, k, h, math.atan2(y - q.y, x - q.x), d < 40)
        print(f"   {len(real) - lost} real trees planted, no room for {lost}")


def props_tint(rng, c, spread=0.05):
    k = 1 + rng.uniform(-spread, spread)
    return tuple(min(1.0, max(0.02, v * k)) for v in c)
