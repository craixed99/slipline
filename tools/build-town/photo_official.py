"""The colours of the roofs, seen on the official aerial photos (DOP20).

roofs(photo, buildings, streets) finds the colour of every roof. A photo has the light and the haze of its day in it; both are taken
out again. No picture ends up in the game, only one colour per roof.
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


def linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def coded(c):
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - 0.055)


class Light:
    """Takes the haze and the light of the photo's day out of its colours. The haze is what the darkest places have in common,
    the light is what makes the streets' asphalt look the way it does, which is known to be grey."""

    ASPHALT = 0.17  # share of the light that sunlit asphalt gives back
    RED = 3.2  # the photos show the difference between clay and slate this many times weaker than it is

    def __init__(self, photo, streets):
        self.haze = linear(np.percentile(photo.rgb[photo.known][::50], 0.3, axis=0) / 255)
        x0, y0, x1, y1 = streets.bounds
        x, y = np.random.default_rng(1).uniform((x0, y0), (x1, y1), (600000, 2)).T
        on = shapely.contains_xy(streets, x, y)
        i, j = ((photo.y1 - y[on]) / STEP).astype(int), ((x[on] - photo.x0) / STEP).astype(int)
        ok = (i >= 0) & (j >= 0) & (i < photo.known.shape[0]) & (j < photo.known.shape[1])
        c = photo.rgb[i[ok], j[ok]][photo.known[i[ok], j[ok]]].astype(float)
        lo, hi = np.percentile(c.mean(1), (45, 85))  # in the sun, and no cars or white lines
        self.asphalt = linear(np.median(c[(c.mean(1) > lo) & (c.mean(1) < hi)], 0) / 255)
        print(f"   haze {np.round(255 * coded(self.haze))}, asphalt {np.round(255 * coded(self.asphalt))}")

    def real(self, seen):
        """The colour of a thing itself, from how the photo shows it (0..255)."""
        c = np.maximum((linear(np.asarray(seen) / 255) - self.haze) / (self.asphalt - self.haze), 0.02) * self.ASPHALT
        light = float(np.clip(c @ (0.2126, 0.7152, 0.0722), 0.045, 0.42))
        c = coded(c)
        red = float(np.clip((np.log(c[0] / c[2]) - 0.05) * self.RED, -0.06, 0.95))  # from slate to new clay tiles
        c = linear(np.array([1, np.exp(-0.68 * red), np.exp(-red)]) * 0.5)
        return tuple(float(v) for v in np.minimum(coded(c * light / (c @ (0.2126, 0.7152, 0.0722))), 0.95))


def slope(r):
    """How far a surface is from level: 0 for a flat roof."""
    a, b = r, np.roll(r, -1, 0)
    n = np.cross(a, b).sum(0)
    return np.hypot(n[0], n[1]) / max(1e-9, abs(n[2]))


def roofs(photo, buildings, streets):
    """Writes the colours of its roofs into the data of every building: roof_colour of what slopes, flat_colour of what is flat.

    buildings: (outline, data); streets: an area that is asphalt."""
    light, seen = Light(photo, streets), 0
    for g, d in buildings:
        parts = dict(roof_colour=[], flat_colour=[])
        for r in d.get("roofs", ()):
            s = slope(r)
            if s < 8:  # not the side of a dormer
                parts["roof_colour" if s > 0.23 else "flat_colour"].append(shapely.Polygon(r[:, :2]).buffer(0.01))
        if not any(parts.values()):
            parts["roof_colour"] = [g]
        found = False
        for name, shapes in parts.items():
            c = photo.colour(shapely.union_all(shapes)) if shapes else None
            d[name] = None if c is None else light.real(c)
            found |= c is not None
        seen += found
    print(f"   the photos show {seen} of {len(buildings)} roofs")
