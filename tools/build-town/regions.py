"""Areas on the map: asphalt, pavements, water, green; as clean polygons without overlaps."""
import numpy as np
import shapely
import shapely.geometry as sg

from common import features

WALK = 2.6  # pavement beside the loop, kerb included (m)
SIDE_WALK = 1.6  # beside other streets
KERB = 0.14
PAVED_SIDES = {"primary", "secondary", "tertiary", "residential", "unclassified", "living_street"}


def polygons(g):
    if g.is_empty:
        return []
    if g.geom_type == "Polygon":
        return [g]
    return [p for p in getattr(g, "geoms", []) for p in polygons(p)]


def area(geoms):
    ps = [p for g in geoms for p in polygons(g)]
    return shapely.union_all(ps) if ps else sg.Polygon()


def ribbon(line, half):
    """Polygon of a street with changing width (closed line: list of pieces that overlap a little)."""
    n = len(line)
    d = np.roll(line, -1, 0) - np.roll(line, 1, 0)
    nrm = np.stack([-d[:, 1], d[:, 0]], 1) / np.linalg.norm(d, axis=1)[:, None]
    out = []
    for a in range(0, n, 40):
        i = np.arange(a, a + 42) % n
        out.append(sg.Polygon(np.vstack([line[i] + nrm[i] * half[i, None], (line[i] - nrm[i] * half[i, None])[::-1]])).buffer(0))
    return shapely.union_all(out)


def fill_small_holes(g, smallest):
    return area(sg.Polygon(p.exterior, [r for r in p.interiors if sg.Polygon(r).area > smallest]) for p in polygons(g))


def streets(loop, sides):
    """Areas of asphalt and pavement."""
    main = ribbon(loop["p"], loop["half"])
    parts, walks = [], [main.buffer(WALK)]
    for line, width, cls, _ in sides:
        g = sg.LineString(line).buffer(width / 2, cap_style="flat", join_style="round")
        parts.append(g)
        if cls in PAVED_SIDES:
            walks.append(sg.LineString(line).buffer(width / 2 + SIDE_WALK, cap_style="flat", join_style="round"))
    asphalt = shapely.union_all([main] + parts)
    asphalt = asphalt.buffer(4.0, join_style="round").buffer(-4.0, join_style="round")  # rounded junction corners
    asphalt = fill_small_holes(asphalt, 260).simplify(0.03)
    walk = shapely.union_all(walks).buffer(1.2).buffer(-1.2)
    walk = fill_small_holes(walk.union(asphalt), 60).difference(asphalt)
    return dict(main=main, asphalt=asphalt, walk=area(p for p in polygons(walk) if p.area > 1.5))
