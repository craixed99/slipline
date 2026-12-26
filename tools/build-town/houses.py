"""Buildings: walls with windows, doors and shops; roofs with overhangs and chimneys.

Input is a list of Solid (walls and roof surfaces as 3D polygons), either from the official 3D building model
(solids_official.py) or guessed from outlines (solids_free.py). Everything on the walls is made up to suit the kind of
building: no source knows the real windows.
"""
import math
import random
from dataclasses import dataclass, field

import numpy as np
import shapely
import shapely.geometry as sg
from scipy.spatial import cKDTree
from shapely import STRtree

import atlas
from mesh import triangulate

WALLS = [((0.93, 0.92, 0.89), 34), ((0.92, 0.87, 0.76), 20), ((0.90, 0.80, 0.58), 9), ((0.83, 0.77, 0.66), 10), ((0.78, 0.78, 0.76), 9), ((0.88, 0.72, 0.60), 6),
         ((0.74, 0.79, 0.70), 3), ((0.72, 0.78, 0.84), 3), ((0.80, 0.62, 0.50), 4), ((0.95, 0.94, 0.92), 14)]
OLD_WALLS = [((0.93, 0.91, 0.86), 30), ((0.90, 0.82, 0.62), 14), ((0.86, 0.74, 0.60), 10), ((0.80, 0.80, 0.76), 8), ((0.80, 0.58, 0.46), 6), ((0.74, 0.80, 0.72), 5)]
ROOFS = [((0.68, 0.37, 0.28), 30), ((0.58, 0.33, 0.26), 20), ((0.74, 0.46, 0.34), 12), ((0.45, 0.32, 0.27), 14), ((0.33, 0.33, 0.36), 18), ((0.42, 0.39, 0.37), 8)]
SOLID = atlas.uv("hall", 11)
MODERN = [[0, 1, 6, 0], [2, 4, 6, 2], [3, 7, 8, 3], [1, 7, 6, 9], [9, 5, 6, 0], [4, 5, 6, 4]]
DOWN = 8  # the window with its shutter down
OLDSETS = [[0, 6], [1, 1, 5], [2, 8], [4, 10], [9], [3, 7, 11], [5, 11, 3]]
FLOOR = 2.85


@dataclass
class Solid:
    """A building: polygons as (n, 3) arrays, counter-clockwise seen from outside, heights in the game's metres."""

    outline: sg.Polygon
    walls: list
    roofs: list
    ground: float
    eaves: float
    kind: str = ""  # house, block, garage, shed, office, shop, hall, church, or "" to be guessed
    floors: int = 0
    shops: list = field(default_factory=list)
    roof_colour: tuple = None  # of what slopes
    flat_colour: tuple = None  # of what is flat


def pick(rng, table):
    return rng.choices([t[0] for t in table], [t[1] for t in table])[0]


def tint(rng, c, spread=0.05):
    k = 1 + rng.uniform(-spread, spread)
    return tuple(min(1.0, max(0.02, v * k + rng.uniform(-0.012, 0.012))) for v in c)


def newell(r):
    a, b = r, np.roll(r, -1, 0)
    n = np.array([((a[:, 1] - b[:, 1]) * (a[:, 2] + b[:, 2])).sum(), ((a[:, 2] - b[:, 2]) * (a[:, 0] + b[:, 0])).sum(), ((a[:, 0] - b[:, 0]) * (a[:, 1] + b[:, 1])).sum()])
    return n / max(1e-12, np.linalg.norm(n))


