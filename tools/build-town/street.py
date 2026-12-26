"""On and beside the road: markings, lamps, signs, bus stops, barriers across side streets, parked cars, the level crossings."""
import math
import random

import numpy as np
import shapely
import shapely.geometry as sg
from scipy.spatial import cKDTree
from shapely import STRtree
from shapely.ops import substring

import atlas
import props
from common import PLACE
from ground import FINE
from mesh import triangulate
from regions import WALK, area, polygons, ribbon
from yards import lines

PLAIN = atlas.uv("hall", 11)[:2]
WHITE = (0.90, 0.90, 0.88)
CLOSE = WALK + 0.36  # side streets are closed this far from the asphalt of the loop (m)
ZEBRA = ("zebra", "yes", "marked")
LINE = 28.0  # metre of the lap where it starts and ends; TownRoad.Line in the game


def tags(p):
    return dict(p.get("source_tags") or [])


class Street:
    def __init__(self, bag, town, plan, solids, old_town, solid, seed=9):
        self.bag, self.town, self.plan, self.old_town, self.solid = bag, town, plan, old_town, solid
        self.line, self.loop, self.ground = town["line"], town["loop"], town["terrain"].ground
        self.p, self.h, self.half = self.loop["p"], self.loop["heading"], self.loop["half"]
        self.n = len(self.p)
        self.left = np.stack([-np.sin(self.h), np.cos(self.h)], 1)
        self.tree = cKDTree(self.p)
        self.main = town["areas"]["main"]
        self.asphalt = town["areas"]["asphalt"]
        self.street = self.asphalt.union(town["areas"]["walk"])
        shapely.prepare(self.asphalt)
        shapely.prepare(self.street)
        shapely.prepare(self.main)
        self.outline = np.array([s.outline for s in solids], object)
        self.houses = STRtree(self.outline)
        self.rng = random.Random(seed)
        self.reach = self._reach()
        self.taken = []  # places of lamps and signs
        self.mouths = self._mouths()
        self.gates, self.gate_models = [], []
        # at every place, the smallest distance along the lap to any other pass, to paint shared streets only once
        self.twin = self._twin()

    def z(self, x, y):
        return float(self.ground(np.array([x]), np.array([y]))[0])

    def _reach(self, far=13.0, step=0.2):
        """Distance from the middle of the road to the end of asphalt and pavement, to the left and right."""
        t = np.arange(0, far, step)
        out = np.zeros((2, self.n))
        for k, side in enumerate((1, -1)):
            q = self.p[:, None] + self.left[:, None] * (t * side)[None, :, None]
            inside = shapely.contains_xy(self.street, q[..., 0].ravel(), q[..., 1].ravel()).reshape(self.n, -1)
            inside[:, -1] = False
            out[k] = np.argmax(~inside, 1) * step
        return out

    def _twin(self):
        out = np.full(self.n, -1)
        for i in range(self.n):
            for j in self.tree.query_ball_point(self.p[i], 3.2):
                if min((i - j) % self.n, (j - i) % self.n) > 80:
                    out[i] = j if out[i] < 0 else min(out[i], j)
        return out

    def _mouths(self):
        """Where side streets leave the loop: (line across the mouth, class, width, name, the street's own line)."""
        ring = self.main.buffer(CLOSE).boundary.intersection(self.street)
        sides = [sg.LineString(q) for q, *_ in self.town["sides"]]
        near = STRtree(sides)
        out = []
        for g in lines(shapely.line_merge(shapely.union_all(lines(ring)))):
            if g.length < 1.3:
                continue
            m = g.interpolate(0.5, normalized=True)
            k, d = near.query_nearest(m, return_distance=True, all_matches=False)
            _, w, c, nm = self.town["sides"][k[0]]
            out.append((g, c if d[0] < 6 else "service", w, nm, sides[k[0]]))
        return out

    # ---------------------------------------------------------------- paint
    def paint(self, poly, col=WHITE, lift=0.014, shade=1.0):
        """Paint on the asphalt: a flat shape that follows the road."""
        for g in polygons(poly):
            x0, y0, x1, y1 = g.bounds
            for i in range(math.floor(x0 / FINE), math.floor(x1 / FINE) + 1):
                for j in range(math.floor(y0 / FINE), math.floor(y1 / FINE) + 1):
                    part = g if x1 - x0 < 1.2 and y1 - y0 < 1.2 else g.intersection(sg.box(i * FINE, j * FINE, (i + 1) * FINE, (j + 1) * FINE))
                    t = triangulate(part)
                    if len(t):
                        P = np.concatenate([t, (self.ground(t[..., 0], t[..., 1]) + lift)[..., None]], -1)
                        self.bag.add("asphalt", P, (t - np.floor(t.reshape(-1, 2).min(0) / 8) * 8) / 8.0, col, shade, (0, 0, 1))
                    if part is g:
                        break
                else:
                    continue
                break

    def stripe(self, a, b, off, w, col=WHITE, lift=0.014):
        """A line along the loop from metre a to b, at a distance to the left of its middle."""
        i = np.arange(a, b + 1) % self.n
        c = self.p[i] + self.left[i] * off
        if len(c) > 1:
            self.paint(sg.LineString(c).buffer(w / 2, cap_style="flat"), col, lift)

    def across(self, s, a, b, w, col=WHITE):
        """A bar across the road at metre s, from a to b metres left of the middle, w metres long."""
        i = int(round(s)) % self.n
        d = np.array([math.cos(self.h[i]), math.sin(self.h[i])])
        A, B = self.p[i] + self.left[i] * a, self.p[i] + self.left[i] * b
        self.paint(sg.Polygon([A - d * w / 2, A + d * w / 2, B + d * w / 2, B - d * w / 2]), col)

    def markings(self):
        L, rng = self.loop, self.rng
        slow = set(PLACE.get("slow", ()))  # streets in a 30 km/h zone
        zebra, lights, rails = [], [], []
        for g, p in self.town["infrastructure"]:
            c = p.get("class")
            if g.geom_type != "Point" or c not in ("crossing", "traffic_signals"):
                continue
            for s in self.passes(g, 6.0):
                t = tags(p)
                if c == "crossing" and (t.get("crossing_ref") == "zebra" or t.get("crossing:markings") in ZEBRA or t.get("crossing") == "marked"):
                    zebra.append(s)
                elif c == "traffic_signals" or t.get("crossing") == "traffic_signals":
                    lights.append(s)
        for g, _ in self.town["rails"]:
            q = self.line.intersection(g)
            for x in getattr(q, "geoms", [q]) if not q.is_empty else []:
                rails += [(s, g) for s in self.passes(x, 2.0)]
        self.zebra, self.lights, self.rails = self.unique(zebra, 9), self.unique(lights, 9), rails
        busy = np.zeros(self.n, bool)  # no centre line here
        for s in self.zebra + self.lights + [r[0] for r in rails]:
            busy[np.arange(s - 6, s + 7) % self.n] = True
        first = lambda s: self.twin[s % self.n] < 0 or self.twin[s % self.n] > s % self.n
        big = np.zeros(self.n, bool)
        for g, c, *_ in self.mouths:
            if c in ("secondary", "tertiary") and g.length > 6:
                m = g.interpolate(0.5, normalized=True)
                big[self.tree.query_ball_point((m.x, m.y), 13)] = True
        s = 0
        while s < self.n - 3:
            if L["street"][s] not in slow and not busy[s : s + 3].any() and not big[s : s + 3].any() and first(s) and first(s + 2):
                self.stripe(s, s + 3, 0, 0.13)
            s += 6
        for s in self.zebra:
            if first(s):
                w = self.half[s % self.n] - 0.45
                k = int(2 * w // 1.0)
                for j in range(k):
                    o = (j - (k - 1) / 2) * 1.0
                    self.across(s, o - 0.25, o + 0.25, 3.6)
        for s in self.lights:
            if first(s):
                w = self.half[s % self.n] - 0.35
                self.across(s - 5, -w, -0.1, 0.45)
                self.across(s + 5, 0.1, w, 0.45)
                for o in np.arange(-w, w - 0.4, 1.0):
                    self.across(s - 2, o, o + 0.5, 0.12)
                    self.across(s + 2, o, o + 0.5, 0.12)
        for s, _ in rails:
            if first(s):
                w = self.half[s % self.n] - 0.35
                self.across(s - 6, -w, -0.1, 0.45)
                self.across(s + 6, 0.1, w, 0.45)
        for s in range(0, self.n, 260):  # "30" on the road
            for t in (0, 12, -12, 24, -24, 36, -36):  # not where something else is painted
                i = np.arange(s + t - 7, s + t + 15) % self.n
                if all(L["street"][k] in slow for k in i) and not busy[i].any() and not big[i].any() and all(first(k) for k in i):
                    self.thirty(s + t)
                    break
        for g, c, w, _, own in self.mouths:  # give-way lines at the edge of the main road
            if c in ("service", "track", "footway") or g.length < 4:
                continue
            edge = self.main.buffer(0.30).boundary.intersection(self.asphalt).intersection(g.buffer(WALK + 2.0))
            for e in lines(shapely.line_merge(shapely.union_all(lines(edge)))):
                for a in np.arange(0.3, e.length - 0.4, 0.75):
                    self.paint(substring(e, a, a + 0.5).buffer(0.13, cap_style="flat"))
        for s in range(9, self.n, 31):  # manhole covers and drains
            if first(s) and not busy[s]:
                o = rng.choice((-1.6, 1.5, 0.3, -2.4, 2.3))
                c = self.p[s] + self.left[s] * o
                self.paint(sg.Point(c).buffer(0.36, 4), (0.36, 0.36, 0.37), 0.018)
                self.paint(sg.Point(c).buffer(0.29, 4), (0.27, 0.27, 0.28), 0.023)
        for s in range(3, self.n, 27):
            for side in (-1, 1):
                i = (s + 13 * (side > 0)) % self.n
                if self.reach[0 if side > 0 else 1][i] - self.half[i] < 3.3:
                    c, d = self.p[i] + self.left[i] * side * (self.half[i] - 0.2), np.array([math.cos(self.h[i]), math.sin(self.h[i])]) * 0.25
                    m = self.left[i] * 0.16
                    self.paint(sg.Polygon([c - d - m, c + d - m, c + d + m, c - d + m]), (0.20, 0.20, 0.21), 0.016)
        for _ in range(210):  # mended places
            s = rng.randrange(self.n)
            if first(s) and not busy[s]:
                a, w, o, dark = rng.uniform(2, 14), rng.choice((0.7, 1.0, 1.6, 2.2)), rng.uniform(-2.4, 2.4), rng.uniform(0.80, 0.90)
                self.stripe(s, s + int(a) + 2, o, w, tuple(v * dark for v in (0.475, 0.478, 0.485)) if rng.random() < 0.6 else (0.53, 0.53, 0.525), 0.008)

    def passes(self, g, within):
        """Places along the lap that pass the geometry closer than within, one per pass."""
        c = np.asarray(g.centroid.coords[0])
        near = sorted(self.tree.query_ball_point(c, within + 6))
        out, run = [], []
        for i in near + [10**9]:
            if run and i - run[-1] > 40:
                d = np.linalg.norm(self.p[run] - c, axis=1)
                if d.min() < within:
                    out.append(int(run[int(np.argmin(d))]))
                run = []
            run.append(i)
        return out

    def unique(self, places, apart):
        out = []
        for s in sorted(places):
            if all(np.hypot(*(self.p[s] - self.p[q])) > apart or abs(s - q) > 80 for q in out):
                out.append(s)
        return out

    def thirty(self, s):
        """A large 30 on the right half, stretched for the driver's view."""
        t = np.linspace(0, 2 * math.pi, 25)
        zero = sg.LineString(np.stack([0.42 + 0.24 * np.cos(t), 0.5 + 0.42 * np.sin(t)], -1)).buffer(0.085, cap_style="flat")
        up = np.linspace(math.radians(150), math.radians(-90), 14)
        lo = np.linspace(math.radians(90), math.radians(-150), 14)
        three = shapely.union_all([sg.LineString(np.stack([-0.42 + 0.22 * np.cos(a), y + 0.22 * np.sin(a)], -1)).buffer(0.085, cap_style="flat") for a, y in ((up, 0.72), (lo, 0.28))])
        i = (s + 3) % self.n
        d = np.array([math.cos(self.h[i]), math.sin(self.h[i])])
        r = -self.left[i]
        at = self.p[i] + r * self.half[i] * 0.5
        for g in (zero, three):
            self.paint(shapely.transform(g, lambda c: at + np.outer(c[:, 0], r) * 1.25 + np.outer(c[:, 1], d) * 3.4))

    # ---------------------------------------------------------------- things
    def put(self, thing, xy, yaw, solid=0.0, lift=0.1):
        props.stamp(self.bag, thing, (xy[0], xy[1], self.z(*xy) + lift), yaw)
        if solid:
            self.solid.append(sg.Point(xy).buffer(solid, 3))

    def beside(self, s, side, inside=0.12, room=4.4):
        """The outer edge of the pavement at metre s: (position, True if there is one and nothing stands there)."""
        i = int(s) % self.n
        r = self.reach[0 if side > 0 else 1][i]
        q = self.p[i] + self.left[i] * side * (r - inside)
        ok = r - self.half[i] < room and all((q[0] - x) ** 2 + (q[1] - y) ** 2 > d * d for x, y, d in self.taken)
        ok = ok and not any(g.distance(sg.Point(q)) < 0.4 for g in self.plan.path.g[self.plan.path.tree.query(sg.Point(q).buffer(0.5))])
        return q, ok

    def place(self, thing, s, side, turn=0.0, inside=0.12, keep=3.0, solid=0.06, tries=(0, 2, -2, 4, -4, 6, -6)):
        """Stand a thing at the edge of the pavement; it faces drivers coming along the loop."""
        for t in tries:
            q, ok = self.beside(s + t, side, inside)
            if ok:
                self.put(thing, q, self.h[int(s + t) % self.n] + turn, solid)
                self.taken.append((q[0], q[1], keep))
                return q
        return None

    def start(self):
        """The line where the lap starts and ends, and the gantry above it."""
        i = int(LINE)
        t = LINE - i
        at = self.p[i] * (1 - t) + self.p[i + 1] * t
        d = np.array([math.cos(self.h[i]), math.sin(self.h[i])])
        half, a = self.half[i] - 0.1, self.left[i]
        k = round(half * 2 / 0.5)
        w = half * 2 / k
        for r in range(2):
            for q in range(k):
                c = at + d * (r - 1) * 0.5 + a * (half - (q + 1) * w)
                self.paint(sg.Polygon([c, c + d * 0.5, c + d * 0.5 + a * w, c + a * w]), WHITE if (r + q) % 2 else (0.07, 0.07, 0.075), 0.018)
        z = self.z(*at)
        side = [min(self.reach[j][i] - 0.35, self.half[i] + 3.2) for j in (0, 1)]
        foot = [at + a * side[0], at - a * side[1]]
        props.stamp(self.bag, props.gantry(*side, *(self.z(*f) + 0.1 - z for f in foot)), (*at, z), self.h[i])
        for f in foot:
            self.solid.append(sg.Point(f).buffer(0.36, 3))
            self.taken.append((*f, 4.0))

    def furniture(self):
        L, rng = self.loop, self.rng
        self.start()
        # the level crossings
        for s, g in self.rails:
            i = s % self.n
            for turn, back in ((0.0, -1), (math.pi, 1)):
                if self.twin[i] >= 0 and turn:
                    continue
                for side, kind in (((-1 if not turn else 1), "crossing"), ((-1 if not turn else 1), "openbar"), ((1 if not turn else -1), "openbar")):
                    self.place(props.sign(kind), s + back * (6.0 if kind == "crossing" else 4.8), side, turn, 0.3, 0.4, 0.12)
        # signs
        slow = set(PLACE.get("slow", ()))  # streets in a 30 km/h zone
        on = np.array([n in slow for n in L["street"]])
        for s in np.flatnonzero(on & ~np.roll(on, 1)):
            self.place(props.sign("zone30"), s + 8, -1)
        for s in np.flatnonzero(~on & np.roll(on, 1)):
            self.place(props.sign("zone30"), s - 8, 1, math.pi)
        for s in self.lights:
            for side, turn, t in ((-1, 0, -5.5), (1, 0, -5.5), (1, math.pi, 5.5), (-1, math.pi, 5.5)):
                self.place(props.sign("lights"), s + t, side, turn, 0.22, 1.0, 0.08)
        for g, p in self.town["infrastructure"]:
            c = p.get("class")
            if g.geom_type != "Point" or c not in ("bus_stop", "bench", "waste_basket", "post_box"):
                continue
            for s in self.passes(g, 11.0)[:1]:
                side = 1 if (np.array(g.coords[0]) - self.p[s]) @ self.left[s] > 0 else -1
                if c == "bus_stop":
                    self.place(props.sign("busstop"), s, side, 0 if side < 0 else math.pi, 0.45, 1.2)
                    self.place(props.box("bin"), s + 2 * side, side, 0, 0.25, 0.8)
                    if tags(p).get("shelter") == "yes" or tags(p).get("covered") == "yes":
                        self.shelter(s, side)
                    elif tags(p).get("bench") == "yes":
                        self.place(props.bench(), s - 3 * side, side, math.pi if side > 0 else 0, 0.35, 1.6, 0.3)
                elif c == "bench":
                    self.place(props.bench(), s, side, math.pi if side > 0 else 0, 0.35, 1.6, 0.3)
                elif c == "waste_basket":
                    self.place(props.box("bin"), s, side, 0, 0.25)
                else:
                    self.place(props.box("post"), s, side, side * math.pi / 2, 0.35, 1.5, 0.25)
        for g, c, w, nm, own in self.mouths:  # priority signs before the larger junctions
            if c in ("secondary", "tertiary", "residential", "unclassified") and g.length > 5:
                m = g.interpolate(0.5, normalized=True)
                for s in self.passes(m, 12.0):
                    if not on[s] and rng.random() < 0.6:
                        self.place(props.sign("priority"), s - 14, -1, 0, 0.12, 30.0)
        for k in range(34):  # grey cabinets
            self.place(props.box("power"), rng.randrange(self.n), rng.choice((-1, 1)), math.pi / 2 * 0, 0.24, 3.0, 0.4)
        # arrow boards outside of corners
        turn = np.convolve(np.r_[L["k"][-20:], L["k"], L["k"][:20]], np.ones(41), "same")[20:-20]
        s = 0
        while s < self.n:
            if abs(turn[s]) > math.radians(43):
                e = s
                while e < self.n - 1 and abs(turn[e]) > math.radians(43) and turn[e] * turn[s] > 0:
                    e += 1
                peak = s + int(np.argmax(np.abs(turn[s : e + 1])))
                side = -1 if turn[peak] > 0 else 1
                kind = "left" if turn[peak] > 0 else "right"
                for t in (-9, -2, 5, 12):
                    i = (peak + t) % self.n
                    see = self.h[(peak + t - 15) % self.n]
                    q, ok = self.beside(i, side, 0.30, 3.6)
                    if ok:
                        self.put(props.sign(kind), q, see, 0.35)
                        self.taken.append((*q, 2.5))
                s = e + 25
            else:
                s += 1
        self.place(props.sign("town"), self.entrance(), -1, 0, 0.3, 6.0, 0.1)
        # street lamps, on alternating sides
        side, s, last = 1, 6, []
        while s < self.n:
            for t in (0, 3, -3, 6, -6, 9):
                i = (s + t) % self.n
                q, ok = self.beside(i, side, 0.10)
                if ok and all((q[0] - x) ** 2 + (q[1] - y) ** 2 > 21**2 for x, y in last[:]):
                    old = self.old_town.contains(sg.Point(q))
                    self.put(props.lamp(old), q, self.h[i] + (math.pi if side > 0 else 0), 0.07)
                    last.append(q)
                    self.taken.append((*q, 1.2))
                    side = -side
                    break
            s += 29

    def entrance(self, near=70.0):
        """The metre at which the loop comes from the longest stretch without houses back into the town."""
        near = np.array([len(self.houses.query(sg.Point(q).buffer(near))) for q in self.p[::10]])
        open_ = np.r_[near < 8, near < 8]
        best, run = (0, 0), 0
        for k, o in enumerate(open_):
            run = run + 1 if o else 0
            best = max(best, (run, k))
        return (best[1] * 10 + 10) % self.n

    def shelter(self, s, side):
        for t in (3, -3, 5, -5, 7):
            i = (s + t) % self.n
            r = self.reach[0 if side > 0 else 1][i]
            c = self.p[i] + self.left[i] * side * (r + 0.95)
            yaw = self.h[i] + (math.pi if side > 0 else 0)
            foot = shapely.transform(sg.box(-2.2, -0.85, 2.2, 0.85), lambda q: q @ np.array([[math.cos(yaw), math.sin(yaw)], [-math.sin(yaw), math.cos(yaw)]]) + c)
            if r - self.half[i] < 3.4 and not len(self.houses.query(foot.buffer(0.3), predicate="intersects")) and not any(foot.intersects(g) for g in self.plan.path.g[self.plan.path.tree.query(foot)]):
                self.put(props.shelter(), c, yaw, 0.0, 0.12)
                self.solid.append(foot)
                self.plan.openings.append(foot.buffer(0.35))
                return

    # ---------------------------------------------------------------- barriers
    def fence_off(self, g, kind, bag, origin=(0, 0, 0), arrow="", solid=True):
        """Close a line with barriers. The elements face the loop."""
        see = {"atlas": "barrier"}  # the camera sees through them when they stand between it and the car
        n = max(1, round(g.length / 2.05))
        w = g.length / n
        o = np.asarray(origin, float)
        for k in range(n):
            a, b = (np.asarray(g.interpolate(t * w).coords[0]) for t in (k, k + 1))
            m = (a + b) / 2
            d = (b - a) / (np.linalg.norm(b - a) + 1e-9)
            away = np.array([-d[1], d[0]])  # the way a driver looks when he comes from the loop
            i = self.tree.query(m)[1]
            if away @ (m - self.p[i]) < 0:
                away = -away
            yaw = math.atan2(away[1], away[0])
            z = self.z(*m)
            size = np.linalg.norm(b - a)
            at = np.array([m[0], m[1], z]) - o
            if kind == "gate":
                props.stamp(bag, self.gate_panel(round(size, 1)), at, yaw, instead=see)
            elif kind == "bar":
                props.stamp(bag, self.bar(round(size, 1)), at, yaw, instead=see)
            else:
                props.stamp(bag, props.barrier(round(size, 1)), at, yaw, instead=see)
        if arrow:
            m = np.asarray(g.interpolate(0.5, normalized=True).coords[0])
            i = self.tree.query(m)[1]
            for t in (-1.6, -0.55, 0.5, 1.55) if g.length > 5 else (-0.5, 0.55):
                q = np.asarray(g.interpolate(g.length / 2 + t).coords[0])
                yaw = arrow[1]
                q = q + np.array([math.cos(yaw), math.sin(yaw)]) * 0.45
                b = props.Bag()
                props.board(b, (0, 0, 1.72), (1.0, 0.72), atlas.uv("sign", 0 if arrow[0] == "left" else 1))
                props.tube(b, [(0.05, 0, 0), (0.05, 0, 2.05)], 0.035, props.STEEL, 5)
                props.stamp(bag, b, np.array([q[0], q[1], self.z(*q)]) - o, yaw, instead=see)
        if solid:
            self.solid.append(g.buffer(0.15, cap_style="flat"))

    _panels = {}

    def gate_panel(self, w):
        if w not in self._panels:
            b = props.Bag()
            u0, v0, u1, v1 = props.cell("railing")
            c = (0.30, 0.34, 0.33)
            b.quads("leaf", [(0, w / 2 - 0.06, 0.08)], [(0, -w / 2 + 0.06, 0.08)], [(0, -w / 2 + 0.06, 1.28)], [(0, w / 2 - 0.06, 1.28)], [[(u0, v0), (u1, v0), (u1, v1), (u0, v1)]], c, None, (-1, 0, 0))
            for y in (-w / 2, w / 2):
                b.box("atlas", (0, y, 0), (0.09, 0.09, 1.36), 0, PLAIN * 2, (0.24, 0.27, 0.26))
            self._panels[w] = b
        return self._panels[w]

    def bar(self, w):
        k = ("bar", w)
        if k not in self._panels:
            b = props.Bag()
            for i in range(4):
                y0, y1 = -w / 2 + w * i / 4, -w / 2 + w * (i + 1) / 4
                props.tube(b, [(0, y0, 0.92), (0, y1, 0.92)], 0.05, (0.80, 0.12, 0.13) if i % 2 else (0.95, 0.95, 0.94), 6, cap=False)
            for y in (-w / 2, w / 2):
                b.box("atlas", (0, y, 0), (0.11, 0.11, 1.0), 0, PLAIN * 2, (0.42, 0.30, 0.20))
            self._panels[k] = b
        return self._panels[k]

    def arrow_for(self, m, along):
        """(left or right, heading of the approaching driver) if a street goes on straight where the loop turns off."""
        for s in self.passes(sg.Point(m), 13.0):
            a, b = self.h[(s - 16) % self.n], self.h[(s + 16) % self.n]
            t = math.remainder(b - a, 2 * math.pi)
            if abs(t) > math.radians(28) and math.cos(math.remainder(along - a, 2 * math.pi)) > 0.55:
                return ("left" if t > 0 else "right"), a
        return ""

    def close(self):
        """Barriers across all side streets, and those at the forks of the loop that change while driving."""
        for g, c, w, nm, own in self.mouths:
            m = np.asarray(g.interpolate(0.5, normalized=True).coords[0])
            i = self.tree.query(m)[1]
            away = math.atan2(*(m - self.p[i])[::-1])
            kind = "gate" if c == "service" and g.length < 9 else "bar" if c == "track" else "barrier"
            self.fence_off(g, kind, self.bag, arrow=self.arrow_for(m, away) if kind == "barrier" else "")
        shared = self.twin >= 0
        flips = np.flatnonzero(np.diff(np.r_[shared[-1], shared].astype(int)))
        places = []
        for s in flips:  # both ends of every shared stretch; neighbours belong to the same fork
            if not places or s - places[-1][-1] > 40:
                places.append([s])
            else:
                places[-1].append(s)
        static = [g[0].buffer(0.5) for g in self.mouths]
        for f in places:
            s = int(np.mean(f))
            i = np.arange(s - 90, s + 91) % self.n
            own = ribbon_open(self.p[i], self.half[i])
            ring = own.buffer(CLOSE, cap_style="flat").boundary.intersection(self.street)
            caps = [sg.Point(self.p[i[0]]).buffer(16), sg.Point(self.p[i[-1]]).buffer(16)]
            for g in lines(shapely.line_merge(shapely.union_all(lines(ring.difference(shapely.union_all(static + caps)))))):
                if g.length < 3.0:
                    continue
                m = np.asarray(g.interpolate(0.5, normalized=True).coords[0])
                k = i[np.argmin(((self.p[i] - m) ** 2).sum(1))]
                away = math.atan2(*(m - self.p[k])[::-1])
                bag = props.Bag()
                at = np.array([m[0], m[1], self.z(*m)])
                a, b = self.h[i[0] if False else (s - 25) % self.n], self.h[(s + 25) % self.n]
                t = math.remainder(b - a, 2 * math.pi)
                arrow = (("left" if t > 0 else "right"), a) if abs(t) > math.radians(20) and math.cos(math.remainder(away - a, 2 * math.pi)) > 0.4 else ""
                self.fence_off(g, "barrier", bag, at, arrow, solid=False)
                self.gate_models.append(bag)
                self.gates.append(dict(at=at, start=s - 250, end=s + 70, line=g))

    # ---------------------------------------------------------------- parked cars
    def parked(self):
        rng = self.rng
        spots = []
        for p, n, kind, length in self.plan.ways:
            if kind != "shop" and length > 5.8 and rng.random() < (0.42 if kind == "garage" else 0.16):
                spots.append((np.asarray(p) + n * (0.7 + 2.35 + rng.uniform(0, max(0, length - 6.2))), math.atan2(n[1], n[0]) + (math.pi if rng.random() < 0.35 else 0)))
        closed = shapely.union_all([g[0].buffer(5.0) for g in self.mouths])
        mine = self.main.buffer(WALK + 3.5)
        for q, w, c, _ in self.town["sides"]:
            g = sg.LineString(q)
            if w < 4.7 or c in ("service", "track") or self.line.distance(g) > 50:
                continue
            side = rng.choice((-1, 1))
            others = [sg.LineString(o).buffer(v / 2 + 2.5) for o, v, *_ in self.town["sides"] if o is not q and g.distance(sg.LineString(o)) < 3]
            block = shapely.union_all([closed, mine] + others)
            for s in np.arange(4.0, g.length - 3, 6.1):
                a, b = np.asarray(g.interpolate(s - 1).coords[0]), np.asarray(g.interpolate(s + 1).coords[0])
                d = (b - a) / (np.linalg.norm(b - a) + 1e-9)
                m = (a + b) / 2 + np.array([-d[1], d[0]]) * side * (w / 2 - 0.98)
                if rng.random() < 0.55 and self.line.distance(sg.Point(m)) < 62 and not block.intersects(sg.Point(m).buffer(1.5)):
                    if not len(self.plan.path.tree.query(sg.Point(m).buffer(2.8), predicate="intersects")):
                        spots.append((m, math.atan2(d[1], d[0]) + (0 if side < 0 else math.pi)))
        for lot in self.plan.lot.g:
            if self.line.distance(lot) > 55 or lot.area < 90:
                continue
            r = np.asarray(lot.minimum_rotated_rectangle.exterior.coords)
            e = r[1] - r[0] if np.linalg.norm(r[1] - r[0]) > np.linalg.norm(r[2] - r[1]) else r[2] - r[1]
            a = math.atan2(e[1], e[0])
            u, v = np.array([math.cos(a), math.sin(a)]), np.array([-math.sin(a), math.cos(a)])
            c = r[:4].mean(0)
            inner = lot.buffer(-1.0)
            wide = max(np.linalg.norm(r[1] - r[0]), np.linalg.norm(r[2] - r[1])) / 2
            deep = min(np.linalg.norm(r[1] - r[0]), np.linalg.norm(r[2] - r[1])) / 2
            rows = [-deep + 2.8] + ([deep - 2.8] if deep > 5.5 else [])
            t = -deep + 2.8 + 11.0
            while t < deep - 8:
                rows += [t, t + 5.0]
                t += 16.0
            for y in rows:
                for x in np.arange(-wide + 1.4, wide - 1.2, 2.55):
                    m = c + u * x + v * y
                    if inner.contains(sg.Point(m)) and self.line.distance(sg.Point(m)) < 62:
                        if rng.random() < 0.5:
                            spots.append((m, a + math.pi / 2 * rng.choice((-1, 1))))
                        for k in (-1.27, 1.27):
                            q = m + u * k
                            self.paint(sg.LineString([q - v * 2.4, q + v * 2.4]).buffer(0.05, cap_style="flat"), lift=0.12 + 0.014)
        done, count = [], 0
        colours = [c for c, _ in props.PAINTS]
        weight = [k for _, k in props.PAINTS]
        street = self.street
        for m, yaw in spots:
            kind = rng.choices(("hatch", "sedan", "estate", "van"), (42, 22, 28, 8))[0]
            L, W = props.CARS[kind][:2]
            foot = shapely.transform(sg.box(-L / 2, -W / 2, L / 2, W / 2), lambda q: q @ np.array([[math.cos(yaw), math.sin(yaw)], [-math.sin(yaw), math.cos(yaw)]]) + m)
            if mine.intersects(foot) or len(self.houses.query(foot.buffer(0.25), predicate="intersects")) or any(foot.intersects(g) for g in done[-400:]):
                continue
            z = [self.z(*(m + np.array([math.cos(yaw), math.sin(yaw)]) * k)) for k in (-1.3, 1.3)]
            up = 0.0 if shapely.contains_xy(self.asphalt, *m) else 0.12
            thing = props.car(kind, rng.choices(colours, weight)[0])
            tilt = props.Bag()
            for mat, parts in thing.parts.items():  # follow the slope
                for p in parts:
                    q = p.copy()
                    q[..., 2] += q[..., 0] * (z[1] - z[0]) / 2.6
                    tilt.parts[mat].append(q)
            props.stamp(self.bag, tilt, (m[0], m[1], sum(z) / 2 + up), yaw)
            done.append(foot)
            count += 1
        self.solid += done
        return count

    def tracks(self):
        """Rails and sleepers, flush with the road where they cross it."""
        for g, _ in self.town["rails"]:
            c = np.asarray(shapely.segmentize(g, 4.0).coords)
            for off in (-0.7175, 0.7175):
                r = sg.LineString(c).parallel_offset(abs(off), "left" if off > 0 else "right")
                q = np.asarray(shapely.segmentize(r, 4.0).coords)[:, :2]
                q = q[shapely.distance(self.line, shapely.points(q)) < 330]
                if len(q) < 2:
                    continue
                on = shapely.contains_xy(self.street.buffer(0.5), q[:, 0], q[:, 1])
                z = self.ground(q[:, 0], q[:, 1]) + np.where(on, -0.13, 0.10)
                for a in range(0, len(q) - 1, 40):
                    b = min(len(q), a + 41)
                    self.bag.extrude("atlas", q[a:b], z[a:b], [(0.036, 0, 0, 0.5), (0.036, 0.14, 0, 0.8), (-0.036, 0.14, 0, 0.8), (-0.036, 0, 0, 0.5)], 3.0, (0.52, 0.46, 0.42), PLAIN, False)
            line = sg.LineString(c)
            for part in lines(line.intersection(self.asphalt.intersection(self.line.buffer(60)))):  # panels and grooves in the road
                self.paint(part.buffer(1.34, cap_style="flat").intersection(self.asphalt), (0.42, 0.42, 0.43), 0.009)
                for off in (-0.7175, 0.7175):
                    r = part.parallel_offset(abs(off), "left" if off > 0 else "right")
                    self.paint(r.buffer(0.09, cap_style="flat").intersection(self.asphalt), (0.17, 0.17, 0.18), 0.016)
                    self.paint(r.buffer(0.034, cap_style="flat").intersection(self.asphalt), (0.95, 0.94, 0.92), 0.026)
            for s in np.arange(0, line.length, 0.65):
                p = line.interpolate(s)
                if self.line.distance(p) > 70 or shapely.contains_xy(self.street, p.x, p.y):
                    continue
                q = line.interpolate(min(line.length, s + 0.1))
                self.bag.box("atlas", (p.x, p.y, self.z(p.x, p.y) + 0.07), (0.26, 2.6, 0.12), math.atan2(q.y - p.y, q.x - p.x), PLAIN * 2, (0.44, 0.41, 0.38))


def ribbon_open(line, half):
    d = np.gradient(line, axis=0)
    n = np.stack([-d[:, 1], d[:, 0]], 1) / np.linalg.norm(d, axis=1)[:, None]
    out = [sg.Polygon(np.vstack([line[a : a + 22] + n[a : a + 22] * half[a : a + 22, None], (line[a : a + 22] - n[a : a + 22] * half[a : a + 22, None])[::-1]])).buffer(0) for a in range(0, len(line) - 1, 20)]
    return shapely.union_all(out)
