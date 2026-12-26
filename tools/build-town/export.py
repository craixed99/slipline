"""Writes the town as one compact file, read by TownWorld in the game and by preview/view.html.

Little-endian. Header: "TOWN", version, sizes; the loop (one sample per metre); a text; the table of tiles (128 m) and of
models (trees near and far, barriers, the horizon last), the list of barriers; then all tiles and models, each compressed on its own (raw
deflate) so the game can unpack them one by one. Inside, numbers are stored as differences to their predecessor, low bytes
first and then high bytes, which roughly halves the file.
"""
import multiprocessing
import struct
import zlib

import numpy as np

from mesh import MATERIALS

TILE = 128.0
STEP = 1 / 200  # positions (m)
UV = {"atlas": 65535.0, "barrier": 65535.0, "leaf": 16384.0}  # steps per texture
UV_WRAP = 640.0
VERSION = 5


def _delta(v):
    v = np.asarray(v).astype(np.int64)
    d = np.diff(v, prepend=0)
    d = ((d + 32768) & 0xFFFF) - 32768
    z = ((d << 1) ^ (d >> 63)) & 0xFFFF
    return (z & 255).astype(np.uint8).tobytes() + (z >> 8).astype(np.uint8).tobytes()


def _delta8(v):
    return np.diff(np.asarray(v).astype(np.int64), prepend=0).astype(np.int64).__and__(255).astype(np.uint8).tobytes()


def _part(tri, mat, origin, step=STEP):
    """Indexed vertices of one material in one tile."""
    v = tri.reshape(-1, 12)
    pos = np.round((v[:, :3] - origin) / step).astype(np.int64)
    nrm = np.round(v[:, 3:6] * 127).astype(np.int64)
    uv = v[:, 6:8]
    if mat in ("atlas", "barrier"):
        t = np.round(np.clip(uv, 0, 1) * UV[mat]).astype(np.int64)
    elif mat == "leaf":
        t = np.round(uv * UV[mat]).astype(np.int64)
    else:
        t = np.round((uv - np.floor(uv.min(0))) * UV_WRAP).astype(np.int64)
    col = np.round(np.clip(v[:, 8:12], 0, 1) * 255).astype(np.int64)
    assert pos.min() >= 0 and pos.max() < 65536, (mat, pos.min(0), pos.max(0))
    assert t.min() >= 0 and t.max() < 65536, (mat, t.max(0))
    key = np.c_[pos, nrm, t, col]
    raw = np.ascontiguousarray(key.astype(np.int32)).view([("", np.int32)] * key.shape[1]).ravel()
    _, first, inv = np.unique(raw, return_index=True, return_inverse=True)
    order = np.argsort(first)  # keep the order in which vertices appear: neighbours stay close to each other
    rank = np.empty_like(order)
    rank[order] = np.arange(len(order))
    return key[first[order]], rank[inv.ravel()]


def _pack(job):
    """The parts of a tile or model as (compressed, raw size, vertices and triangles per material)."""
    parts, origin, step, trees = job
    out, n, stats = [b""], 0, {m: [0, 0] for m in MATERIALS}
    for m, tri in parts.items():
        for a in range(0, len(tri), 20000):  # at most 60000 vertices each
            v, idx = _part(tri[a : a + 20000], MATERIALS[m], origin, step)
            out.append(struct.pack("<Bii", m, len(v), len(idx)))
            out += [_delta(v[:, j]) for j in (0, 1, 2)] + [_delta8(v[:, j]) for j in (3, 4, 5)] + [_delta(v[:, j]) for j in (6, 7)] + [_delta8(v[:, j]) for j in (8, 9, 10, 11)] + [_delta(idx)]
            n += 1
            stats[MATERIALS[m]][0] += len(v)
            stats[MATERIALS[m]][1] += len(idx) // 3
    out[0] = struct.pack("<B", n)
    out.append(struct.pack("<i", len(trees)))
    for r in trees:
        out.append(struct.pack("<fffffB3B", *r[:5], int(r[5]), *(int(np.clip(c, 0, 1) * 255) for c in r[6:9])))
    raw = b"".join(out)
    z = zlib.compressobj(9, zlib.DEFLATED, -15)
    return z.compress(raw) + z.flush(), len(raw), stats


