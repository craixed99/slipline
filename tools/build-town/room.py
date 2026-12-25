"""What the game's rules need to know at every metre of the loop: the room beside the road and the height across it."""
import numpy as np
import shapely
from scipy.ndimage import minimum_filter1d
from shapely import STRtree

from terrain import KERB_H

MOST = 4.2  # never more room than this beyond the asphalt (m)
ACROSS = np.arange(-16, 17) * 0.5  # places across the road where the height is stored (m, left is positive)


def left_of(loop):
    return np.stack([-np.sin(loop["heading"]), np.cos(loop["heading"])], 1)


def room(loop, solid, gates, reach=3):
    """Metres between the edge of the asphalt and the first solid thing, to the left and to the right."""
    p, half, n = loop["p"], loop["half"], len(loop["p"])
    left = left_of(loop)
    t = np.arange(-0.3, MOST + 0.05, 0.1)
    out = np.full((2, n), MOST)
    tree = STRtree(np.array(solid, object))
    for k, side in enumerate((1, -1)):
        q = p[:, None] + left[:, None] * (side * (half[:, None] + t[None]))[..., None]
        pts = shapely.points(q.reshape(-1, 2))
        hit = np.zeros(len(pts), bool)
        hit[tree.query(pts, predicate="intersects")[0]] = True
        for g in gates:
            i = np.arange(g["start"], g["end"] + 1) % n
            on = np.zeros(n, bool)
            on[i] = True
            j = np.flatnonzero(np.repeat(on, len(t)))
            wall = g["line"].buffer(0.2)
            shapely.prepare(wall)
            hit[j[shapely.intersects(wall, pts[j])]] = True
        hit = hit.reshape(n, -1)
        first = np.where(hit.any(1), t[np.argmax(hit, 1)], MOST)
        out[k] = np.minimum(MOST, minimum_filter1d(first, 2 * reach + 1, mode="wrap"))
    return out


def profile(loop, terrain, asphalt):
    """Heights across the road (cm, relative to its middle), kerbs included: one row per metre."""
    p, left = loop["p"], left_of(loop)
    q = p[:, None] + left[:, None] * ACROSS[None, :, None]
    h = terrain.ground(q[..., 0], q[..., 1]) - terrain.ground(p[:, 0], p[:, 1])[:, None]
    shapely.prepare(asphalt)
    on = shapely.contains_xy(asphalt, q[..., 0].ravel(), q[..., 1].ravel()).reshape(h.shape)
    return np.clip(np.round((h + np.where(on, 0, KERB_H)) * 100), -127, 127).astype(np.int8)
