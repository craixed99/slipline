"""Buildings from the official 3D building model (LoD2 in CityGML, as the German state surveys publish it).

It knows the true walls, heights and roof shapes. read() takes them out of the files, place() carries them along when the
town makes room for the loop, solids() turns them into what houses.py builds.
"""
import glob
import os
from xml.etree import ElementTree

import numpy as np
import shapely
import shapely.geometry as sg

from common import E0, N0, WORK
from houses import Solid
from regions import polygons

FOLDER = os.path.join(WORK, "lod2")  # the .gml or .xml files
# what a building is used for (ALKIS, the land register's numbers), by the longest matching beginning
KINDS = {"246": "garage", "2723": "shed", "2724": "shed", "1313": "shed", "3041": "church", "3043": "church", "3044": "church", "3046": "church",
         "2000": "office", "2010": "office", "2020": "office", "2030": "office", "2050": "hall", "2054": "hall", "2055": "hall", "2100": "hall", "211": "hall", "212": "hall", "214": "hall",
         "25": "shed", "26": "hall", "272": "hall", "273": "hall", "274": "hall", "30": "office", "303": "hall", "305": "office", "307": "hall", "321": "hall", "324": "shed"}


def tag(e):
    return e.tag.rsplit("}", 1)[-1]


def ring(polygon):
    """The outer line of a gml:Polygon as an array of corners, without the last one repeated."""
    numbers = []
    for part in polygon:
        if tag(part) == "exterior":
            for e in part.iter():
                if tag(e) in ("posList", "pos") and e.text:
                    numbers += e.text.split()
    r = np.array(numbers, float).reshape(-1, 3)
    r[:, 0] -= E0 + (32e6 if len(r) and r[0, 0] > 1e7 else 0)  # some states write the zone in front
    r[:, 1] -= N0
    keep = np.linalg.norm(r - np.roll(r, -1, 0), axis=1) > 0.005
    return r[keep]


def building(e):
    """One bldg:Building or bldg:BuildingPart, without the parts inside it."""
    b = dict(use="", floors=0, height=0.0, ground=[], walls=[], roofs=[], open=[])  # open: closures, sides without a wall
    todo = list(e)
    while todo:
        c = todo.pop()
        t = tag(c)
        if t in ("consistsOfBuildingPart", "lod2Solid", "lod1Solid", "lod2TerrainIntersection", "address"):
            continue  # parts come on their own; the solid only repeats the surfaces
        if t in ("GroundSurface", "WallSurface", "RoofSurface", "ClosureSurface", "OuterCeilingSurface", "OuterFloorSurface"):
            rings = [r for r in (ring(p) for p in c.iter() if tag(p) == "Polygon") if len(r) > 2]
            b[{"GroundSurface": "ground", "RoofSurface": "roofs", "ClosureSurface": "open"}.get(t, "walls")] += rings
        elif t == "function":
            b["use"] = (c.text or "").strip().rsplit("_", 1)[-1]
        elif t == "storeysAboveGround":
            b["floors"] = int(float(c.text or 0))
        elif t == "measuredHeight":
            b["height"] = float(c.text or 0)
        else:
            todo += list(c)
    return b


def read(wanted=lambda shape: True):
    """The wanted buildings in the files, as (footprint, data)."""
    out, seen = [], set()
    for f in sorted(glob.glob(os.path.join(FOLDER, "**", "*.[gx]ml"), recursive=True)):
        for _, e in ElementTree.iterparse(f):
            if tag(e) != "cityObjectMember":
                continue
            for b in e.iter():
                if tag(b) not in ("Building", "BuildingPart"):
                    continue
                name = next((v for k, v in b.attrib.items() if k.endswith("id")), None)
                if name in seen:
                    continue  # buildings on the edge are in two files
                seen.add(name)
                d = building(b)
                flat = [sg.Polygon(r[:, :2]).buffer(0) for r in d["ground"] or d["roofs"]]
                shape = max(polygons(shapely.union_all(flat).buffer(0.02).buffer(-0.02)), key=lambda p: p.area, default=None) if flat else None
                if shape is None or shape.area < 4 or not d["roofs"] or not wanted(shape):
                    continue
                if not d["use"]:  # parts have the use of their building
                    d["use"] = next(((u.text or "").strip().rsplit("_", 1)[-1] for u in e.iter() if tag(u) == "function"), "")
                out.append((sg.Polygon(shape.exterior), d))
            e.clear()
    return out


def move(d, by):
    """The same building with by(points (n, 2)) applied to every corner."""
    turn = lambda rings: [np.c_[by(r[:, :2]), r[:, 2]] for r in rings]
    return {**d, **{k: turn(d[k]) for k in ("ground", "walls", "roofs", "open")}}


def kind(d, area, height):
    for n in (4, 3, 2):
        if d["use"][:n] in KINDS:
            k = KINDS[d["use"][:n]]
            return "" if k == "garage" and area > 90 else k
    return "garage" if area < 52 and height < 3.7 else ""


def solids(buildings, terrain):
    """buildings: (outline, data of read() or move())."""
    out = []
    near = shapely.STRtree([g for g, _ in buildings])
    for i, (g, d) in enumerate(buildings):
        base = min(float(r[:, 2].min()) for r in d["ground"] or d["walls"] or d["roofs"])
        c = np.asarray(g.exterior.coords)[:-1]
        z = terrain.ground(c[:, 0], c[:, 1])
        up = float(z.min()) - base  # on the game's ground, which is smoother beside streets than the real one
        walls = []
        # an open side towards the air becomes a wall, or one could look into a shell; between two parts nobody sees it
        shut = [r for r in d["open"] if not set(near.query(sg.Point(*(r[:, :2].min(0) + r[:, :2].max(0)) / 2), predicate="dwithin", distance=0.15)) - {i}]
        for r in d["walls"] + shut:
            r = r + (0, 0, up)
            r[r[:, 2] < base + up + 0.05, 2] -= 0.7  # into the ground
            walls.append(r)
        roofs = [r + (0, 0, up) for r in d["roofs"]]
        areas = np.array([sg.Polygon(r[:, :2]).area for r in roofs])
        low = np.array([r[:, 2].min() for r in roofs])
        order = np.argsort(low)
        eaves = float(low[order][np.searchsorted(np.cumsum(areas[order]), areas.sum() / 2)])  # of the main roof, not of a porch
        ground = float(np.median(z))
        k = kind(d, g.area, eaves - ground)
        out.append(Solid(g, walls, roofs, ground, eaves, k, 0 if k in ("hall", "church") else d["floors"], roof_colour=d.get("roof_colour"), flat_colour=d.get("flat_colour")))
    return out
