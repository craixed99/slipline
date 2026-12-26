"""The streets: the closed loop that is driven, and all the others around it.

The loop follows real streets (shortest way through the waypoints of place.json). Real junctions are too tight for a
drifting car, so its line is the closest one to the street whose corners have at least MIN_RADIUS.
"""
import heapq
import math
from collections import defaultdict

import numpy as np
import shapely
import shapely.geometry as sg
from scipy.ndimage import gaussian_filter1d, maximum_filter1d
from scipy.optimize import least_squares
from scipy.spatial import cKDTree

from common import PLACE, features, local, name, smoothstep

HALF = 4.1  # half width of the loop (m); the game's other roads have 3.7, but no walls so close
CORNER_HALF = 5.1  # in tight corners
MIN_RADIUS, WIDE_RADIUS = 25.0, 30.0  # smallest corner radius (m), and where the road turns back on itself
EASE = 70  # a corner may change the line this far before and after it (m)
WIDTH = {
    "motorway": 11.0, "trunk": 8.0, "primary": 7.5, "secondary": 7.0, "tertiary": 6.4, "residential": 5.4,
    "unclassified": 5.8, "living_street": 4.8, "pedestrian": 4.5, "service": 3.6, "track": 2.8,
}
THROUGH = {"secondary", "tertiary", "residential", "unclassified", "living_street"}


def _segments():
    for g, p in features("segment"):
        if p.get("subtype") == "road" and p.get("class") in WIDTH and g.geom_type == "LineString":
            yield np.round(np.array(g.coords), 2), p


def shortest_loop():
    """The loop along real street lines, as a list of points (first = last) and the street name of each step."""
    graph = defaultdict(list)
    for c, p in _segments():
        if p["class"] not in THROUGH:
            continue
        for a, b in zip(map(tuple, c), map(tuple, c[1:])):
            d = math.dist(a, b)
            graph[a].append((b, d, name(p)))
            graph[b].append((a, d, name(p)))
    nodes = np.array(list(graph))
    way = [tuple(nodes[np.argmin(((nodes - q) ** 2).sum(1))]) for q in local(PLACE["loop"])]
    line, names = [way[0]], []
    for a, b in zip(way, way[1:] + way[:1]):
        dist, back, heap = {a: 0.0}, {}, [(0.0, a)]
        while heap:
            d, u = heapq.heappop(heap)
            if u == b:
                break
            if d > dist[u]:
                continue
            for v, w, n in graph[u]:
                if d + w < dist.get(v, 1e18):
                    dist[v] = d + w
                    back[v] = (u, n)
                    heapq.heappush(heap, (d + w, v))
        leg, u = [], b
        while u != a:
            leg.append((u, back[u][1]))
            u = back[u][0]
        for u, n in reversed(leg):
            line.append(u)
            names.append(n)
    return np.array(line), names


def _resample(p, step):
    """Closed curve p (without repeated end point) at even spacing close to step."""
    q = np.vstack([p, p[:1]])
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]
    n = int(round(s[-1] / step))
    t = np.arange(n) * s[-1] / n
    return np.stack([np.interp(t, s, q[:, j]) for j in (0, 1)], 1)


def curvature(p, step):
    d = (np.roll(p, -1, 0) - np.roll(p, 1, 0)) / 2
    h = np.unwrap(np.arctan2(d[:, 1], d[:, 0]))
    turn = np.r_[np.diff(h), 0]
    turn[-1] = (h[0] - h[-1] + math.pi) % (2 * math.pi) - math.pi
    return h, (turn + np.roll(turn, 1)) / 2 / step


def _along(line, q, start, window):
    """Closest points on the closed polyline, looking only near the given positions along it (it passes some streets twice)."""
    n, k = len(line), np.arange(-window, window + 1)
    idx = (start[:, None] + k) % n
    i = np.argmin(((line[idx] - q[:, None]) ** 2).sum(-1), 1)
    return (start + k[i]) % n


