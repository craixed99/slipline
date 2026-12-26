"""Things that stand around in a street: lamps, signs, barriers, parked cars, a bus shelter, bins, benches.

Every function returns a Bag in its own frame (x forwards, y left, z up, standing on z = 0); stamp() puts copies of it into
the town. Colours come from the vertices, so all of them share the atlas.
"""
import functools
import math

import numpy as np

import atlas
from mesh import Bag
from textures import cell

PLAIN = atlas.uv("hall", 11)[:2] * 2
GLASS = atlas.uv("sign", 9)
STEEL, DARK, RUBBER = (0.62, 0.64, 0.66), (0.16, 0.17, 0.18), (0.07, 0.07, 0.075)


def stamp(bag, thing, at, yaw=0.0, scale=1.0, instead={}):
    """Copy a thing to a place (x, y, z), turned by yaw; instead: other materials for some of it."""
    ca, sa = math.cos(yaw), math.sin(yaw)
    R = np.array([[ca, sa, 0], [-sa, ca, 0], [0, 0, 1.0]])
    for m, parts in thing.parts.items():
        for p in parts:
            q = p.copy()
            q[..., :3] = p[..., :3] @ R * scale + np.asarray(at)
            q[..., 3:6] = p[..., 3:6] @ R
            bag.parts[instead.get(m, m)].append(q)


def smooth(tri, angle=48):
    """Soft normals on triangles (n, 3, 12), except across edges sharper than the angle."""
    face = tri[:, 0, 3:6]
    keys = np.round(tri[..., :3].reshape(-1, 3) * 1000).astype(np.int64)
    _, inv = np.unique(keys, axis=0, return_inverse=True)
    inv = inv.ravel()
    area = np.linalg.norm(np.cross(tri[:, 1, :3] - tri[:, 0, :3], tri[:, 2, :3] - tri[:, 0, :3]), axis=1)
    owner = np.repeat(np.arange(len(tri)), 3)
    out = tri.copy()
    order = np.argsort(inv, kind="stable")
    for group in np.split(order, np.flatnonzero(np.diff(inv[order])) + 1):
        f = owner[group]
        near = face[f] @ face[f].T > math.cos(math.radians(angle))
        n = near @ (face[f] * area[f][:, None])
        n /= np.linalg.norm(n, axis=1)[:, None] + 1e-12
        out.reshape(-1, 12)[group, 3:6] = n
    return out


def tube(bag, path, radius, col, sides=6, mat="atlas", uv=PLAIN, shade=1.0, cap=True):
    """A round bar along a path; radius: one number or one per point."""
    p = np.asarray(path, float)
    r = np.broadcast_to(np.asarray(radius, float), len(p))
    d = np.gradient(p, axis=0) if len(p) > 2 else np.repeat(p[1:] - p[:1], 2, 0)
    d /= np.linalg.norm(d, axis=1)[:, None]
    ref = np.array([0.0, 1.0, 0.0]) if abs(d[0, 1]) < 0.8 else np.array([1.0, 0.0, 0.0])
    a = np.cross(d, ref)
    a /= np.linalg.norm(a, axis=1)[:, None]
    b = np.cross(d, a)
    t = np.linspace(0, 2 * math.pi, sides + 1)[:-1]
    n = np.cos(t)[None, :, None] * a[:, None] + np.sin(t)[None, :, None] * b[:, None]
    ring = p[:, None] + n * r[:, None, None]
    for i in range(len(p) - 1):
        j, k = np.arange(sides), (np.arange(sides) + 1) % sides
        A, B, C, D = ring[i, j], ring[i, k], ring[i + 1, k], ring[i + 1, j]
        q = np.stack([A, B, C, D], 1)[:, [0, 1, 2, 0, 2, 3]].reshape(-1, 3, 3)
        m = np.stack([n[i, j], n[i, k], n[i + 1, k], n[i + 1, j]], 1)[:, [0, 1, 2, 0, 2, 3]].reshape(-1, 3, 3)
        f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0])
        flip = (f * m[:, 0]).sum(1) < 0
        q[flip], m[flip] = q[flip][:, ::-1], m[flip][:, ::-1]
        bag.add(mat, q, [[uv[0], uv[1]]] * 3 if mat == "atlas" else np.zeros((len(q), 3, 2)), col, shade, np.broadcast_to(m, q.shape))
    if cap:
        c = p[-1]
        k = (np.arange(sides) + 1) % sides
        q = np.stack([np.broadcast_to(c, ring[-1].shape), ring[-1], ring[-1][k]], 1)
        f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]) @ d[-1]
        q[f < 0] = q[f < 0][:, ::-1]
        bag.add(mat, q, None if mat != "atlas" else [[uv[0], uv[1]]] * 3, col, shade)


