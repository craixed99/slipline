"""Writes the town as one compact file, read by TownWorld in the game and by preview/view.html.

Little-endian. Header: "TOWN", version, sizes; the loop (one sample per metre); then tiles of 128 m, each compressed on
its own (raw deflate) so the game can unpack them one by one. Inside a tile, numbers are stored as differences to their
predecessor, low bytes first and then high bytes, which roughly halves the file.
"""
import struct
import zlib

import numpy as np

from mesh import MATERIALS

TILE = 128.0
STEP = 1 / 200  # positions (m)
UV = {"atlas": 65535.0}  # steps per texture
UV_WRAP = 640.0
VERSION = 1


def _delta(v):
    v = np.asarray(v).astype(np.int64)
    d = np.diff(v, prepend=0)
    d = ((d + 32768) & 0xFFFF) - 32768
    z = ((d << 1) ^ (d >> 63)) & 0xFFFF
    return (z & 255).astype(np.uint8).tobytes() + (z >> 8).astype(np.uint8).tobytes()


def _delta8(v):
    return np.diff(np.asarray(v).astype(np.int64), prepend=0).astype(np.int64).__and__(255).astype(np.uint8).tobytes()


def _part(tri, mat, origin):
    """Indexed vertices of one material in one tile."""
    v = tri.reshape(-1, 12)
    pos = np.round((v[:, :3] - origin) / STEP).astype(np.int64)
    nrm = np.round(v[:, 3:6] * 127).astype(np.int64)
    uv = v[:, 6:8]
    if mat in UV:
        t = np.round(np.clip(uv, 0, 1) * UV[mat]).astype(np.int64)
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


def write(path, bag, loop, trees=(), notes=None):
    """loop: dict of arrays of equal length; trees: (x, y, z, height, yaw, kind, r, g, b)."""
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
    blobs, table, stats = [], [], {m: [0, 0] for m in MATERIALS}
    for key in sorted(tiles):
        parts = tiles[key]
        lo = np.min([p[..., 2].min() for p in parts.values()]) if parts else 0.0
        hi = np.max([p[..., 2].max() for p in parts.values()]) if parts else 1.0
        origin = np.array([key[0] * TILE - 64, key[1] * TILE - 64, np.floor(lo) - 1])
        out = [struct.pack("<B", 0)]
        n = 0
        for m, tri in parts.items():
            for a in range(0, len(tri), 20000):  # at most 60000 vertices each
                v, idx = _part(tri[a : a + 20000], MATERIALS[m], origin)
                out.append(struct.pack("<Bii", m, len(v), len(idx)))
                out += [_delta(v[:, j]) for j in (0, 1, 2)] + [_delta8(v[:, j]) for j in (3, 4, 5)] + [_delta(v[:, j]) for j in (6, 7)] + [_delta8(v[:, j]) for j in (8, 9, 10, 11)] + [_delta(idx)]
                n += 1
                stats[MATERIALS[m]][0] += len(v)
                stats[MATERIALS[m]][1] += len(idx) // 3
        out[0] = struct.pack("<B", n)
        q = trees[(tk == key).all(1)] if len(trees) else trees
        out.append(struct.pack("<i", len(q)))
        for r in q:
            out.append(struct.pack("<fffffB3B", *r[:5], int(r[5]), *(int(np.clip(c, 0, 1) * 255) for c in r[6:9])))
        raw = b"".join(out)
        z = zlib.compressobj(9, zlib.DEFLATED, -15)
        blob = z.compress(raw) + z.flush()
        table.append(struct.pack("<fffffii", *origin, lo, hi, len(blob), len(raw)))
        blobs.append(blob)
    names = sorted(loop)
    n = len(loop[names[0]])
    head = b"TOWN" + struct.pack("<iiii", VERSION, n, len(names), len(table))
    for k in names:
        v = np.asarray(loop[k], "<f4")
        assert v.shape == (n,), k
        head += struct.pack("<16s", k.encode()) + v.tobytes()
    text = (notes or "").encode()
    head += struct.pack("<i", len(text)) + text
    data = head + b"".join(table) + b"".join(blobs)
    open(path, "wb").write(data)
    print("town %.2f MB, %d tiles, %d trees |" % (len(data) / 1e6, len(table), len(trees)), ", ".join("%s %dk/%dk" % (m, a // 1000, b // 1000) for m, (a, b) in stats.items()), "(vertices/triangles)")
