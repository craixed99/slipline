"""What can be seen beyond the town: hills, and the towers of the next city, as silhouettes in the haze.

Seen from the middle of the lap, with true directions, distances and heights from the free height tiles and the map; only
stretched upwards a little, because on a phone's small picture hills look flatter than they do to the eye. The result is a
model of directions (100 m long): the game draws it as far away as the sky. Its shade says how much of its own
colour is left in the haze; the texture coordinate says which layers lie in front of others (0 = farthest).
"""
import json
import math
import os

import numpy as np
from scipy.ndimage import gaussian_filter1d

from common import PLACE, WORK, local
from mesh import Bag
from terrain import free_heights

TALLER = 1.4  # how much higher everything is shown
BANDS = [(14000, 45000), (7500, 14000), (3600, 7500), (1500, 3600)]  # distances of the layers (m), farthest first
HAZE = 15000.0  # after this distance a third of a thing's own colour is left (m)
FOREST = (0.29, 0.39, 0.45)
EARTH = 2 * 6371000 / 0.87  # the ground falls away by d^2 / EARTH, as light bends (m)
AZ = np.radians(np.arange(0, 360, 0.5))  # from east, counter-clockwise


def clear(d, most=0.62):
    return min(most, math.exp(-d / HAZE))


def corner(az, up, layer):
    """A direction as a point; up: tangent of the angle above the horizon."""
    return 100 * math.cos(az), 100 * math.sin(az), 100 * up * TALLER


def horizon(level, eye, middle=(0.0, 0.0)):
    """level: height above the sea of the game's zero; eye: height of the camera in the game; middle: where it stands."""
    bag = Bag()
    sea, mid = level + eye, np.asarray(middle, float)
    n = len(AZ)
    # everything below the horizon is haze
    ring = np.array([(math.cos(a), math.sin(a)) for a in np.r_[AZ, AZ[:1]]]) * 100
    low, zero = np.c_[ring, np.full(n + 1, -14.0)], np.c_[ring, np.zeros(n + 1)]
    lay(bag, low, zero, 0.0, 0.0, FOREST, 0)
    under = np.full(n, -1.0)
    layers = []
    for k, (d0, d1) in list(enumerate(BANDS))[::-1]:  # from near to far: what hides behind something nearer is left out
        d = np.geomspace(d0, d1, 90 if d1 < 14001 else 130)
        at = mid + np.stack([np.cos(AZ), np.sin(AZ)], -1)[:, None] * d[None, :, None]
        h = free_heights(at, 11 if d1 > 7600 else 12) + 12  # trees and houses stand on the hills
        up = (h - sea - d**2 / EARTH) / d
        i = up.argmax(1)
        top, dist = gaussian_filter1d(up.max(1), 0.7, mode="wrap"), gaussian_filter1d(d[i], 3, mode="wrap")
        layers.append((k, top, dist, top > under + 2e-4))
        under = np.maximum(under, top)
    for k, top, dist, seen in layers[::-1]:
        seen = seen | np.roll(seen, 1) | np.roll(seen, -1)
        t = np.maximum(top, 0)
        hi = np.array([corner(a, v, k) for a, v in zip(AZ, t)])
        lo = np.c_[hi[:, :2], np.zeros(n)]
        own = np.array([clear(v) for v in dist]) * np.clip(t / 0.006, 0, 1)
        j = np.flatnonzero((seen & np.roll(seen, -1)) & (np.maximum(t, np.roll(t, -1)) > 0))
        q = (j + 1) % n
        bag.quads("atlas", hi[j], hi[q], lo[q], lo[j], [[(k / 8, 0)] * 4], FOREST, np.c_[own[j], own[q], own[q] * 0.15, own[j] * 0.15], (0, 0, 1))
    towers(bag, sea, mid)
    return bag


def lay(bag, lo, hi, own_lo, own_hi, col, k):
    bag.quads("atlas", lo[:-1], lo[1:], hi[1:], hi[:-1], [[(k / 8, 0)] * 4], col, [[own_lo, own_lo, own_hi, own_hi]], (0, 0, 1))


def towers(bag, sea, mid):
    """High buildings, each side in its own light."""
    f = os.path.join(WORK, "towers.json")
    if not os.path.exists(f):
        return
    shapes = PLACE.get("towers", {})
    sun = math.radians(90 - 128)  # as in SceneLook
    todo = []
    for t in json.load(open(f)):
        ring = local(t["ring"])[:-1] - mid
        d = float(np.linalg.norm(ring.mean(0)))
        if d > 2500 and t["h"] >= 70:
            todo.append((d, ring, float(free_heights(ring.mean(0)[None] + mid, 12)[0]), t))
    for d, ring, ground, t in sorted(todo, key=lambda v: -v[0]):
        kind, k = shapes.get(t["name"] or "", ""), 1.5 + 4 * (1 - min(d, 16000) / 16000)
        if np.sum(ring[:, 0] * np.roll(ring[:, 1], -1) - ring[:, 1] * np.roll(ring[:, 0], -1)) < 0:
            ring = ring[::-1]
        c = ring.mean(0)
        up = lambda h, at=d: (ground + h - sea - at * at / EARTH) / at

        def body(r, h0, h1, narrow=1.0, bright=1.0):
            """Walls of the outline r between two heights; narrow: its size at the top."""
            for a, b in zip(r, np.roll(r, -1, 0)):
                e = b - a
                out = np.array([e[1], -e[0]]) / (np.linalg.norm(e) + 1e-9)
                if out @ (a + b) >= 0:
                    continue  # turned away from us
                lit = max(0.0, out @ (math.cos(sun), math.sin(sun)))
                col = np.clip(np.array([0.33, 0.40, 0.49]) * (0.82 + 0.9 * lit) * bright, 0, 1)
                A, B = c + (a - c) * narrow, c + (b - c) * narrow
                z = [max(0.0, up(h0)), up(h1)]
                P = [corner(math.atan2(*p[::-1]), v, k) for p, v in ((a, z[0]), (b, z[0]), (B, z[1]), (A, z[1]))]
                own = clear(d, 0.7)
                bag.quads("atlas", *[[p] for p in P], [[(k / 8, 0)] * 4], tuple(col), [[own * 0.8, own * 0.8, own, own]], (0, 0, 1))

        h = t["h"]
        ring_of = lambda r, sides=8: c + r * np.stack([np.cos(np.arange(sides) * 2 * math.pi / sides), np.sin(np.arange(sides) * 2 * math.pi / sides)], -1)
        if kind == "tv":  # a slender shaft with a pulpit and a mast
            body(ring_of(10), 0, h * 0.63, 0.7)
            body(ring_of(22), h * 0.63, h * 0.665, 1.25)
            body(ring_of(27), h * 0.665, h * 0.73, 0.75)
            body(ring_of(5), h * 0.73, h, 0.35)
        elif kind == "pyramid":
            body(ring, 0, h * 0.86)
            body(ring, h * 0.86, h, 0.02, 1.1)
        elif kind == "mast":
            body(ring, 0, h)
            body(ring_of(3.2, 5) + (ring[0] - c) * 0.35, h * 0.98, h * 1.158, 0.5)
        else:
            body(ring, 0, h)