def board(bag, centre, size, uv, col=(1, 1, 1), back=(0.55, 0.56, 0.58), yaw=0.0):
    """An upright board facing -x (towards someone driving along x); size: width, height; centre: its middle."""
    ca, sa = math.cos(yaw), math.sin(yaw)
    c = np.asarray(centre, float)
    side, face = np.array([-sa, ca, 0.0]), np.array([-ca, -sa, 0.0])
    w, h = side * size[0] / 2, np.array([0, 0, size[1] / 2])
    A, B, C, D = c + w - h, c - w - h, c - w + h, c + w + h  # left-bottom, right-bottom, ... seen from the front
    u0, v0, u1, v1 = uv
    bag.quads("atlas", [A], [B], [C], [D], [[(u0, v0), (u1, v0), (u1, v1), (u0, v1)]], col, None, face)
    k = -face * 0.03
    bag.quads("atlas", [B + k], [A + k], [D + k], [C + k], [[PLAIN[:2]] * 4], back, None, -face)
    for p, q, n in ((A, D, side), (C, B, -side), (D, C, (0, 0, 1))):  # rim
        bag.quads("atlas", [p], [q], [q + k], [p + k], [[PLAIN[:2]] * 4], back, None, n)
        bag.quads("atlas", [p + k], [q + k], [q], [p], [[PLAIN[:2]] * 4], back, None, n)


def disc(bag, centre, radius, uv, col=(1, 1, 1), sides=20, back=(0.55, 0.56, 0.58), around=0.5):
    """A round sign facing -x, showing the round part of a texture cell (radius: share of the cell's half width)."""
    c = np.asarray(centre, float)
    t = np.linspace(0, 2 * math.pi, sides + 1)
    P = c + np.stack([np.zeros_like(t), -np.cos(t) * radius, np.sin(t) * radius], -1)
    mu, mv, ru, rv = (uv[0] + uv[2]) / 2, (uv[1] + uv[3]) / 2, (uv[2] - uv[0]) * around, (uv[3] - uv[1]) * around
    T = np.stack([mu + np.cos(t) * ru, mv + np.sin(t) * rv], -1)
    tri = np.stack([np.broadcast_to(c, P[1:].shape), P[:-1], P[1:]], 1)
    bag.add("atlas", tri, np.stack([np.broadcast_to((mu, mv), T[1:].shape), T[:-1], T[1:]], 1), col, 1.0, (-1, 0, 0))
    bag.add("atlas", tri[:, ::-1] + (0.02, 0, 0), [[PLAIN[:2]] * 3], back, 1.0, (1, 0, 0))


def triangle(bag, centre, size, uv, down=True):
    """A give-way sign: the triangle inside a texture cell."""
    c, h = np.asarray(centre, float), size * 0.87 / 2
    s = -1 if down else 1
    P = c + np.array([[0, size / 2, -s * h], [0, -size / 2, -s * h], [0, 0, s * h]])
    T = [(uv[0], uv[1] if not down else uv[3]), (uv[2], uv[1] if not down else uv[3]), ((uv[0] + uv[2]) / 2, uv[3] if not down else uv[1])]
    if down:
        P, T = P[::-1], T[::-1]
    bag.add("atlas", [P], [T], (1, 1, 1), 1.0, (-1, 0, 0))
    bag.add("atlas", [P[::-1] + (0.02, 0, 0)], [[PLAIN[:2]] * 3], (0.55, 0.56, 0.58), 1.0, (1, 0, 0))