def _fit(ref, a, count, radius):
    """Replace ref[a : a + count] (0.5 m apart) by the curve closest to it with |curvature| < 1/radius.

    The unknowns are the curvature every 2 m and the length; position and direction follow by adding up. Changes of
    curvature cost too, so corners open and close gradually. Before a corner the line swings out, as a driver would.
    """
    n = len(ref)
    part = ref[(a + np.arange(count + 1)) % n]
    tangent = ref[(a + 2) % n] - ref[(a - 2) % n]
    th0 = math.atan2(tangent[1], tangent[0])
    tangent = ref[(a + count + 2) % n] - ref[(a + count - 2) % n]
    d = np.diff(part[::4], axis=0)
    m = len(d)
    h = np.linalg.norm(d, axis=1).mean()
    head = np.unwrap(np.r_[th0, np.arctan2(d[:, 1], d[:, 0]), math.atan2(tangent[1], tangent[0])])
    k = gaussian_filter1d((head[2:] - head[:-2]) / 2 / h, 5)
    limit = 1 / radius[(a + 4 * np.arange(m)) % n]
    lower = np.tril(np.ones((m, m)), -1) + 0.5 * np.eye(m)

    def path(v):
        th = th0 + v[-1] * (lower @ v[:-1])
        c, s = np.cos(th), np.sin(th)
        return part[0] + v[-1] * np.cumsum(np.stack([c, s], 1), 0), th, c, s

    def residual(v):
        p, th, _, _ = path(v)
        near = part[np.argmin(((p[:, None] - part) ** 2).sum(-1), 1)]
        end = np.r_[(p[-1] - part[-1]) * 30, (th0 + v[-1] * v[:-1].sum() - head[-1]) * 1500]
        return np.r_[(p - near).T.ravel(), np.diff(v[:-1]) * 220 / h, v[0] * 100, v[m - 1] * 100, end]

    def jacobian(v):
        _, th, c, s = path(v)
        dth = np.c_[v[-1] * lower, lower @ v[:-1]]
        dx = v[-1] * np.cumsum(-s[:, None] * dth, 0)
        dy = v[-1] * np.cumsum(c[:, None] * dth, 0)
        dx[:, -1] += np.cumsum(c)
        dy[:, -1] += np.cumsum(s)
        dk = np.zeros((m + 1, m + 1))
        dk[np.arange(m - 1), np.arange(m - 1)] = -220 / h
        dk[np.arange(m - 1), np.arange(1, m)] = 220 / h
        dk[m - 1, 0] = dk[m, m - 1] = 100
        end = np.stack([dx[-1] * 30, dy[-1] * 30, np.r_[np.full(m, v[-1]), v[:-1].sum()] * 1500])
        return np.vstack([dx, dy, dk, end])

    box = np.r_[limit, 3.0]
    v = least_squares(residual, np.r_[np.clip(k, -limit * 0.98, limit * 0.98), h], jacobian, bounds=(np.r_[-limit, 1.0], box), max_nfev=300).x
    return np.vstack([part[:1], path(v)[0]])


