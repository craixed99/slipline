"""Tree models (trunk and crowns made of leaf cards, 1 unit high) and where trees grow.

Crowns are shaded softly: the normals point away from the middle of the crown, not away from the single card.
"""
import math

import numpy as np
import shapely
import shapely.geometry as sg

from mesh import Bag
from props import tube
from textures import cell

KINDS = ["round", "oval", "small", "blossom", "conifer", "column", "bush"]
WIDTH = {"round": 0.74, "oval": 0.52, "small": 0.86, "blossom": 0.86, "conifer": 0.42, "column": 0.20, "bush": 1.25}  # crown width for a height of 1
GREENS = {  # colours of the leaves (they multiply the light texture)
    "round": [(0.42, 0.56, 0.22), (0.36, 0.50, 0.20), (0.50, 0.60, 0.24), (0.33, 0.46, 0.22)],
    "oval": [(0.46, 0.60, 0.26), (0.40, 0.55, 0.22), (0.54, 0.62, 0.30)],
    "small": [(0.44, 0.58, 0.26), (0.52, 0.60, 0.26), (0.42, 0.26, 0.24), (0.38, 0.52, 0.24)],
    "blossom": [(0.98, 0.90, 0.93), (0.99, 0.97, 0.95)],
    "conifer": [(0.26, 0.40, 0.22), (0.30, 0.42, 0.26), (0.32, 0.46, 0.38)],
    "column": [(0.24, 0.40, 0.22), (0.30, 0.44, 0.22)],
    "bush": [(0.42, 0.54, 0.24), (0.36, 0.50, 0.22), (0.55, 0.62, 0.30), (0.46, 0.28, 0.26), (0.62, 0.66, 0.40)],
}
BARK = {"round": (0.36, 0.31, 0.26), "oval": (0.70, 0.68, 0.64), "small": (0.38, 0.31, 0.25), "blossom": (0.34, 0.27, 0.24), "conifer": (0.36, 0.27, 0.20), "column": (0.36, 0.28, 0.20)}


CROWN = {"round": (0.67, 0.36), "oval": (0.625, 0.405), "small": (0.68, 0.35), "blossom": (0.68, 0.35)}  # its middle and half its height
CAMERA = (3.4, 4.4)  # how high the driving camera flies (m)


def reach(kind, h):
    """How far a tree reaches out at the height of the driving camera (m)."""
    lo, hi = CAMERA
    if h < lo:
        return 0.0
    wide = WIDTH[kind] / 2 * h
    if kind in CROWN:
        mid, half = CROWN[kind]
        q = 1 - ((min(max(mid * h, lo), hi) / h - mid) / half) ** 2
        return max(0.3, wide * math.sqrt(max(q, 0)))
    if kind == "conifer":
        return max(0.3, wide * min(1.0, 1.18 * (1 - lo / h)))
    return wide


def cards(bag, at, size, facing, uv, middle, rng, low=0.62):
    """Square leaf cards at the given points; facing: the direction each looks to."""
    n = len(at)
    f = facing / np.linalg.norm(facing, axis=1)[:, None]
    ref = np.where(np.abs(f[:, 2:3]) < 0.9, [[0, 0, 1.0]], [[1.0, 0, 0]])
    a = np.cross(ref, f)
    a /= np.linalg.norm(a, axis=1)[:, None]
    b = np.cross(f, a)
    roll = rng.uniform(-0.5, 0.5, n)[:, None]
    a, b = a * np.cos(roll) + b * np.sin(roll), b * np.cos(roll) - a * np.sin(roll)
    h = np.broadcast_to(size, n)[:, None] / 2
    u0, v0, u1, v1 = uv
    P = np.stack([at - a * h - b * h, at + a * h - b * h, at + a * h + b * h, at - a * h + b * h], 1)
    flip = rng.random(n) < 0.5
    T = np.broadcast_to(np.array([(u0, v0), (u1, v0), (u1, v1), (u0, v1)]), (n, 4, 2)).copy()
    T[flip] = T[flip][:, [1, 0, 3, 2]]
    N = P - middle
    N = N / np.linalg.norm(N, axis=2, keepdims=True) + (0, 0, 0.25)
    N /= np.linalg.norm(N, axis=2, keepdims=True)
    lo, hi = P[..., 2].min(), P[..., 2].max()
    S = low + (1 - low) * np.clip((P[..., 2] - lo) / (hi - lo + 1e-9), 0, 1) ** 0.8
    k = [0, 1, 2, 0, 2, 3]
    t = np.concatenate([P, N, T, np.ones((n, 4, 3)), S[..., None]], -1)[:, k].reshape(-1, 3, 12)
    bag.parts["leaf"].append(t)