@functools.cache
def lamp(old=False):
    """Street lamp; the light is on the side of the road (+y)."""
    b = Bag()
    if old:  # lantern of an old village street
        g = (0.13, 0.17, 0.15)
        tube(b, [(0, 0, 0), (0, 0, 0.5), (0, 0, 0.55), (0, 0, 3.35)], [0.10, 0.09, 0.055, 0.045], g, 8)
        b.box("atlas", (0, 0, 3.35), (0.24, 0.24, 0.05), 0, PLAIN, g)
        for z0, z1, r0, r1, c in ((3.40, 3.86, 0.12, 0.20, (0.96, 0.93, 0.80)), (3.86, 4.08, 0.25, 0.04, g)):
            t = np.linspace(0, 2 * math.pi, 7)[:-1] + 0.52
            lo, hi = (np.stack([np.cos(t) * r, np.sin(t) * r, np.full(6, z)], -1) for r, z in ((r0, z0), (r1, z1)))
            b.quads("atlas", lo, np.roll(lo, -1, 0), np.roll(hi, -1, 0), hi, [[PLAIN[:2]] * 4], c)
        tube(b, [(0, 0, 4.06), (0, 0, 4.2)], [0.03, 0.01], g, 5)
    else:
        g = (0.60, 0.62, 0.63)
        tube(b, [(0, 0, 0), (0, 0, 1.2), (0, 0, 1.25), (0, 0, 5.9), (0, 0.12, 6.12), (0, 0.75, 6.25)], [0.085, 0.085, 0.06, 0.05, 0.045, 0.04], g, 8)
        b.box("atlas", (0, 1.0, 6.19), (0.26, 0.66, 0.10), 0, PLAIN, (0.34, 0.36, 0.38))
        q = np.array([[(-0.1, 0.75, 6.185), (-0.1, 1.28, 6.185), (0.1, 1.28, 6.185), (0.1, 0.75, 6.185)]])
        b.quads("atlas", q[:, 0], q[:, 1], q[:, 2], q[:, 3], [[PLAIN[:2]] * 4], (0.97, 0.96, 0.88), None, (0, 0, -1))
    return b


def _pole(b, h, y=0.0):
    tube(b, [(0.03, y, 0), (0.03, y, h)], 0.03, STEEL, 6)