class Builder:
    gates = {atlas.uv("door", k) for k in range(6, 12)}
    windows = {atlas.uv("shop", k) for k in range(12)}

    def __init__(self, bag, terrain, loop, solids, old_town, seed=5):
        self.bag, self.terrain, self.solids, self.old_town = bag, terrain, solids, old_town
        self.seed = seed
        self.loop_tree = cKDTree(loop["p"])
        self.loop = loop
        self.outlines = np.array([s.outline for s in solids], object)
        self.index = STRtree(self.outlines)
        self.doors = []  # (position, direction, door | garage | shop, width)

    def touching(self, i, p):
        """True if the point lies in or at another building."""
        q = sg.Point(p)
        return any(j != i and self.outlines[j].distance(q) < 0.25 for j in self.index.query(q.buffer(0.3)))

    def all(self, near=130.0):
        for i, s in enumerate(self.solids):
            d = self.loop_tree.query(np.asarray(s.outline.centroid.coords[0]))[0]
            self.one(i, s, d < near)

    def one(self, i, s, near):
        rng = random.Random(self.seed * 100003 + i)
        c = np.asarray(s.outline.centroid.coords[0])
        area, height = s.outline.area, s.eaves - s.ground
        old = self.old_town is not None and self.old_town.contains(s.outline.centroid)
        kind = s.kind or ("garage" if area < 52 and height < 3.7 else "shed" if area < 30 else "hall" if area > 1100 and height < 13 else "block" if area > 210 and height > 7.4 else "house")
        fh = {"office": 3.3, "hall": 3.4, "church": 3.6}.get(kind, FLOOR)
        floors = max(1, s.floors or round((height - 0.35) / fh))
        plinth = 0.12 if kind in ("garage", "shed", "hall") else min(0.75, max(0.25, height - floors * fh)) if kind != "church" else 0.4
        fh = (height - plinth) / floors
        if kind == "hall":
            wall = tint(rng, rng.choice([(0.82, 0.84, 0.86), (0.60, 0.66, 0.72), (0.88, 0.88, 0.86), (0.52, 0.56, 0.60)]))
        else:
            wall = tint(rng, pick(rng, OLD_WALLS if old else WALLS))
        timber = kind == "house" and old and rng.random() < 0.42
        if timber:
            wall = tint(rng, rng.choice([(0.95, 0.93, 0.87), (0.95, 0.93, 0.87), (0.92, 0.84, 0.62), (0.90, 0.78, 0.66)]))
        plan = dict(kind=kind, old=old, timber=timber, fh=fh, floors=floors, plinth=plinth, wall=wall, rng=rng, near=near, z0=s.ground, eaves=s.eaves,
                    windows=rng.choice(OLDSETS) if old else rng.choice(MODERN), beams=rng.randrange(4), office=rng.choice([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11]), shops=list(s.shops), plain=rng.random(),
                    hall=rng.choice([0, 1, 2]), balcony=rng.randrange(5), base=tint(rng, rng.choice([(0.42, 0.41, 0.40), (0.52, 0.49, 0.45), (0.36, 0.34, 0.33), (0.62, 0.58, 0.52)])))
        plan["front"] = self.front(s, c)
        for k, ring in enumerate(s.walls):
            self.wall(i, ring, plan, k == plan["front"])
        self.roof(i, s, plan, area)

    def front(self, s, c):
        """The wall that faces the nearest part of the loop: it gets the door."""
        d, j = self.loop_tree.query(c)
        to = self.loop["p"][j] - c
        to /= np.linalg.norm(to) + 1e-9
        best, at = -9, None
        for k, r in enumerate(s.walls):
            n = newell(r)
            ext = np.ptp(r[:, :2], 0)
            length = np.hypot(*ext)
            if length < 2.2 or np.ptp(r[:, 2]) < 2 or r[:, 2].min() > s.ground + 1:
                continue
            v = n[:2] @ to + min(length, 9) * 0.03
            if v > best:
                best, at = v, k
        return at

    def wall(self, i, ring, plan, front):
        n = newell(ring)
        if abs(n[2]) > 0.5:
            return
        rng, z0 = plan["rng"], plan["z0"]
        u = np.array([-n[1], n[0], 0.0])  # to the right, seen from outside
        u /= np.linalg.norm(u)
        t = ring @ u
        o = ring[np.argmin(t)]
        t0, L = t.min(), np.ptp(t)
        if L < 0.05:
            return
        poly = sg.Polygon(np.c_[t - t0, ring[:, 2]])
        if not poly.is_valid:
            poly = poly.buffer(0)
        if poly.is_empty or poly.area < 0.05:
            return
        base = np.array([o[0], o[1], 0.0])
        lo, hi = ring[:, 2].min(), ring[:, 2].max()
        mid = base + u * L / 2
        hidden = self.touching(i, (mid + n * 0.35)[:2])
        shapely.prepare(poly)
        full = poly.area > (hi - lo) * L * 0.999

        def put(a, b, za, zb, cell, col, sa=1.0, sb=1.0):
            """Fill u a..b, z za..zb of the wall with a cell."""
            za_, zb_ = max(za, lo), min(zb, hi)
            if zb_ - za_ < 0.01:
                return
            u0, v0, u1, v1 = cell

            def corner(x, z):
                fx, fz = (x - a) / (b - a), (z - za) / (zb - za)
                return (u0 + (u1 - u0) * fx, v0 + (v1 - v0) * fz), sa + (sb - sa) * fz

            if full:
                pts = [(a, za_), (b, za_), (b, zb_), (a, zb_)]
                got = [corner(*p) for p in pts]
                P = [base + u * p[0] + (0, 0, p[1]) for p in pts]
                self.bag.quads("atlas", *[[p] for p in P], [[g[0] for g in got]], col, [[g[1] for g in got]], n)
                return
            piece = poly.intersection(sg.box(a, za_, b, zb_))
            tri = triangulate(piece)
            if not len(tri):
                return
            q = tri.reshape(-1, 2)
            got = [corner(*p) for p in q]
            P = base + u[None] * q[:, :1] + np.c_[np.zeros((len(q), 2)), q[:, 1]]
            self.bag.add("atlas", P.reshape(-1, 3, 3), np.array([g[0] for g in got]).reshape(-1, 3, 2), col, np.array([g[1] for g in got]).reshape(-1, 3), np.broadcast_to(n, (len(tri), 3)))

        def inside(a, b, za, zb):
            return zb <= hi + 0.02 and za >= lo - 0.02 and (full or poly.contains(sg.box(a + 0.02, za + 0.02, b - 0.02, zb - 0.02)))

        wall, kind = plan["wall"], plan["kind"]
        blank = atlas.uv("attic", 4 + rng.randrange(2)) if kind != "hall" else atlas.uv("hall", plan["hall"])
        bays = max(1, round(L / (3.0 if kind != "church" else 3.6)))
        if L < 1.7 or hidden:
            bays = max(1, round(L / 6.0)) if hidden else 1
        w = L / bays
        zp = z0 + plan["plinth"]
        foot = 0.62 if plan["near"] else 0.8
        if lo < zp:  # plinth, down into the ground
            put(0, L, lo, zp, atlas.uv("attic", 7) if kind != "church" else atlas.uv("attic", 9), plan["base"] if kind != "church" else (0.8, 0.74, 0.66), 0.5, 0.85)
        level, z = 0, zp
        door = rng.randrange(bays) if front else -1
        if front and bays > 2:
            door = rng.choice(range(1, bays - 1)) if rng.random() < 0.6 else door
        while z < hi - 0.05:
            top = z + plan["fh"]
            gable = level >= plan["floors"]
            if gable:
                top = z + FLOOR
            # the shadow of the roof's edge; a gable has none, there the wall goes on above
            under = 0.72 if level == plan["floors"] - 1 and top > plan["eaves"] - 0.3 and hi < plan["eaves"] + 0.6 else 1.0
            low = foot + 0.2 if level == 0 else 1.0
            for b in range(bays):
                a0, a1 = b * w, (b + 1) * w
                cell, col = blank, wall
                if L >= 1.7 and not hidden and inside(a0, a1, z, top - (0.4 if gable else 0)):
                    cell, col = self.bay(plan, level, gable, b, bays, front, door, wall, blank)
                put(a0, a1, z, top, cell, col, low, under)
                if level == 0 and front:
                    what = "garage" if kind == "garage" or cell in self.gates else "shop" if cell in self.windows else "door" if b == door else None
                    if what:
                        self.doors.append(((base + u * (a0 + a1) / 2)[:2], n[:2] / np.linalg.norm(n[:2]), what, a1 - a0))
            z, level = top, level + 1

    def bay(self, plan, level, gable, b, bays, front, door, wall, blank):
        rng, kind = plan["rng"], plan["kind"]
        uv = atlas.uv
        if kind in ("garage", "shed"):
            return (uv("door", 6 + int(plan["plain"] * 3.99)) if front and level == 0 and kind == "garage" else blank), wall
        if kind == "church":
            return (uv("hall", 5 + (b + level) % 2) if (level % 2 == 0 and bays > 1) else blank), wall
        if kind == "hall":
            if level == 0 and (b + int(plan["plain"] * 5)) % 5 == 2:
                return uv("block", 7 + int(plan["plain"] * 2.99)), wall
            return uv("hall", 3 + plan["hall"] % 2) if level == 1 else blank, wall
        if kind == "office":
            if level == 0 and b == door:
                return uv("block", 10 + b % 2), wall
            return uv("office", plan["office"]), wall
        if gable:
            if plan["timber"]:
                return uv("timber", plan["beams"] + 4 * (b % 3)), wall
            return (uv("attic", 3 if plan["old"] else rng.choice([0, 1, 0])) if rng.random() < 0.8 else blank), wall
        if front and level == 0:
            if plan["shops"] and b != door:
                k = plan["shops"][b % len(plan["shops"])]
                return uv("shop", k if b % 3 != 2 else 10 + b % 2), wall
            if b == door:
                return uv("door", (rng.choice([1, 4, 2, 1]) if plan["old"] else rng.choice([0, 1, 2, 3, 5, 0]))), wall
            if kind == "house" and not plan["old"] and bays >= 4 and b == (0 if door > bays / 2 else bays - 1) and plan["plain"] < 0.3:
                return uv("door", 6 + int(plan["plain"] * 13) % 4), wall
        share = 0.93 if front or kind == "block" else 0.62
        if rng.random() > share:
            return blank, wall
        if kind == "block":
            if not front and level > 0 and bays > 2 and b % 3 == 1:
                return uv("block", plan["balcony"]), wall
            if front and b == door:
                return uv("block", 5), wall
        if plan["timber"] and level > 0:
            return uv("timber", plan["beams"] + 4 * rng.choice([0, 0, 1, 2])), wall
        if plan["old"]:
            return uv("old", rng.choice(plan["windows"])), wall
        k = rng.choice(plan["windows"])
        if k == DOWN and rng.random() > 0.3:  # few people have their shutters down
            k = plan["windows"][0]
        return uv("ground" if level == 0 else "modern", k), wall

    # ---------------------------------------------------------------- roofs
    def roof(self, i, s, plan, area):
        rng = plan["rng"]
        col = tint(rng, pick(rng, ROOFS), 0.08)
        grey = tint(rng, rng.choice([(0.55, 0.55, 0.54), (0.42, 0.42, 0.43), (0.62, 0.60, 0.57)]))
        col, grey = s.roof_colour or col, s.flat_colour or grey
        trim = rng.choice([(0.92, 0.92, 0.90), (0.92, 0.92, 0.90), (0.36, 0.25, 0.18), (0.45, 0.46, 0.48)])
        edge = s.outline.exterior
        best = None
        for ring in s.roofs:
            n = newell(ring)
            if n[2] < 0:
                ring, n = ring[::-1], -n
            if n[2] < 0.08:
                continue
            flat = n[2] > 0.975
            d = n @ ring.mean(0)

            def lift(xy, n=n, d=d):  # bound now: the chimney uses it after the loop
                xy = np.asarray(xy, float)
                return np.c_[xy, (d - xy @ n[:2]) / n[2]]

            poly = sg.Polygon(ring[:, :2])
            if not poly.is_valid:
                poly = poly.buffer(0)
            tri = triangulate(poly)
            if not len(tri):
                continue
            if flat:
                P = lift(tri.reshape(-1, 2)).reshape(-1, 3, 3)
                self.bag.add("paving", P, None, grey, 0.95, np.broadcast_to(n, (len(P), 3)))
                self.parapet(i, ring, n, lift, plan, trim)
                continue
            h = np.array([-n[1], n[0], 0.0]) / np.hypot(n[0], n[1])  # along the eaves
            up = np.cross(n, h)
            if up[2] < 0:
                h, up = -h, -up

            P = lift(tri.reshape(-1, 2))
            start = np.floor(np.stack([P @ h, P @ up], -1).min(0) / 4.0) - 1

            def uvs(P):
                return np.stack([P @ h, P @ up], -1) / 4.0 - start

            self.bag.add("roof", P.reshape(-1, 3, 3), uvs(P).reshape(-1, 3, 2), col, 1.0, np.broadcast_to(n, (len(tri), 3)))
            if best is None or poly.area > best[0]:
                best = (poly.area, poly, lift, ring[:, 2].max())
            if not plan["near"] or area < 14:
                continue
            q = np.asarray(sg.polygon.orient(poly).exterior.coords)[:-1] if poly.geom_type == "Polygon" else None
            if q is None:
                continue
            m = len(q)
            over = np.zeros(m)
            for k in range(m):
                a, b = q[k], q[(k + 1) % m]
                e = b - a
                L = np.linalg.norm(e)
                if L < 0.3:
                    continue
                out = np.array([e[1], -e[0]]) / L
                c = (a + b) / 2
                if edge.distance(sg.Point(c)) > 0.12 or self.touching(i, c + out * 0.35):
                    continue
                za, zb = lift([a, b])[:, 2]
                over[k] = 0.22 if abs(zb - za) / L > 0.15 else (0.45 if area > 40 else 0.2)
            for k in range(m):
                if over[k] == 0:
                    continue
                a, b = q[k], q[(k + 1) % m]
                e = (b - a) / np.linalg.norm(b - a)
                out = np.array([e[1], -e[0]])
                level = abs(np.diff(lift([a, b])[:, 2])[0]) < 0.15 * np.linalg.norm(b - a)
                a1 = a - e * (over[k - 1] if level else 0)
                b1 = b + e * (over[(k + 1) % m] if level else 0)
                A, B, C, D = lift([a1, b1, b1 + out * over[k], a1 + out * over[k]])
                Q = np.array([A, D, C, B])
                self.bag.quads("roof", *[[p] for p in Q], [uvs(Q)], col, None, n)
                drop = np.array([0, 0, 0.17])
                face = np.array([out[0], out[1], 0.0])
                self.bag.quads("atlas", [D - drop], [C - drop], [C], [D], [[SOLID[:2]] * 4], trim, [[0.8] * 4], face)
                self.bag.quads("atlas", [A - drop], [B - drop], [C - drop], [D - drop], [[SOLID[:2]] * 4], trim, [[0.5] * 4], (0, 0, -1))
        if best and plan["kind"] in ("house", "block") and plan["near"] and area > 60 and rng.random() < 0.72:
            _, poly, lift, ridge = best
            for _ in range(12):
                x0, y0, x1, y1 = poly.bounds
                p = np.array([rng.uniform(x0, x1), rng.uniform(y0, y1)])
                z = lift([p])[0, 2]
                if poly.contains(sg.Point(p).buffer(0.5)) and z > ridge - 2.0:
                    yaw = rng.uniform(0, 1.5)
                    v = rng.choice([(0.55, 0.30, 0.22), (0.50, 0.48, 0.46), (0.72, 0.70, 0.66)])
                    self.bag.box("atlas", (p[0], p[1], z - 0.6), (0.5, 0.6, ridge + 0.75 - z + 0.6), yaw, atlas.uv("attic", 8), v)
                    self.bag.box("atlas", (p[0], p[1], ridge + 0.72), (0.62, 0.72, 0.1), yaw, (SOLID[0],) * 2 + (SOLID[2],) * 2, (0.5, 0.5, 0.5))
                    break

    def parapet(self, i, ring, n, lift, plan, trim):
        """A low rim round a flat roof, so that its edge is not paper thin."""
        q = np.asarray(sg.polygon.orient(sg.Polygon(ring[:, :2])).exterior.coords)[:-1]
        for k in range(len(q)):
            a, b = q[k], q[(k + 1) % len(q)]
            L = np.linalg.norm(b - a)
            if L < 0.4:
                continue
            e = (b - a) / L
            out = np.array([e[1], -e[0]])
            if self.touching(i, (a + b) / 2 + out * 0.35):
                continue
            o = 0.12
            A, B = lift([a + out * o - e * o, b + out * o + e * o])
            A2, B2 = lift([a - out * 0.2, b - out * 0.2])
            hi, lo = np.array([0, 0, 0.28]), np.array([0, 0, -0.16])
            f = np.array([out[0], out[1], 0.0])
            self.bag.quads("atlas", [A + lo], [B + lo], [B + hi], [A + hi], [[SOLID[:2]] * 4], trim, [[0.85, 0.85, 1, 1]], f)
            self.bag.quads("atlas", [A + hi], [B + hi], [B2 + hi], [A2 + hi], [[SOLID[:2]] * 4], trim, None, (0, 0, 1))
            self.bag.quads("atlas", [B2], [A2], [A2 + hi], [B2 + hi], [[SOLID[:2]] * 4], trim, [[0.6, 0.6, 1, 1]], -f)