def write(path, bag, loop, trees=(), models=(), gates=(), profile=None, notes=None):
    """loop: dict of arrays of equal length; trees: (x, y, z, height, turn, model, r, g, b); models: list of Bags;
    gates: (model, x, y, z, yaw, from, to) shown while the car is between two places of the loop;
    profile: heights across the road (rows of small whole numbers)."""
    tiles = {}
    for m, mat in enumerate(MATERIALS):
        t = bag.triangles(mat)
        if not len(t):
            continue
        c = t[:, :, :3].mean(1)
        k = np.floor(c[:, :2] / TILE).astype(int)
        for key in np.unique(k, axis=0):
            tiles.setdefault(tuple(key), {})[m] = t[(k == key).all(1)]
    trees = np.asarray(trees, float).reshape(-1, 9)
    tk = np.floor(trees[:, :2] / TILE).astype(int)
    for key in np.unique(tk, axis=0) if len(trees) else []:
        tiles.setdefault(tuple(key), {})
    table, jobs = [], []  # table: what is known about each block; jobs: what goes into it
    for key in sorted(tiles):
        parts = tiles[key]
        own = trees[(tk == key).all(1)] if len(trees) else trees
        lo = np.min([p[..., 2].min() for p in parts.values()] or [own[:, 2].min()])
        hi = np.max([p[..., 2].max() for p in parts.values()] or [own[:, 2].max()])
        if len(own):
            hi = max(hi, (own[:, 2] + own[:, 3]).max())
        origin = np.array([key[0] * TILE - 64, key[1] * TILE - 64, np.floor(lo) - 1])
        table.append((*origin, lo, hi))
        jobs.append((parts, origin, STEP, own))
    for b in models:
        parts = {m: b.triangles(mat) for m, mat in enumerate(MATERIALS) if b.parts[mat]}
        P = np.concatenate([t.reshape(-1, 12)[:, :3] for t in parts.values()])
        lo, size = P.min(0), np.ptp(P, 0).max()
        step = max(size, 1e-3) / 65000
        table.append((*lo, step, np.linalg.norm(P, axis=1).max()))
        jobs.append((parts, lo, step, ()))
    with multiprocessing.get_context("fork").Pool() as pool:
        packed = pool.map(_pack, jobs, chunksize=4)
    blobs = [p[0] for p in packed]
    table = [struct.pack("<fffffii", *t, len(p[0]), p[1]) for t, p in zip(table, packed)]
    ground = {m: np.sum([p[2][m] for p in packed[: len(tiles)]], 0) for m in MATERIALS}
    if profile is not None:  # heights across the road: a last entry in the table
        raw = b"".join(_delta8(profile[:, j]) for j in range(profile.shape[1]))
        z = zlib.compressobj(9, zlib.DEFLATED, -15)
        blob = z.compress(raw) + z.flush()
        table.append(struct.pack("<fffffii", profile.shape[1], 0.5, 0.01, 0, 0, len(blob), len(raw)))
        blobs.append(blob)
    names = sorted(loop)
    n = len(loop[names[0]])
    head = b"TOWN" + struct.pack("<iiiiii", VERSION, n, len(names), len(tiles), len(models), len(gates))
    for k in names:
        v = np.asarray(loop[k], "<f4")
        assert v.shape == (n,), k
        head += struct.pack("<16s", k.encode()) + v.tobytes()
    text = (notes or "").encode()
    head += struct.pack("<i", len(text)) + text
    data = head + b"".join(table) + b"".join(struct.pack("<iffffff", int(g[0]), *g[1:]) for g in gates) + b"".join(blobs)
    open(path, "wb").write(data)
    print("town %.2f MB, %d tiles, %d trees, %d models, %d gates |" % (len(data) / 1e6, len(tiles), len(trees), len(models), len(gates)), ", ".join("%s %dk/%dk" % (m, a // 1000, b // 1000) for m, (a, b) in ground.items()), "(vertices/triangles)")