@functools.cache
def sign(kind):
    b = Bag()
    if kind == "zone30":
        _pole(b, 2.95)
        board(b, (0, 0, 2.5), (0.62, 0.84), atlas.uv("sign", 3))
    elif kind == "busstop":
        _pole(b, 2.9)
        disc(b, (0, 0, 2.62), 0.25, atlas.uv("sign", 4), around=0.47)
        board(b, (0, 0, 1.55), (0.40, 0.62), atlas.uv("sign", 8))
    elif kind == "priority":
        _pole(b, 2.7)
        c, uv = np.array([0, 0, 2.45]), atlas.uv("sign", 5)
        P = c + np.array([(0, 0, -0.34), (0, -0.34, 0), (0, 0, 0.34), (0, 0.34, 0)])
        T = [[(uv[0], uv[1]), (uv[2], uv[1]), (uv[2], uv[3]), (uv[0], uv[3])]]
        b.quads("atlas", *[[p] for p in P], T, (1, 1, 1), None, (-1, 0, 0))
        b.quads("atlas", *[[p + (0.02, 0, 0)] for p in P[::-1]], [[PLAIN[:2]] * 4], (0.55, 0.56, 0.58), None, (1, 0, 0))
    elif kind == "town":  # the yellow sign with the name of the town
        for y in (-0.42, 0.42):
            tube(b, [(0.05, y, 0), (0.05, y, 2.75)], 0.03, STEEL, 6)
        board(b, (0, 0, 2.35), (1.1, 0.72), atlas.span("wide", 6, 7))
    elif kind == "giveway":
        _pole(b, 2.6)
        triangle(b, (0, 0, 2.4), 0.78, atlas.uv("sign", 6))
    elif kind == "noentry":
        _pole(b, 2.6)
        disc(b, (0, 0, 2.35), 0.3, atlas.uv("sign", 7), around=0.5)
    elif kind == "parking":
        _pole(b, 2.6)
        board(b, (0, 0, 2.3), (0.56, 0.56), atlas.uv("sign", 11))
    elif kind in ("left", "right"):  # arrow board outside a corner; the arrow points to the driver's left or right
        for y in (-0.55, 0.55):
            tube(b, [(0.06, y, 0), (0.06, y, 1.35)], 0.035, STEEL, 5)
        for y in (-0.5, 0.5):
            board(b, (0, y, 0.98), (1.0, 0.72), atlas.uv("sign", 0 if kind == "left" else 1))
    elif kind == "lights":
        tube(b, [(0.12, 0, 0), (0.12, 0, 3.3)], 0.055, (0.55, 0.57, 0.58), 7)
        b.box("atlas", (0, 0, 2.35), (0.2, 0.32, 0.92), 0, PLAIN, (0.10, 0.12, 0.11))
        for z, c in ((3.08, (0.32, 0.06, 0.05)), (2.8, (0.36, 0.26, 0.05)), (2.52, (0.22, 0.95, 0.45))):
            disc(b, (-0.11, 0, z), 0.11, PLAIN, c, 10, (0.1, 0.12, 0.11), 0)
    elif kind == "crossing":  # St Andrew's cross at the level crossing
        _pole(b, 2.9)
        for a in (0.62, -0.62):
            d = np.array([0, math.sin(a + 0.35 * np.sign(a)), math.cos(a + 0.35 * np.sign(a))])
            n = np.array([0, -d[2], d[1]]) * 0.075
            for r0, r1, col in ((-0.62, -0.42, (0.78, 0.10, 0.12)), (-0.42, 0.42, (0.95, 0.95, 0.94)), (0.42, 0.62, (0.78, 0.10, 0.12))):
                c = np.array([-0.01, 0, 2.25])
                q = [c + d * r0 - n, c + d * r1 - n, c + d * r1 + n, c + d * r0 + n]
                for o, f in ((q, 1), (q[::-1], -1)):
                    if (np.cross(o[1] - o[0], o[2] - o[0])[0] < 0) == (f == 1):
                        b.quads("atlas", *[[p + ((0.0 if f == 1 else 0.02), 0, 0)] for p in o], [[PLAIN[:2]] * 4], col, None, (-f, 0, 0))
                    else:
                        o = o[::-1]
                        b.quads("atlas", *[[p + ((0.0 if f == 1 else 0.02), 0, 0)] for p in o], [[PLAIN[:2]] * 4], col, None, (-f, 0, 0))
        for y in (-0.16, 0.16):
            disc(b, (-0.05, y, 1.65), 0.1, PLAIN, (0.25, 0.03, 0.03), 10, (0.1, 0.1, 0.1), 0)
    elif kind == "openbar":  # the raised barrier of the level crossing
        b.box("atlas", (0, 0, 0), (0.5, 0.45, 1.1), 0, PLAIN, (0.75, 0.76, 0.77))
        for k in range(8):
            z = 1.0 + k * 0.6
            tube(b, [(0, 0.02 * k, z), (0, 0.02 * (k + 1), z + 0.6)], 0.055, (0.80, 0.12, 0.13) if k % 2 else (0.95, 0.95, 0.94), 6, cap=k == 7)
    return b


def truss(bag, a, b, col, size=0.34, step=0.5):
    """A square lattice beam between two points: four bars and the zigzag between them."""
    a, b = np.asarray(a, float), np.asarray(b, float)
    d = (b - a) / np.linalg.norm(b - a)
    u = np.cross(d, (1.0, 0, 0))
    u /= np.linalg.norm(u)
    v = np.cross(d, u)
    k = size / 2
    corners = [u * k + v * k, -u * k + v * k, -u * k - v * k, u * k - v * k]
    for c in corners:
        tube(bag, [a + c, b + c], 0.026, col, 5)
    n = max(2, round(np.linalg.norm(b - a) / step))
    t = [a + (b - a) * i / n for i in range(n + 1)]
    for j in range(4):
        p, q = corners[j], corners[(j + 1) % 4]
        for i in range(n):
            tube(bag, [t[i] + (p if i % 2 else q), t[i + 1] + (q if i % 2 else p)], 0.013, col, 3, cap=False)


