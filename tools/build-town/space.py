"""Makes room for the loop: gently pushes the town away from the driven line where houses stand too close.

The real streets are narrower than a drift needs, and eased corners cut across front gardens. Moving single houses would
tear terraces apart, so everything is displaced by one smooth field: full strength at the kerb, fading out over 70 m.
"""
import numpy as np
import shapely
from scipy.ndimage import gaussian_filter1d, maximum_filter1d
from scipy.spatial import cKDTree

from common import smoothstep
from regions import WALK

GAP = 0.4  # between the pavement and the nearest wall (m)
REACH = 75.0


class Space:
    def __init__(self, loop):
        self.p, self.half, self.n = loop["p"], loop["half"], len(loop["p"])
        d = np.roll(self.p, -1, 0) - np.roll(self.p, 1, 0)
        d /= np.linalg.norm(d, axis=1)[:, None]
        self.left = np.stack([-d[:, 1], d[:, 0]], 1)
        self.tree = cKDTree(self.p)
        self.shift = np.zeros((2, self.n))  # metres outward on the left and right side

    def __call__(self, xy):
        q = np.asarray(xy, float).reshape(-1, 2)
        out = q.copy()
        near = self.tree.query_ball_point(q, REACH)
        for i, idx in enumerate(near):
            if not idx:
                continue
            idx = np.asarray(idx)
            v = q[i] - self.p[idx]
            d = np.sqrt((v**2).sum(1)) + 1e-9
            side = np.where((v * self.left[idx]).sum(1) > 0, 0, 1)
            s = self.shift[side, idx] * smoothstep(d / 2.2) * (1 - smoothstep((d - 16) / (REACH - 16)))
            w = 1 / (d * d + 1) ** 4
            out[i] += (v / d[:, None] * (s * w)[:, None]).sum(0) / w.sum()
        return out.reshape(np.shape(xy))

    def move(self, geom):
        return shapely.transform(geom, self)

    def need(self, i):
        return self.half[i] + WALK + GAP

    def aside(self, poly):
        """A footprint the line runs through, moved as a whole to the side where most of it stands."""
        for _ in range(4):
            c = np.asarray(shapely.segmentize(poly, 1.0).exterior.coords)[:-1]
            m = np.asarray(poly.centroid.coords[0])
            i0 = self.tree.query(m)[1]
            sign = 1 if (m - self.p[i0]) @ self.left[i0] > 0 else -1
            d, i = self.tree.query(c)
            out = ((c - self.p[i]) * self.left[i]).sum(1) * sign  # distance from the line, negative on the wrong side
            k = int(np.argmin(np.where(d < 30, out, 99)))
            if out[k] >= 2.4:
                break
            poly = shapely.transform(poly, lambda q: q + self.left[i[k]] * sign * (2.5 - out[k]))
        return poly

    def fit(self, footprints, most=8.0):
        """Grow the displacement until the footprints keep their distance.

        Returns the footprints (some moved as a whole first), with None for those that cannot stay: they stand in the
        way, or in a wedge between two parts of the loop.
        """
        line = shapely.linestrings(self.p[np.r_[np.arange(self.n), 0]])
        shapely.prepare(line)
        place = list(footprints)
        for j in np.flatnonzero(shapely.distance(line, np.array(place)) < 2.4):
            g = self.aside(place[j])
            place[j] = g if g.centroid.distance(place[j].centroid) < most else None
        while True:
            self.shift[:] = 0
            lack = self._grow(line, place)
            if lack.max() < 0.3:
                return place
            for j in np.flatnonzero(lack > max(0.3, lack.max() * 0.6)):
                place[j] = None

    def _grow(self, line, place, rounds=9, most=7.0):
        lack = np.zeros(len(place))
        near = [j for j, g in enumerate(place) if g is not None and line.distance(g) < self.half.max() + WALK + GAP + 1]
        pts = [np.asarray(shapely.segmentize(place[j], 2.0).exterior.coords)[:-1] for j in near]
        for r in range(rounds):
            grow = np.zeros_like(self.shift)
            for j, c in zip(near, pts):
                q = self(c)
                d, i = self.tree.query(q)
                miss = self.need(i) - d
                lack[j] = max(0, miss.max())
                for k in np.flatnonzero(miss > 0.02):
                    for at in self.tree.query_ball_point(self.p[i[k]], 0.75):  # also the same place on the other pass
                        side = 0 if (q[k] - self.p[at]) @ self.left[at] > 0 else 1
                        grow[side, at] = max(grow[side, at], miss[k])
            if lack.max(initial=0) < 0.15:
                break
            self.shift += gaussian_filter1d(maximum_filter1d(grow, 25, axis=1, mode="wrap"), 7, axis=1, mode="wrap")
            self.shift = np.minimum(self.shift, most)
        return lack
