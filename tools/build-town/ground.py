"""The ground as meshes: every area is cut into cells that follow the terrain, fine near the loop and coarse far away."""
import math

import numpy as np
import shapely
import shapely.geometry as sg
from scipy.spatial import cKDTree
from shapely import STRtree

from common import smoothstep
from mesh import triangulate
from regions import polygons
from terrain import KERB_H

TILE = 128.0
FINE = 4.0
LEVELS = [(8.0, 34), (16.0, 90), (32.0, 190), (64.0, 380)]  # cell size (m), used beyond this distance from the loop (m)
NOISE = np.random.default_rng(3).random((64, 64))


def noise(x, y, size):
    """Smooth random numbers 0..1 with bumps of the given size (m)."""
    u, v = np.asarray(x) / size, np.asarray(y) / size
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    a, b = smoothstep(u - i), smoothstep(v - j)
    n = lambda p, q: NOISE[p % 64, q % 64]
    return (n(i, j) * (1 - a) + n(i + 1, j) * a) * (1 - b) + (n(i, j + 1) * (1 - a) + n(i + 1, j + 1) * a) * b


class Ground:
    def __init__(self, terrain, loop, box, walls):
        """box: x0, y0, x1, y1 in metres; walls: footprints of the houses, which darken the ground next to them."""
        self.t = terrain
        self.x0, self.y0 = math.floor(box[0] / TILE) * TILE, math.floor(box[1] / TILE) * TILE
        self.tx, self.ty = math.ceil((box[2] - self.x0) / TILE), math.ceil((box[3] - self.y0) / TILE)
        tree = cKDTree(loop["p"])
        cells = np.array([(self.x0 + i * TILE, self.y0 + j * TILE, 64.0) for i in np.arange(0, self.tx, 0.5) for j in np.arange(0, self.ty, 0.5)])
        done = []
        for size, limit in LEVELS[::-1]:
            c = cells[:, :2] + size / 2
            far = tree.query(c)[0] - size * 0.71 > limit
            done.append(cells[far])
            r, h = cells[~far], size / 2
            cells = np.concatenate([np.c_[r[:, 0] + dx * h, r[:, 1] + dy * h, np.full(len(r), h)] for dx in (0, 1) for dy in (0, 1)])
        cells = np.concatenate(done + [cells])
        self.cells = cells
        nx, ny = int(self.tx * TILE / FINE) + 1, int(self.ty * TILE / FINE) + 1
        corner = np.zeros((nx, ny), bool)
        ix, iy, n = ((cells[:, 0] - self.x0) / FINE).astype(int), ((cells[:, 1] - self.y0) / FINE).astype(int), (cells[:, 2] / FINE).astype(int)
        for a, b in ((0, 0), (1, 0), (1, 1), (0, 1)):
            corner[ix + a * n, iy + b * n] = True
        self.shapes = []
        for x, y, k in zip(ix, iy, n):  # outline of each cell with the corners of finer neighbours on its edges
            r = np.arange(k)
            p = np.concatenate([np.c_[x + r, np.full(k, y)], np.c_[np.full(k, x + k), y + r], np.c_[x + k - r, np.full(k, y + k)], np.c_[np.full(k, x), y + k - r]])
            p = p[corner[p[:, 0], p[:, 1]]]
            self.shapes.append(sg.Polygon(p * FINE + (self.x0, self.y0)))
        self.shapes = np.array(self.shapes, object)
        self.tile_of = ((cells[:, 0] - self.x0) // TILE).astype(int) * self.ty + ((cells[:, 1] - self.y0) // TILE).astype(int)
        self.walls = STRtree(walls) if len(walls) else None
        self.wall_list = walls

    def height(self, xy, lift):
        return self.t.ground(xy[..., 0], xy[..., 1]) + lift

    def normals(self, xy):
        e = 2.0
        gx = (self.t.ground(xy[..., 0] + e, xy[..., 1]) - self.t.ground(xy[..., 0] - e, xy[..., 1])) / (2 * e)
        gy = (self.t.ground(xy[..., 0], xy[..., 1] + e) - self.t.ground(xy[..., 0], xy[..., 1] - e)) / (2 * e)
        n = np.stack([-gx, -gy, np.ones_like(gx)], -1)
        return n / np.linalg.norm(n, axis=-1, keepdims=True)

    def shade(self, xy):
        """Darker close to walls."""
        q = xy.reshape(-1, 2)
        s = np.ones(len(q))
        if self.walls is not None:
            (i, _), d = self.walls.query_nearest(shapely.points(q), max_distance=1.6, return_distance=True, all_matches=False)
            s[i] = 0.55 + 0.45 * smoothstep(d / 1.4)
        return s.reshape(xy.shape[:-1])

    def tiles(self):
        """(number, box) of every tile."""
        for i in range(self.tx):
            for j in range(self.ty):
                x, y = self.x0 + i * TILE, self.y0 + j * TILE
                yield i * self.ty + j, sg.box(x, y, x + TILE, y + TILE)

    def cover(self, bag, k, area, mat, tint, scale, lift=KERB_H, vary=0.06, vary_size=9.0, angle=0.0, soft=True):
        """Cover an area inside tile k. scale: metres per texture; tint: colour, varied a little from place to place."""
        if area.is_empty:
            return
        cells = self.shapes[self.tile_of == k]
        shapely.prepare(area)
        hit = shapely.intersects(area, cells)
        full = np.zeros(len(cells), bool)
        full[hit] = shapely.covers(area, cells[hit])
        out = [self._whole(g) for g in cells[full]]
        out += [triangulate(g) for g in shapely.intersection(area, cells[hit & ~full]) if g.area > 2e-3]
        out = [t for t in out if len(t)]
        if not out:
            return
        t = np.concatenate(out)
        P = np.concatenate([t, self.height(t, lift)[..., None]], -1)
        ca, sa = math.cos(angle), math.sin(angle)
        uv = np.stack([t[..., 0] * ca + t[..., 1] * sa, t[..., 1] * ca - t[..., 0] * sa], -1) / scale
        uv -= np.floor(uv.reshape(-1, 2).min(0))
        v = 1 + vary * 2 * (noise(t[..., 0], t[..., 1], vary_size) - 0.5) + vary * 1.2 * (noise(t[..., 0] + 77, t[..., 1] - 31, vary_size * 4.3) - 0.5)
        col = np.clip(np.asarray(tint, float) * v[..., None], 0, 1)
        bag.add(mat, P, uv, col, self.shade(t) if soft else 1.0, self.normals(t))

    @staticmethod
    def _whole(g):
        c = np.asarray(g.exterior.coords)[:-1]
        if len(c) == 4:
            return np.array([[c[0], c[1], c[2]], [c[0], c[2], c[3]]])
        m = np.asarray(g.envelope.centroid.coords[0])
        return np.stack([np.broadcast_to(m, c.shape), c, np.roll(c, -1, 0)], 1)

    def kerbs(self, bag, asphalt, near, col=(0.70, 0.69, 0.67)):
        """The vertical faces between the road and everything beside it."""
        for p in polygons(asphalt):
            for ring in [sg.polygon.orient(p).exterior] + list(sg.polygon.orient(p).interiors):
                c = np.asarray(shapely.segmentize(ring, 4.0).coords)
                a, b = c[:-1], c[1:]
                ok = np.linalg.norm(b - a, axis=1) > 1e-3
                a, b = a[ok], b[ok]
                za, zb = self.height(a, 0), self.height(b, 0)
                e = (b - a) / np.linalg.norm(b - a, axis=1)[:, None]
                n = np.c_[-e[:, 1], e[:, 0], np.zeros(len(e))]  # towards the road: it lies to the left of its outline
                top = KERB_H + 0.005
                bag.quads("atlas", np.c_[b, zb - 0.05], np.c_[a, za - 0.05], np.c_[a, za + top], np.c_[b, zb + top], [[SOLID] * 4], col, [[0.55, 0.55, 0.95, 0.95]], n)


import atlas  # noqa: E402  (only for the plain cell)

SOLID = atlas.uv("hall", 11)[:2]