def gantry(left, right, zl, zr):
    """The start and finish gantry over the road: columns left and right metres from its middle, standing at zl and zr."""
    b, grey = Bag(), (0.70, 0.71, 0.73)
    for y, z in ((left, zl), (-right, zr)):
        b.box("atlas", (0, y, z), (0.75, 0.75, 0.10), 0, PLAIN, (0.24, 0.25, 0.27))
        truss(b, (0, y, z + 0.1), (0, y, 7.0), grey)
    truss(b, (0, left, 6.83), (0, -right, 6.83), grey)
    w = min(left + right - 0.7, 9.6)
    c, uv = np.array([-0.24, (left - right) / 2, 6.62 - w * 0.075]), atlas.span("wide", 0, 5)
    board(b, c, (w, w * 0.15), uv, back=(0.10, 0.11, 0.13))
    board(b, c + (0.48, 0, 0), (w, w * 0.15), uv, back=(0.10, 0.11, 0.13), yaw=math.pi)
    return b


@functools.cache
def barrier(width, arrow=""):
    """Road works barrier across a street, seen from -x: striped boards, lamps on top, on feet; arrow: left or right."""
    b = Bag()
    n = max(1, round(width / 2.0))
    w = width / n
    for k in range(n):
        y = (k + 0.5) * w - width / 2
        uv = atlas.uv("sign", 2)
        board(b, (0, y, 0.98), (w - 0.06, 0.26), uv)
        board(b, (0, y, 0.52), (w - 0.06, 0.2), uv)
        for e in (-0.46, 0.46):
            tube(b, [(0.05, y + e * w, 0), (0.05, y + e * w, 1.12)], 0.025, STEEL, 5)
            b.box("atlas", (0.05, y + e * w, 0), (0.8, 0.24, 0.11), 0, PLAIN, (0.20, 0.20, 0.21))
        tube(b, [(0.05, y, 1.1), (0.05, y, 1.2)], 0.03, DARK, 5)
        disc(b, (0.02, y, 1.29), 0.095, PLAIN, (0.98, 0.72, 0.16), 10, (0.98, 0.72, 0.16), 0)
    if arrow:
        for y in ((-1.0, 0.0, 1.0) if width > 5 else (-0.5, 0.5)):
            board(b, (-0.14, y, 1.78), (1.0, 0.72), atlas.uv("sign", 0 if arrow == "left" else 1))
        for y in (-0.8, 0.8):
            tube(b, [(-0.04, y, 0), (-0.04, y, 2.12)], 0.035, STEEL, 5)
    return b


@functools.cache
def shelter():
    b = Bag()
    g = (0.36, 0.38, 0.40)
    for x in (-1.9, 1.9):
        for y in (-0.65, 0.55):
            tube(b, [(x, y, 0), (x, y, 2.35)], 0.035, g, 5)
    b.box("atlas", (0, 0, 2.35), (4.3, 1.6, 0.09), 0, PLAIN, (0.30, 0.32, 0.34), 1.0, True)
    for x0, x1 in ((-1.85, -0.02), (0.02, 1.85)):  # back wall
        for f, y in ((1, -0.62), (-1, -0.66)):
            q = [(x1, y, 0.25), (x0, y, 0.25), (x0, y, 2.2), (x1, y, 2.2)][:: f]
            b.quads("atlas", *[[p] for p in q], [[(GLASS[0], GLASS[1]), (GLASS[2], GLASS[1]), (GLASS[2], GLASS[3]), (GLASS[0], GLASS[3])]], (1, 1, 1), None, (0, f, 0))
    b.box("atlas", (-0.4, -0.35, 0.42), (2.2, 0.36, 0.05), 0, PLAIN, (0.50, 0.35, 0.22))
    for x in (-1.3, 0.5):
        b.box("atlas", (x, -0.35, 0), (0.06, 0.3, 0.42), 0, PLAIN, g)
    return b


