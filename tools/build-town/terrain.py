"""Heights of the ground.

natural(x, y)  the terrain model: official 1 m data where work/dgm1/ has it (heights_official.py), otherwise free 25 m
               height tiles.
ground(x, y)   what the game shows: the same, but smooth along and across streets (as real streets are), blending
               back into the natural terrain beside them.
"""
import math
import os
import urllib.request

import numpy as np
import shapely
from scipy.ndimage import distance_transform_edt, gaussian_filter, map_coordinates
from shapely import STRtree

import heights_official
from common import WORK, local, lonlat, smoothstep

STEP = 2.0  # raster spacing (m)
KERB_H = 0.12  # pavements lie this much above the asphalt (m)
TILES = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium"


def _tile(z, x, y):
    f = os.path.join(WORK, "dem", f"{z}_{x}_{y}.png")
    if not os.path.exists(f):
        os.makedirs(os.path.dirname(f), exist_ok=True)
        urllib.request.urlretrieve(f"{TILES}/{z}/{x}/{y}.png", f)
    from PIL import Image

    a = np.asarray(Image.open(f).convert("RGB")).astype(float)
    return a[..., 0] * 256 + a[..., 1] + a[..., 2] / 256 - 32768


def free_heights(xy, z):
    """Heights (m) at local points from the free global tiles (Terrain Tiles on AWS)."""
    ll = lonlat(xy)
    n = 2**z
    px = (ll[..., 0] + 180) / 360 * n * 256 - 0.5
    lat = np.radians(ll[..., 1])
    py = (1 - np.arcsinh(np.tan(lat)) / math.pi) / 2 * n * 256 - 0.5
    x0, x1, y0, y1 = (int(v) // 256 for v in (px.min(), px.max() + 1, py.min(), py.max() + 1))
    big = np.block([[_tile(z, x, y) for x in range(x0, x1 + 1)] for y in range(y0, y1 + 1)])
    return map_coordinates(big, [py - y0 * 256, px - x0 * 256], order=1, mode="nearest")


class Terrain:
    def __init__(self, box):
        self.x0, self.y0, x1, y1 = box
        self.nx, self.ny = int((x1 - self.x0) / STEP) + 1, int((y1 - self.y0) / STEP) + 1
        gx, gy = np.meshgrid(self.x0 + np.arange(self.nx) * STEP, self.y0 + np.arange(self.ny) * STEP, indexing="ij")
        self.gx, self.gy = gx, gy
        h = gaussian_filter(free_heights(np.stack([gx, gy], -1), 14), 14 / STEP)
        self.source = "free tiles"
        if os.path.isdir(heights_official.FOLDER):
            h, share = self.with_official(h)
            self.source = f"official for {share:.0%}, free tiles for the rest"
        self.level = float(np.percentile(h, 2))
        self.raw = h - self.level  # heights in the game start near zero
        self.surface = self.raw

    def with_official(self, free):
        """The official heights, and beyond their edge the free ones, raised or lowered so that they meet them there."""
        a, x0, y0 = heights_official.read((self.x0 - 4, self.y0 - 4, self.gx[-1, 0] + 4, self.gy[0, -1] + 4))
        a = heights_official.softened(a, 1.0)  # taken at every second metre below
        h = map_coordinates(a, [self.gx - x0, self.gy - y0], order=1, mode="constant", cval=np.nan)
        known = np.isfinite(h)
        d, at = distance_transform_edt(~known, return_indices=True)
        gap = np.where(known, h - free, 0.0)[tuple(at)]  # at the nearest official height
        t = smoothstep(d * STEP / 120)
        gap = gap * (1 - t) + gaussian_filter(gap, 60 / STEP) * t
        return np.where(known, h, free + gap), known.mean()

    def flatten_streets(self, street_area, bridges=None, beside=1.0, blend=11.0):
        """street_area: asphalt and pavements. Their height is the terrain's, averaged over street points only."""
        on = self.mask(street_area)
        use = on & ~self.mask(bridges.buffer(9)) if bridges is not None and not bridges.is_empty else on
        w = gaussian_filter(use.astype(float), 11 / STEP)
        s = gaussian_filter(np.where(use, self.raw, 0), 11 / STEP) / np.maximum(w, 1e-9)
        wide = gaussian_filter(self.raw, 11 / STEP)
        s = np.where(w > 1e-4, s, wide)
        d = distance_transform_edt(~on) * STEP
        t = smoothstep((d - beside) / blend)
        self.street = s
        self.surface = s * (1 - t) + self.raw * t
        self.surface = np.where(d > 0, gaussian_filter(self.surface, 1.0), self.surface)
        self.away = d

    def mask(self, area):
        shapely.prepare(area)
        return shapely.contains_xy(area, self.gx, self.gy)

    def _sample(self, a, x, y):
        return map_coordinates(a, [(np.asarray(x) - self.x0) / STEP, (np.asarray(y) - self.y0) / STEP], order=1, mode="nearest")

    def natural(self, x, y):
        return self._sample(self.raw, x, y)

    def ground(self, x, y):
        return self._sample(self.surface, x, y)