def shell(n, rng, bottom=-0.75):
    """Points spread evenly over a unit sphere, without its lowest part."""
    i = np.arange(n) + 0.5
    z = 1 - (1 - bottom) * i / n
    a = i * 2.399963 + rng.uniform(0, 0.5, n)
    r = np.sqrt(np.maximum(0, 1 - z * z))
    return np.stack([np.cos(a) * r, np.sin(a) * r, z], -1)


def model(kind, detail=1.0, seed=3):
    """detail 1: near; about 0.3: far away (fewer, larger cards)."""
    b, rng = Bag(), np.random.default_rng(seed + KINDS.index(kind))
    grow = detail ** -0.45
    sides = 6 if detail > 0.6 else 4
    if kind in ("round", "oval", "small", "blossom"):
        low, wide, tall = {"round": (0.34, 0.34, 0.33), "oval": (0.26, 0.235, 0.375), "small": (0.36, 0.38, 0.32), "blossom": (0.36, 0.38, 0.32)}[kind]
        c = np.array([0.0, 0.0, 1 - tall])
        r = {"round": 0.022, "oval": 0.014, "small": 0.026, "blossom": 0.026}[kind]
        tube(b, [(0, 0, -0.03), (0, 0, 0.03), (0.006, 0.004, low), (0.0, 0.0, 0.72)], [r * 1.5, r * 1.05, r * 0.85, r * 0.3], BARK[kind], sides, cap=False)
        if detail > 0.6:
            for k in range(4):
                a, z = k * 1.7 + 0.4, low - 0.05 + 0.05 * k
                d = np.array([math.cos(a), math.sin(a), 0.95])
                tube(b, [(0, 0, z), tuple(d * 0.10 + (0, 0, z)), tuple(d * 0.17 + (0, 0, z))], [r * 0.5, r * 0.36, r * 0.2], BARK[kind], 4, cap=False)
        n = max(12, int({"round": 74, "oval": 66, "small": 54, "blossom": 54}[kind] * detail))
        q = shell(n, rng, -0.80)
        lumps = 1 + 0.13 * np.sin(q[:, 0] * 3.1 + 1) * np.cos(q[:, 1] * 3.7 + seed) + rng.uniform(-0.07, 0.05, n)
        depth = np.where(np.arange(n) % 4 == 0, 0.62, 0.86) * lumps
        at = c + q * depth[:, None] * (wide, wide, tall)
        face = q * (1, 1, 1) / (wide, wide, tall) + rng.normal(0, 0.9, (n, 3))
        uv = cell({"round": "broad", "oval": "loose", "small": "broad", "blossom": "blossom"}[kind])
        cards(b, at, rng.uniform(0.21, 0.29, n) * grow * {"round": 1.0, "oval": 0.9, "small": 1.12, "blossom": 1.12}[kind], face, uv, c - (0, 0, 0.05), rng)
    elif kind == "conifer":
        tube(b, [(0, 0, -0.02), (0, 0, 0.12), (0, 0, 0.9)], [0.020, 0.015, 0.003], BARK[kind], 5, cap=False)
        rows = max(5, round(11 * detail ** 0.6))
        at, face, size = [], [], []
        for r in range(rows):
            f = r / (rows - 1)
            z = 0.14 + 0.80 * f ** 0.92
            R = 0.205 * (1 - f) ** 0.85 + 0.012
            m = max(3, round((8 - 4.5 * f) * detail ** 0.5))
            for k in range(m):
                a = k / m * 6.283 + r * 1.3 + rng.uniform(-0.2, 0.2)
                at.append((math.cos(a) * R * 0.62, math.sin(a) * R * 0.62, z))
                face.append((math.cos(a) * 0.55, math.sin(a) * 0.55, 0.95))
                size.append(R * 1.9 * rng.uniform(0.9, 1.15) + 0.03)
        cards(b, np.array(at), np.array(size) * grow ** 0.6, np.array(face), cell("needles"), np.array([0, 0, 0.35]), rng, 0.55)
        # cards standing upright in the middle close the view through the crown
        for k in range(3 if detail > 0.6 else 2):
            a = k / (3 if detail > 0.6 else 2) * math.pi
            d = np.array([math.cos(a), math.sin(a), 0])
            m = 5 if detail > 0.6 else 3
            z = np.linspace(0.22, 0.88, m)
            cards(b, np.stack([0 * z, 0 * z, z], -1), 0.36 * (1.12 - z) + 0.05, np.broadcast_to(np.cross(d, (0, 0, 1)), (m, 3)) + 1e-3, cell("needles"), np.array([0, 0, 0.35]) - 0.001, rng, 0.55)
    elif kind == "column":
        n = max(14, int(44 * detail))
        i = np.arange(n) + 0.5
        z = i / n
        a = i * 2.4
        R = 0.085 * np.sin(np.clip(z * 0.93 + 0.12, 0, 1) * math.pi) ** 0.55
        at = np.stack([np.cos(a) * R * 0.7, np.sin(a) * R * 0.7, 0.05 + z * 0.88], -1)
        cards(b, at, 0.17 * grow, np.stack([np.cos(a), np.sin(a), 0.25 + 0 * a], -1) + rng.normal(0, 0.25, (n, 3)), cell("needles"), np.array([0, 0, 0.45]), rng, 0.6)
    else:  # bush
        n = max(8, int(26 * detail))
        q = shell(n, rng, -0.15)
        at = np.array([0, 0, 0.30]) + q * (0.44, 0.44, 0.42) * rng.uniform(0.75, 1.0, n)[:, None]
        cards(b, at, rng.uniform(0.42, 0.56, n) * grow, q + rng.normal(0, 0.7, (n, 3)), cell("broad"), np.array([0, 0, 0.1]), rng, 0.55)
    return b