def loop_line():
    """The driven line, one point per metre: the smoothed street line, with every too tight corner eased by _fit."""
    raw, names = shortest_loop()
    street = _resample(raw[:-1], 0.5)
    ref = _resample(gaussian_filter1d(street, 8, axis=0, mode="wrap"), 0.5)
    n = len(ref)
    _, k = curvature(ref, 0.5)
    turn = np.abs(np.convolve(np.r_[k[-60:], k, k[:60]], np.ones(121), "same")[60:-60]) * 0.5
    radius = MIN_RADIUS + (WIDE_RADIUS - MIN_RADIUS) * smoothstep((turn - math.radians(95)) / math.radians(30))
    radius = maximum_filter1d(radius, 160, mode="wrap")
    tight = maximum_filter1d((np.abs(k) > 0.9 / radius).astype(int), 2 * EASE * 2 + 1, mode="wrap")
    first = int(np.flatnonzero(tight == 0)[0])  # start outside of any corner
    flag = np.roll(tight, -first)
    edge = np.flatnonzero(np.diff(np.r_[0, flag, 0]))
    out, at = [], 0
    for a, b in zip(edge[::2], edge[1::2]):
        b = a + (b - a) // 4 * 4
        out.append(ref[(first + np.arange(at, a)) % n])
        out.append(_fit(ref, first + a, b - a, radius)[:-1])
        at = b
    out.append(ref[(first + np.arange(at, n)) % n])
    q = np.vstack(out)
    q = np.roll(q, -int(np.argmin(((q - street[0]) ** 2).sum(1))), 0)
    q = _resample(gaussian_filter1d(_resample(q, 1.0), 2.0, axis=0, mode="wrap"), 1.0)
    start = int(PLACE.get("start", 0))  # the lap begins this many metres after the first waypoint
    q = np.roll(q, -start, 0)
    hd, c = curvature(q, 1.0)
    c = gaussian_filter1d(c, 1.5, mode="wrap")
    corner = gaussian_filter1d((np.abs(c) > 1 / 48).astype(float), 9, mode="wrap")
    half = HALF + (CORNER_HALF - HALF) * np.clip(corner * 1.35, 0, 1)
    at = _along(street, q, np.round((np.arange(len(q)) + start) % len(q) * len(street) / len(q)).astype(int) % len(street), 200)
    s_raw = np.r_[0, np.cumsum(np.linalg.norm(np.diff(raw, axis=0), axis=1))]
    seg = np.clip(np.searchsorted(s_raw, at * s_raw[-1] / len(street), side="right") - 1, 0, len(names) - 1)
    away = ((q - street[at]) ** 2).sum(1) ** 0.5
    return dict(p=q, heading=hd, k=c, half=half, raw=raw, street=[names[i] for i in seg], off=away)


def side_streets(loop, reach=420.0):
    """Every other street near the loop: (points every 2 m, width, class, name). They are joined to the loop."""
    raw = sg.LineString(loop["raw"])
    shapely.prepare(raw)
    tree = cKDTree(loop["p"])
    groups = defaultdict(list)
    for c, p in _segments():
        line = sg.LineString(c)
        if line.distance(raw) > reach:
            continue
        rest = line.difference(raw.buffer(0.3, cap_style="flat"))
        for part in getattr(rest, "geoms", [rest]):
            if part.geom_type == "LineString" and part.length > 3:
                groups[p["class"], name(p)].append(part)
    out = []
    for (cls, nm), parts in groups.items():
        merged = shapely.line_merge(sg.MultiLineString(parts)) if len(parts) > 1 else parts[0]
        for g in getattr(merged, "geoms", [merged]):
            if g.length < (18 if cls == "service" else 6):
                continue
            c = np.array(g.coords)
            for end in (0, -1):  # an end on the loop's real line: go on to the smoothed one
                if raw.distance(sg.Point(c[end])) < 0.6:
                    d, i = tree.query(c[end])
                    if d > 0.8:
                        c = np.vstack([loop["p"][i], c]) if end == 0 else np.vstack([c, loop["p"][i]])
            g = sg.LineString(c)
            m = max(3, int(g.length / 2) + 1)
            q = np.array([g.interpolate(t, normalized=True).coords[0] for t in np.linspace(0, 1, m)])
            if m > 8:
                s = gaussian_filter1d(q, 1.6, axis=0, mode="nearest")
                s[0], s[-1] = q[0], q[-1]
                q = s
            out.append((q, WIDTH[cls], cls, nm))
    return out


if __name__ == "__main__":
    lp = loop_line()
    r = 1 / np.maximum(np.abs(lp["k"]), 1e-6)
    print("loop %d m | tightest radius %.1f m | distance from the real street line: mean %.2f m, max %.1f m" % (len(lp["p"]), r.min(), lp["off"].mean(), lp["off"].max()))
    i = 0
    while i < len(r):  # corners
        if r[i] < 70:
            j = i
            while j < len(r) and r[j] < 70:
                j += 1
            turn = math.degrees(lp["k"][i:j].sum())
            if abs(turn) > 12:
                print("  corner at %4d m: %4.0f deg %s radius %3.0f m, off the street by up to %4.1f m, %s" % (i, abs(turn), "left, " if turn > 0 else "right,", r[i:j].min(), lp["off"][max(0, i - 40) : j + 40].max(), lp["street"][i]))
            i = j
        i += 1
    print("side streets:", len(side_streets(lp)))
