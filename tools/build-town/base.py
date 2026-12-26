"""The base of the town: streets, room for the loop, footprints, land use and terrain, all in final positions."""
import os
import pickle
import sys

import numpy as np
import shapely
import shapely.geometry as sg

import photo_official
import regions
import solids_official
import streets
import terrain
import trees_official
from common import WORK, features
from space import Space

AROUND = 640.0  # buildings up to this far from the loop (m)
BEYOND = 760.0  # the ground goes on this far around it


def build():
    loop = streets.loop_line()
    line = sg.LineString(np.vstack([loop["p"], loop["p"][:1]]))
    shapely.prepare(line)
    official = os.path.isdir(solids_official.FOLDER)
    if official:
        buildings = solids_official.read(lambda g: line.distance(g) < AROUND)
    else:
        buildings = [(q, p) for g, p in features("building") for q in regions.polygons(g) if q.area > 10 and line.distance(q) < AROUND]
    photo = None
    if os.path.isdir(photo_official.FOLDER):
        photo = photo_official.Photo(line.buffer(AROUND + 60).bounds)
        lanes = [g.buffer(1.5) for g, p in features("segment") if p.get("subtype") == "road" and p.get("class") in ("residential", "tertiary", "secondary")]
        photo_official.roofs(photo, buildings, shapely.union_all(lanes))
    space = Space(loop)
    placed = []
    for (was, p), g in zip(buildings, space.fit([b[0] for b in buildings])):
        if g is None:
            continue
        if official:  # its walls and roofs go with it
            aside = np.subtract(g.centroid.coords[0], was.centroid.coords[0])
            p = solids_official.move(p, lambda q: space(q + aside))
        placed.append((space.move(g), p))
    town = dict(loop=loop, line=line, buildings=placed, official=official, trees=None)
    if os.path.isdir(trees_official.FOLDER):
        town["trees"] = trees_official.find(line, [g for g, _ in buildings], photo)
        town["trees"][:, :2] = space(town["trees"][:, :2])
    town["sides"] = [(space(q), w, c, n) for q, w, c, n in streets.side_streets(loop)]
    town["areas"] = regions.streets(loop, town["sides"])
    for kind in ("land_use", "land", "water", "infrastructure"):
        town[kind] = [(space.move(g) if g.length < 6000 else g, p) for g, p in features(kind) if line.distance(g) < BEYOND and p.get("subtype") not in ("land", "physical", "residential")]
    town["rails"] = [(g, p) for g, p in features("segment") if p.get("subtype") == "rail" and line.distance(g) < BEYOND]
    x, y = loop["p"].T
    town["box"] = (x.min() - BEYOND, y.min() - BEYOND, x.max() + BEYOND, y.max() + BEYOND)
    t = terrain.Terrain([v + d for v, d in zip(town["box"], (-140, -140, 140, 140))])
    bridges = [g.buffer(4) for g, p in features("segment") if any("is_bridge" in f["values"] for f in p.get("road_flags") or [])]
    t.flatten_streets(town["areas"]["asphalt"].union(town["areas"]["walk"]), shapely.union_all(bridges) if bridges else None)
    town["terrain"] = t
    return town


def load(fresh=False):
    f = os.path.join(WORK, "base.pkl")
    if fresh or not os.path.exists(f):
        pickle.dump(build(), open(f, "wb"))
    return pickle.load(open(f, "rb"))


if __name__ == "__main__":
    town = load(True)
    print({k: len(v) if isinstance(v, list) else type(v).__name__ for k, v in town.items()})