@functools.cache
def bench():
    b = Bag()
    for y, z, h in ((0.0, 0.42, 0.05), (0.16, 0.42, 0.05), (-0.16, 0.42, 0.05)):
        b.box("atlas", (0, y, z), (1.7, 0.13, h), 0, PLAIN, (0.48, 0.32, 0.18))
    for z in (0.6, 0.76):
        b.box("atlas", (0, -0.27, z), (1.7, 0.04, 0.12), 0, PLAIN, (0.48, 0.32, 0.18))
    for x in (-0.65, 0.65):
        b.box("atlas", (x, -0.02, 0), (0.07, 0.42, 0.42), 0, PLAIN, (0.30, 0.31, 0.32))
        b.box("atlas", (x, -0.25, 0.4), (0.06, 0.05, 0.46), 0, PLAIN, (0.30, 0.31, 0.32))
    return b


@functools.cache
def box(kind):
    b = Bag()
    if kind == "post":  # letter box
        tube(b, [(0, 0, 0), (0, 0, 0.8)], 0.04, STEEL, 6)
        b.box("atlas", (0, 0, 0.75), (0.32, 0.46, 0.72), 0, PLAIN, (0.97, 0.78, 0.08))
        b.box("atlas", (-0.165, 0, 1.28), (0.02, 0.34, 0.05), 0, PLAIN, DARK)
    elif kind == "power":  # grey cabinet of the grid
        b.box("atlas", (0, 0, 0), (0.36, 1.1, 1.05), 0, atlas.uv("hall", 10), (0.72, 0.74, 0.72))
        b.box("atlas", (0, 0, 1.05), (0.42, 1.16, 0.05), 0, PLAIN, (0.60, 0.62, 0.60))
    elif kind == "bin":  # waste paper basket
        tube(b, [(0, 0, 0), (0, 0, 1.05)], 0.03, STEEL, 5)
        tube(b, [(0.2, 0, 0.5), (0.2, 0, 0.98)], 0.18, (0.86, 0.42, 0.10), 10)
    elif kind == "hydrant":
        tube(b, [(0, 0, 0), (0, 0, 0.1), (0, 0, 0.75), (0, 0, 0.88)], [0.14, 0.10, 0.10, 0.03], (0.76, 0.14, 0.12), 8)
    elif kind.startswith("wheelie"):  # household bins
        c = {"g": (0.12, 0.14, 0.13), "b": (0.16, 0.24, 0.52), "y": (0.88, 0.76, 0.12), "n": (0.34, 0.24, 0.15)}[kind[-1]]
        b.box("atlas", (0, 0, 0.06), (0.62, 0.52, 0.9), 0, PLAIN, (0.13, 0.14, 0.14))
        b.box("atlas", (0, 0, 0.95), (0.68, 0.56, 0.08), 0, PLAIN, c)
    return b


