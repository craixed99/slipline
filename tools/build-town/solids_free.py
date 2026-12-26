"""Buildings guessed from outlines (free map data): heights and roof shapes are mostly made up."""
import math
import random

import numpy as np
import shapely
import shapely.geometry as sg

from houses import Solid

KIND = {"garage": "garage", "garages": "garage", "church": "church", "office": "office", "commercial": "office", "industrial": "hall", "warehouse": "hall", "retail": "hall", "shed": "shed", "public": "office", "civic": "office", "school": "office", "kindergarten": "office", "apartments": "block"}


def solids(buildings, terrain, seed=4):
    """buildings: (outline polygon, properties)."""
    out = []
    for i, (g, p) in enumerate(buildings):
        rng = random.Random(seed * 7919 + i)
        g = sg.polygon.orient(sg.Polygon(g.exterior).simplify(0.2))
        if g.area < 9 or not g.is_valid:
            continue
        q = np.asarray(g.exterior.coords)[:-1]
        z = terrain.ground(q[:, 0], q[:, 1])
        ground, low = float(np.median(z)), float(z.min()) - 0.7
        rect = np.asarray(g.minimum_rotated_rectangle.exterior.coords)[:4]
        e1, e2 = rect[1] - rect[0], rect[2] - rect[1]
        if np.linalg.norm(e1) < np.linalg.norm(e2):
            e1, e2 = e2, e1
        ax = e1 / (np.linalg.norm(e1) + 1e-9)
        no = np.array([-ax[1], ax[0]])
        half, mid = np.linalg.norm(e2) / 2, rect.mean(0)
        kind = KIND.get(p.get("class"), "")
        pitched = 38 < g.area < 430 and p.get("roof_shape") != "flat" and kind in ("", "block", "church")
        floors = p.get("num_floors") or (1 if g.area < 52 else rng.choice([1, 2, 2, 2, 3]) if g.area < 230 else rng.choice([2, 3, 3, 4]))
        if kind == "church":
            floors = 2
        height = p["height"] if p.get("height") else floors * 2.85 + 0.4 if kind != "hall" else 7.0
        rise = min(half * math.tan(math.radians(rng.uniform(36, 47))), 6.0) if pitched else 0.0
        eaves = ground + height

        def top(xy):
            return eaves + rise * (1 - np.minimum(1, np.abs((np.asarray(xy) - mid) @ no) / half)) if pitched else np.full(len(xy), eaves)

        walls = []
        for a, b in zip(q, np.roll(q, -1, 0)):
            da, db = (a - mid) @ no, (b - mid) @ no
            pts = [a] + ([a + (b - a) * da / (da - db)] if pitched and da * db < -1e-6 else []) + [b]
            h = top(np.array(pts))
            walls.append(np.array([(a[0], a[1], low), (b[0], b[1], low)] + [(x, y, t) for (x, y), t in list(zip(pts, h))[::-1]]))
        roofs = []
        sides = [g] if not pitched else [g.intersection(sg.Polygon([mid - ax * 99, mid + ax * 99, mid + ax * 99 + no * s * 99, mid - ax * 99 + no * s * 99])) for s in (1, -1)]
        for part in sides:
            for r in getattr(part, "geoms", [part]):
                if r.geom_type == "Polygon" and r.area > 0.3:
                    c = np.asarray(sg.polygon.orient(r).exterior.coords)[:-1]
                    roofs.append(np.c_[c, top(c)])
        out.append(Solid(g, walls, roofs, ground, eaves, kind, 0 if kind in ("hall", "church") else floors, roof_colour=p.get("roof_colour")))
    return out