class Planter:
    """Collects trees: x, y, height, turn, kind, colour; keeps them apart from each other and from everything solid."""

    def __init__(self, blocked, seed=11):
        self.rng = np.random.default_rng(seed)
        self.blocked = blocked  # STRtree of things trees keep away from
        self.list = []
        self.grid = {}

    def near(self, x, y, r):
        k = 8.0
        i, j = int(x // k), int(y // k)
        m = int(math.ceil(r / k))
        return any((x - a) ** 2 + (y - b) ** 2 < (max(r, s) if s else r) ** 2 for p in range(i - m, i + m + 1) for q in range(j - m, j + m + 1) for a, b, s in self.grid.get((p, q), ()))

    def free(self, x, y, clear):
        return not len(self.blocked.query(sg.Point(x, y), predicate="dwithin", distance=clear))

    def add(self, x, y, kind, height, clear=None, apart=None):
        """clear: distance kept from solid things; apart: from other trees (m)."""
        w = WIDTH[kind] * height
        if clear is not None and not self.free(x, y, clear):
            return False
        apart = w * 0.62 if apart is None else apart
        if self.near(x, y, apart):
            return False
        c = GREENS[kind][self.rng.integers(len(GREENS[kind]))]
        c = np.clip(np.array(c) * self.rng.uniform(0.86, 1.12) + self.rng.uniform(-0.02, 0.02, 3), 0, 1)
        self.list.append((x, y, height, self.rng.uniform(0, 6.283), KINDS.index(kind), *c))
        self.grid.setdefault((int(x // 8.0), int(y // 8.0)), []).append((x, y, 0))
        return True