CARS = {  # length, width, stations: x, height of the belt line, height of the top, half width at the top
    "hatch": (4.15, 1.76, [(0.0, 0.60, 0.62, 0.62), (0.10, 0.70, 0.73, 0.74), (1.02, 0.90, 0.95, 0.76), (1.75, 0.92, 1.42, 0.60), (2.75, 0.93, 1.47, 0.61), (3.45, 0.95, 1.41, 0.59), (4.02, 0.97, 1.00, 0.70), (4.15, 0.80, 0.84, 0.72)], (2, 6), 1.36),
    "sedan": (4.62, 1.80, [(0.0, 0.58, 0.60, 0.64), (0.12, 0.69, 0.72, 0.76), (1.22, 0.88, 0.93, 0.78), (2.00, 0.90, 1.37, 0.60), (2.95, 0.91, 1.42, 0.60), (3.35, 0.92, 1.37, 0.58), (4.02, 0.95, 1.00, 0.72), (4.52, 0.95, 1.00, 0.74), (4.62, 0.80, 0.84, 0.74)], (2, 6), 1.40),
    "estate": (4.66, 1.81, [(0.0, 0.58, 0.60, 0.64), (0.12, 0.69, 0.72, 0.76), (1.20, 0.89, 0.94, 0.78), (1.95, 0.91, 1.39, 0.61), (3.00, 0.92, 1.45, 0.62), (4.20, 0.94, 1.39, 0.60), (4.56, 0.96, 1.00, 0.72), (4.66, 0.80, 0.84, 0.74)], (2, 6), 1.40),
    "van": (4.95, 1.94, [(0.0, 0.70, 0.73, 0.72), (0.10, 0.82, 0.86, 0.82), (0.78, 1.04, 1.10, 0.84), (1.55, 1.10, 1.86, 0.74), (2.60, 1.10, 1.94, 0.77), (4.70, 1.10, 1.92, 0.77), (4.88, 1.08, 1.14, 0.84), (4.95, 0.90, 0.95, 0.84)], (2, 6), 1.50),
}
PAINTS = [((0.80, 0.81, 0.82), 20), ((0.10, 0.10, 0.11), 24), ((0.42, 0.44, 0.46), 20), ((0.92, 0.92, 0.91), 18), ((0.12, 0.20, 0.38), 11), ((0.55, 0.09, 0.09), 8), ((0.20, 0.28, 0.24), 3), ((0.62, 0.55, 0.42), 3), ((0.16, 0.38, 0.60), 4)]


