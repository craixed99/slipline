"""The colours of the roofs, seen on the official aerial photos (DOP20).

roofs(outlines) says for every building which of the game's roof colours suits it best, or None where the photos show no
roof. The colours themselves stay the game's own: a photo has the light and the haze of its day in it.
The pictures are in work/dop/, folders inside it included: .tif, or .jpg and .png with a world file beside them.
"""
import glob
import os

import numpy as np
import shapely
from PIL import Image

from common import E0, N0, WORK

FOLDER = os.path.join(WORK, "dop")
STEP = 0.4  # metres per pixel
WORLD = {".jpg": ".jgw", ".jpeg": ".jgw", ".png": ".pgw", ".tif": ".tfw", ".tiff": ".tfw"}
Image.MAX_IMAGE_PIXELS = None


def place_of(im, path):
    """Where a picture lies: east and north of the middle of its first pixel, width and height of a pixel in metres."""
    tags = getattr(im, "tag_v2", {})
    if 33922 in tags:
        (dx, dy), (i, j, _, e, n) = tags[33550][:2], tags[33922][:5]
        keys = np.array(tags.get(34735, ()), int).reshape(-1, 4)
        half = 0.0 if any(k[0] == 1025 and k[3] == 2 for k in keys) else 0.5  # the corner belongs to a point or to an area
        return e + (half - i) * dx, n - (half - j) * dy, dx, dy
    stem, end = os.path.splitext(path)
    dx, _, _, dy, e, n = (float(v) for v in open(stem + WORLD[end.lower()]).read().split()[:6])
    return e, n, dx, -dy


class Photo:
    def __init__(self, box):
        self.x0, self.y1 = float(np.floor(box[0])), float(np.ceil(box[3]))
        w, h = int((box[2] - self.x0) / STEP) + 1, int((self.y1 - box[1]) / STEP) + 1
        self.rgb = np.zeros((h, w, 3), np.uint8)
        self.known = np.zeros((h, w), bool)
        x, y = self.x0 + (np.arange(w) + 0.5) * STEP, self.y1 - (np.arange(h) + 0.5) * STEP
        for path in sorted(glob.glob(os.path.join(FOLDER, "**", "*"), recursive=True)):
            if os.path.splitext(path)[1].lower() not in WORLD:
                continue
            im = Image.open(path)
            e, n, dx, dy = place_of(im, path)
            k = max(1, int(round(STEP / dx)))
            im = (im if im.mode == "RGB" else im.convert("RGB")).reduce(k)
            e, n, dx, dy = e + (k - 1) / 2 * dx, n - (k - 1) / 2 * dy, dx * k, dy * k
            j, i = np.round((x - e + E0 + (32e6 if e > 1e7 else 0)) / dx).astype(int), np.round((n - N0 - y) / dy).astype(int)
            a, b = np.flatnonzero((i >= 0) & (i < im.height)), np.flatnonzero((j >= 0) & (j < im.width))
            if len(a) and len(b):
                self.rgb[a[0] : a[-1] + 1, b[0] : b[-1] + 1] = np.asarray(im)[np.ix_(i[a], j[b])]
                self.known[a[0] : a[-1] + 1, b[0] : b[-1] + 1] = True
            print(f"   {os.path.basename(path)}: {len(a) * STEP:.0f} x {len(b) * STEP:.0f} m")

    def colour(self, shape):
        """The middle colour of a roof's sunlit part, without what grows over it and without its skylights."""
        inner = shape.buffer(-0.8)
        if inner.area < 6:
            inner = shape.buffer(-0.3)
        if inner.is_empty:
            return None
        x0, y0, x1, y1 = inner.bounds
        j0, j1, i0, i1 = int((x0 - self.x0) / STEP), int((x1 - self.x0) / STEP) + 1, int((self.y1 - y1) / STEP), int((self.y1 - y0) / STEP) + 1
        if j0 < 0 or i0 < 0 or j1 > self.rgb.shape[1] or i1 > self.rgb.shape[0]:
            return None
        x, y = np.meshgrid(self.x0 + (np.arange(j0, j1) + 0.5) * STEP, self.y1 - (np.arange(i0, i1) + 0.5) * STEP)
        on = shapely.contains_xy(inner, x, y) & self.known[i0:i1, j0:j1]
        c = self.rgb[i0:i1, j0:j1][on].astype(float)
        green = (c[:, 1] > 1.03 * c[:, 0]) & (c[:, 1] > 1.05 * c[:, 2])
        if (~green).sum() < 12 or green.mean() > 0.7:
            return None
        c = c[~green]
        light = c.mean(1)
        lo, hi = np.percentile(light, (45, 92))
        return np.median(c[(light >= lo) & (light <= hi)], 0)


def suits(seen, choice):
    """For every colour seen (rows of red, green, blue) the most similar one of the choice, given as (colour, share)."""
    red = lambda c: np.log(np.maximum(c[:, 0], 0.01) / np.maximum(c[:, 2], 0.01))
    light = lambda c: np.log(c.mean(1))
    of, share = np.array([c for c, _ in choice], float), np.array([s for _, s in choice], float)
    lo, hi = np.percentile(red(seen), (5, 90))  # slate and new clay tiles: every town has both
    r = red(of).min() + (red(seen) - lo) / max(hi - lo, 0.25) * (red(of).max() - red(of).min())
    typical = np.average(light(of), weights=share)
    v = typical + light(seen) - np.median(light(seen))
    away = ((r[:, None] - red(of)) / 0.25) ** 2 + ((v[:, None] - light(of)) / 0.35) ** 2
    return away.argmin(1)


def roofs(outlines, choice):
    b = np.array([g.bounds for g in outlines])
    photo = Photo((b[:, 0].min() - 5, b[:, 1].min() - 5, b[:, 2].max() + 5, b[:, 3].max() + 5))
    seen = [photo.colour(g) for g in outlines]
    some = [k for k, c in enumerate(seen) if c is not None]
    out = [None] * len(outlines)
    if len(some) > 20:
        for k, best in zip(some, suits(np.array([seen[k] for k in some]) / 255, choice)):
            out[k] = choice[best][0]
    print(f"   the photos show {len(some)} of {len(outlines)} roofs")
    return out
