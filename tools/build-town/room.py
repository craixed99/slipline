"""What the game's rules need to know at every metre of the loop: firm ground and room beside it, and the height across it."""
import numpy as np
import shapely
from scipy.ndimage import gaussian_filter1d, minimum_filter1d
from shapely import STRtree

import trees
from terrain import KERB_H

SIGHT = 12.0  # the camera never goes further than this beyond the asphalt (m)
MOST = 6.0  # never more room than this beyond the asphalt (m)
FINE = 0.25  # rays are cast this far apart along the road (m); every metre keeps the shortest of its own
ACROSS = np.arange(-22, 23) * 0.5  # places across the road where the height is stored (m, left is positive)


def left_of(heading):
    return np.stack([-np.sin(heading), np.cos(heading)], -1)


def crowns(planted):
    """Tree crowns the driving camera could end up in."""
    for x, y, _, h, _, kind, *_ in planted:
        r = trees.reach(trees.KINDS[int(kind) % len(trees.KINDS)], h)
        if r > 0:
            yield shapely.Point(x, y).buffer(r, 8)


def room(loop, solid, gates=(), most=MOST):
    """Metres between the edge of the asphalt and the first solid thing, to the left and to the right."""
    n, k = len(loop["p"]), int(round(1 / FINE))
    at = (np.arange(n * k) - k // 2) * FINE  # the rays of metre i lie within half a metre of it
    i = np.floor(at).astype(int)
    f = (at - i)[:, None]
    p = loop["p"][i % n] * (1 - f) + loop["p"][(i + 1) % n] * f
    turn = loop["heading"][(i + 1) % n] - loop["heading"][i % n]
    h = loop["heading"][i % n] + f[:, 0] * ((turn + np.pi) % (2 * np.pi) - np.pi)
    half = np.repeat(loop["half"], k)
    left = left_of(h)
    t = np.arange(-0.3, most + 0.05, 0.1)
    tree = STRtree(np.array(solid, object))
    out = np.full((2, n), most)
    for j, side in enumerate((1, -1)):
        q = p[:, None] + left[:, None] * (side * (half[:, None] + t[None]))[..., None]
        pts = shapely.points(q.reshape(-1, 2))
        hit = np.zeros(len(pts), bool)
        hit[tree.query(pts, predicate="intersects")[0]] = True
        for g in gates:  # barriers count only while they are closed
            on = np.zeros(n, bool)
            on[np.arange(g["start"], g["end"] + 1) % n] = True
            some = np.flatnonzero(np.repeat(on, k * len(t)))
            wall = g["line"].buffer(0.2)
            shapely.prepare(wall)
            hit[some[shapely.intersects(wall, pts[some])]] = True
        hit = hit.reshape(len(p), -1)
        first = np.where(hit.any(1), t[np.argmax(hit, 1)], most)
        out[j] = np.minimum(most, first.reshape(n, k).min(1))
    return out


def profile(loop, terrain, asphalt):
    """Heights across the road (cm, relative to its middle), kerbs included: one row per metre."""
    p, left = loop["p"], left_of(loop["heading"])
    q = p[:, None] + left[:, None] * ACROSS[None, :, None]
    h = terrain.ground(q[..., 0], q[..., 1]) - terrain.ground(p[:, 0], p[:, 1])[:, None]
    shapely.prepare(asphalt)
    on = shapely.contains_xy(asphalt, q[..., 0].ravel(), q[..., 1].ravel()).reshape(h.shape)
    return np.clip(np.round((h + np.where(on, 0, KERB_H)) * 100), -127, 127).astype(np.int8)


def sight(loop, tall):
    """Room for the camera beside the road: the same to houses and trees only, changing gently along the road."""
    near = minimum_filter1d(room(loop, tall, most=SIGHT), 13, axis=1, mode="wrap")
    return gaussian_filter1d(near, 2.5, axis=1, mode="wrap")