@functools.cache
def car(kind, colour):
    """A parked car, about 300 triangles; its middle is the origin, the front points along x."""
    L, W, rows, cabin, wheel_at = CARS[kind]
    b, body, glass = Bag(), Bag(), Bag()
    rows = np.array(rows)
    x = L / 2 - rows[:, 0]
    ends = np.clip(np.minimum(rows[:, 0], L - rows[:, 0]) / 0.45, 0, 1) ** 0.5
    w = W / 2 * (0.86 + 0.14 * ends)
    sill = 0.24 + 0.10 * (1 - ends)
    ring = np.stack([np.stack([x, w * 0.95, sill], -1), np.stack([x, w, np.minimum(0.62, rows[:, 1] - 0.05)], -1), np.stack([x, w * 0.955, rows[:, 1]], -1),
                     np.stack([x, np.minimum(rows[:, 3], w * 0.93), rows[:, 2]], -1), np.stack([x, 0 * x, rows[:, 2] + 0.035], -1)], 1)
    for i in range(len(rows) - 1):
        for q in range(4):
            P = np.array([ring[i, q], ring[i + 1, q], ring[i + 1, q + 1], ring[i, q + 1]])
            seen = cabin[0] <= i < cabin[1] - (0 if kind != "van" else 0)
            window = (q == 2 and seen) or (q == 3 and i in (cabin[0], cabin[1] - 1))
            if kind == "van" and q == 2 and i == 4:
                window = False
            to = glass if window else body
            for s in (1, -1):
                R = P * (1, s, 1)
                R = R if s > 0 else R[::-1]
                to.quads("atlas", *[[p] for p in R], [[PLAIN[:2]] * 4] if not window else [[(GLASS[0], GLASS[1]), (GLASS[2], GLASS[1]), (GLASS[2], GLASS[3]), (GLASS[0], GLASS[3])]], colour if not window else (1, 1, 1), [[0.32] * 4] if window else 0.8 if q == 0 else 1.0)
    for i, turn in ((0, 1), (len(rows) - 1, -1)):  # front and tail
        half = ring[i]
        whole = np.vstack([half[:-1], half[::-1] * (1, -1, 1)])
        c = whole.mean(0)
        fan = np.stack([np.broadcast_to(c, whole.shape), whole, np.roll(whole, -1, 0)], 1)
        body.add("atlas", fan[:, ::turn] if turn > 0 else fan[:, ::-1], None, colour, 0.9)
        good = body.parts["atlas"][-1]
        if (good[:, 0, 3] * turn).sum() < 0:
            body.parts["atlas"][-1] = np.concatenate([good[:, ::-1, :3], -good[:, :, 3:6], good[..., 6:]], -1)
    t = np.concatenate(body.parts["atlas"])
    t[..., 6:8] = PLAIN[:2]
    b.parts["atlas"].append(smooth(t))
    b.parts["atlas"].append(np.concatenate(glass.parts["atlas"]))
    for sx, col, y, w, z, h in ((1, (0.93, 0.95, 0.97), 0.56, 0.34, rows[0, 1] - 0.145, 0.125), (-1, (0.62, 0.05, 0.05), 0.62, 0.24, rows[-1, 1] - 0.20, 0.18)):  # lamps
        for k in (1, -1):
            b.box("atlas", (sx * (L / 2 - 0.10), k * y * W / 1.8, z), (0.225, w, h), 0, PLAIN, col)
    for sx, col in ((1, (0.09, 0.09, 0.10)), (-1, (0.12, 0.12, 0.13))):
        b.box("atlas", (sx * (L / 2 - 0.05), 0, 0.26), (0.16, W * 0.84, 0.16), 0, PLAIN, col)
        b.box("atlas", (sx * (L / 2 + 0.03), 0, 0.42 if sx > 0 else 0.55), (0.02, 0.52, 0.11), 0, PLAIN, (0.93, 0.93, 0.92))
    r = 0.315 if kind != "van" else 0.34
    for sx in (wheel_at, -wheel_at + 0.05):
        for s in (1, -1):
            y = s * (W / 2 + 0.006)
            t = np.linspace(0, 2 * math.pi, 13)[:-1]
            P = np.stack([sx + np.cos(t) * r, np.full(12, y), r + np.sin(t) * r], -1)
            Q = P - (0, s * 0.2, 0)
            for rr, col, off in ((1.17, (0.03, 0.03, 0.035), -0.004), (1.0, RUBBER, 0.0), (0.64, (0.58, 0.59, 0.61), 0.008)):
                c = np.array([sx, y + s * off, r])
                ringp = c + (P - (sx, y, r)) * rr
                fan = np.stack([np.broadcast_to(c, P.shape), ringp, np.roll(ringp, -1, 0)], 1)
                b.add("atlas", fan if s < 0 else fan[:, ::-1], [[PLAIN[:2]] * 3], col, 1.0, (0, s, 0))
            A, B, C, D = P, np.roll(P, -1, 0), np.roll(Q, -1, 0), Q
            b.quads("atlas", *((A, B, C, D) if s > 0 else (D, C, B, A)), [[PLAIN[:2]] * 4], RUBBER, 0.7)
    b.quads("atlas", [(L / 2 - 0.2, W / 2 - 0.1, 0.27)], [(-L / 2 + 0.2, W / 2 - 0.1, 0.27)], [(-L / 2 + 0.2, -W / 2 + 0.1, 0.27)], [(L / 2 - 0.2, -W / 2 + 0.1, 0.27)], [[PLAIN[:2]] * 4], RUBBER, 0.5, (0, 0, -1))
    return b


def panels(bag, kind, line, z, height, col, length=2.0, shade=1.0):
    """See-through fence panels along a polyline (n, 2) with ground heights z(xy); pictures from the leaf texture."""
    line = np.asarray(line, float)
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(line, axis=0), axis=1))]
    n = max(1, round(s[-1] / length))
    t = np.linspace(0, s[-1], n + 1)
    p = np.stack([np.interp(t, s, line[:, k]) for k in (0, 1)], -1)
    g = z(p)
    u0, v0, u1, v1 = cell(kind)
    A, B = np.c_[p[:-1], g[:-1]], np.c_[p[1:], g[1:]]
    h = np.array([0, 0, height])
    d = B - A
    nrm = np.c_[-d[:, 1], d[:, 0], np.zeros(len(d))]
    nrm /= np.linalg.norm(nrm, axis=1)[:, None] + 1e-9
    bag.quads("leaf", A, B, B + h, A + h, [[(u0, v0), (u1, v0), (u1, v1), (u0, v1)]], col, [[shade * 0.75, shade * 0.75, shade, shade]], nrm)
    return p, g
