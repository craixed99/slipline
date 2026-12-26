"""Builds the town: python build.py [--fresh]. Writes work/town.bytes; needs the map data in work/ (see README.md)."""
import multiprocessing
import os
import sys
import time

import numpy as np
import shapely
import shapely.geometry as sg

import base
import export
import horizon
import room
import solids_free
import solids_official
import trees
from common import PLACE, WORK, local
from ground import Ground
from houses import Builder
from layout import Layout
from mesh import Bag
from street import Street
from yards import Yards


def lay(shared, item):
    """One tile of ground, worked out in a helper process."""
    (plan, ground), (k, box) = shared, item
    bag, areas = Bag(), plan.tile(box)
    plan.lay(bag, ground, k, areas)
    return k, areas, bag.parts


def _start(shared):
    global _shared
    _shared = shared


def _run(job):
    return job[0](_shared, job[1])


def each(work, items, shared):
    """work(shared, item) for all items, on all cores."""
    with multiprocessing.get_context("fork").Pool(os.cpu_count(), _start, (shared,)) as pool:
        yield from pool.imap_unordered(_run, [(work, i) for i in items], chunksize=4)


def main():
    t0 = time.time()

    def log(*a):
        print("%5.1f s" % (time.time() - t0), *a, flush=True)

    town = base.load("--fresh" in sys.argv)
    loop, terrain = town["loop"], town["terrain"]
    x, y, r = PLACE["old_town"]
    old_town = sg.Point(local([x, y])).buffer(r)
    bag = Bag()
    solids = (solids_official if town["official"] else solids_free).solids(town["buildings"], terrain)
    houses = Builder(bag, terrain, loop, solids, old_town)
    houses.all()
    log(len(solids), "houses,", len(houses.doors), "doors")
    plan = Layout(town, solids, houses.doors, old_town)
    ground = Ground(terrain, loop, town["box"], np.array([s.outline for s in solids], object))
    log(len(plan.paths), "driveways and paths,", len(ground.shapes), "cells")
    tiles = {}
    for k, areas, parts in each(lay, list(ground.tiles()), (plan, ground)):
        tiles[k] = areas
        bag.join(parts)
    ground.kerbs(bag, town["areas"]["asphalt"], None)
    log("ground")
    solid = [s.outline for s in solids if town["line"].distance(s.outline) < 20]
    street = Street(bag, town, plan, solids, old_town, solid)
    street.markings()
    log("markings")
    street.furniture()
    street.close()
    log(len(street.mouths), "side streets closed,", len(street.gates), "barriers that change")
    log(street.parked(), "parked cars")
    street.tracks()
    yards = Yards(bag, town, plan, solids, old_town, street.mouths, solid)
    yards.borders()
    log("hedges and fences")
    yards.plant()
    near = shapely.distance(town["line"], shapely.points(yards.trees[:, :2])) < 25
    yards.trees[~near, 5] += len(trees.KINDS)  # trees away from the road are simple models
    log(len(yards.trees), "trees and bushes,", int(near.sum()), "of them near the road")
    n = len(loop["p"])
    far = horizon.horizon(terrain.level, float(np.median(terrain.ground(*loop["p"].T))) + 4, loop["p"].mean(0))
    models = [trees.model(k) for k in trees.KINDS] + [trees.model(k, 0.3) for k in trees.KINDS] + street.gate_models + [far]
    gates = [(2 * len(trees.KINDS) + i, *g["at"], 0.0, g["start"] % n, g["end"] % n) for i, g in enumerate(street.gates)]
    p = loop["p"]
    lp = dict(x=p[:, 0], y=p[:, 1], heading=loop["heading"], k=loop["k"], half=loop["half"], z=terrain.ground(p[:, 0], p[:, 1]))
    lp["roomL"], lp["roomR"] = room.room(loop, solid, street.gates)
    tall = [s.outline for s in solids if town["line"].distance(s.outline) < 20] + list(room.crowns(yards.trees, [trees.WIDTH[k] for k in trees.KINDS] * 2))
    lp["tallL"], lp["tallR"] = room.sight(loop, tall)
    lp["hardL"], lp["hardR"] = np.maximum(street.reach - loop["half"], 0.35)
    for name in ("roomL", "roomR", "tallL", "tallR"):
        v = lp[name]
        log(name, "min %.2f m, median %.2f m, tight places:" % (v.min(), np.median(v)), [(int(i), round(float(v[i]), 1)) for i in np.flatnonzero((v < 1.8) & (np.roll(v, 1) >= 1.8))])
    export.write(os.path.join(WORK, "town.bytes"), bag, lp, yards.trees, models, gates, room.profile(loop, terrain, town["areas"]["asphalt"]), PLACE.get("notes", ""))
    log("written")


if __name__ == "__main__":
    main()
