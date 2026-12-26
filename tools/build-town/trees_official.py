"""Where the trees really stand and how tall they are: the official surface model (DOM1) minus the terrain model (DGM1).

find(...) returns one row per tree: x, y, height, width of the crown, 1 for a conifer. The files are in work/dom1/ and are
read like those of the terrain model.
"""
import os

import numpy as np
import shapely
from scipy.ndimage import distance_transform_edt, gaussian_filter, grey_opening, maximum_filter
from scipy.spatial import cKDTree

import heights_official
from common import WORK
from photo_official import STEP

FOLDER = os.path.join(WORK, "dom1")
LEAST = 2.6  # lower things are hedges, bushes and cars (m)
TALLEST = 38.0
CONIFERS = 0.16  # share of the trees above 5 m: the ones with the steepest and darkest crowns


def green(photo, x, y, r=1.4):
    """How green the photo is around some points (above 0: plants), and how light."""
    n = max(1, int(round(2 * r / STEP)) | 1)
    i, j = ((photo.y1 - y) / STEP).astype(int), ((x - photo.x0) / STEP).astype(int)
    ok = (i >= 0) & (j >= 0) & (i < photo.known.shape[0]) & (j < photo.known.shape[1])
    i, j = np.where(ok, i, 0), np.where(ok, j, 0)
    s = np.stack([gaussian_filter(photo.rgb[..., k].astype(np.float32), n / 3, truncate=2)[i, j] for k in range(3)], -1)
    ok &= photo.known[i, j]
    return np.where(ok, 2 * s[:, 1] - s[:, 0] - s[:, 2], np.nan), s.mean(1)


def find(line, houses, photo=None, reach=640.0, thin=((60, 1.0), (250, 1.25), (1e9, 1.7))):
    """line: the driven line; houses: outlines where they really stand; thin: up to this distance, crowns count as this much
    wider than they are (so far away, fewer trees stand for a wood)."""
    x0, y0, x1, y1 = line.buffer(reach).bounds
    top, ax, ay = heights_official.read((x0, y0, x1, y1), FOLDER)
    base, bx, by = heights_official.read((x0, y0, x1, y1))
    if (ax, ay) != (bx, by):
        raise SystemExit("surface and terrain model do not lie on the same grid")
    h = np.nan_to_num(top - base, nan=0.0)
    h[(h < 0) | (h > 70)] = 0
    X, Y = np.meshgrid(ax + np.arange(h.shape[0]), ay + np.arange(h.shape[1]), indexing="ij")
    tree = shapely.STRtree(np.array(houses, object))
    p = shapely.points(X[h > 1], Y[h > 1])
    built = np.zeros(h.shape, bool)
    on = np.zeros(len(p), bool)
    on[np.unique(tree.query(p, predicate="dwithin", distance=1.1)[0])] = True
    built[h > 1] = on
    h[built] = 0
    h = grey_opening(h, size=(2, 2))  # without wires, lamps and poles
    soft = gaussian_filter(h, 0.8)
    rows = []
    for size in (3, 5, 7, 9, 11):  # the taller a tree, the further away is the next one
        w = np.clip(1.6 + 0.40 * soft, 3, 11)
        m = (np.clip(2 * np.round((w - 1) / 2) + 1, 3, 11) == size) & (soft == maximum_filter(soft, size=size)) & (soft > 0.75 * LEAST) & (h > LEAST)
        rows += list(np.argwhere(m))
    at = np.array(rows)
    x, y, tall = X[at[:, 0], at[:, 1]], Y[at[:, 0], at[:, 1]], np.minimum(h[at[:, 0], at[:, 1]], TALLEST)
    leaf = np.argwhere(h > 1.5)
    d, who = cKDTree(at).query(leaf)
    mine = (h[leaf[:, 0], leaf[:, 1]] > 0.45 * tall[who]) & (d < 0.6 * tall[who] + 1.5)
    crown = 2 * np.sqrt(np.bincount(who[mine], minlength=len(at)) / np.pi)
    away = shapely.distance(line, shapely.points(x, y))
    ok = (away < reach) & (crown > 1.3)
    dark = np.zeros(len(x))
    if photo is not None:
        g, light = green(photo, x, y)
        ok &= ~((g < 9) | ((light > 150) & (g < 14)))  # sheds, cars and what else is not in the house model
        dark = np.where(np.isfinite(g), (np.nanmedian(light) - light) / 25, 0)
    a = np.arange(12) * np.pi / 6
    i, j = (np.clip(at[:, k, None] + np.round(2 * f(a)).astype(int), 0, h.shape[k] - 1) for k, f in enumerate((np.cos, np.sin)))
    steep = (tall - h[i, j].mean(1)) / np.sqrt(tall)
    needles = (steep - np.median(steep)) / steep.std() + dark
    needles = (needles > np.quantile(needles[ok & (tall > 5)], 1 - CONIFERS)) & (tall > 5)
    x, y, tall, crown, needles, away = (v[ok] for v in (x, y, tall, crown, needles, away))
    keep, taken = [], cKDTree(np.c_[x, y])
    gone = np.zeros(len(x), bool)
    more = np.array([next(k for r, k in thin if a < r) for a in away])
    for i in np.argsort(-tall):
        if gone[i]:
            continue
        keep.append(i)
        if more[i] > 1:
            for j in taken.query_ball_point((x[i], y[i]), 0.5 * crown[i] * more[i]):
                gone[j] |= j != i
    keep = np.array(keep)
    print(f"   {len(keep)} trees stand within {reach:.0f} m of the road ({(away[keep] < 60).sum()} of them within 60 m), {np.median(tall[keep]):.1f} m tall in the middle")
    return np.c_[x, y, tall, np.minimum(crown * more, 16), needles][keep]
