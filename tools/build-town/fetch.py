"""Downloads the free map of the place into work/: python fetch.py [release].

The data is a part of Overture Maps (made from OpenStreetMap and others), read straight from its public bucket. Only the
box from place.json is downloaded, and the high buildings of a much larger area, for the skyline. The newest release is
used unless one is named (for example 2026-12-16.0).
"""
import json
import os
import re
import sys
from concurrent.futures import ThreadPoolExecutor

import pyarrow.compute as pc
import pyarrow.dataset as ds
import pyarrow.fs as fs
import shapely
import shapely.geometry as sg

from common import PLACE, WORK

BUCKET = "overturemaps-us-west-2/release/"
KINDS = {"building": "buildings", "segment": "transportation", "infrastructure": "base", "land": "base", "land_use": "base", "water": "base"}
FAR = (0.3, 0.2)  # how far away towers are looked for (degrees of longitude and latitude)


def read(s3, release, kind, box, columns=None, only=None):
    w, s, e, n = box
    data = ds.dataset(f"{BUCKET}{release}/theme={KINDS[kind]}/type={kind}/", filesystem=s3, format="parquet")
    f = pc.field
    inside = (f("bbox", "xmin") < e) & (f("bbox", "xmax") > w) & (f("bbox", "ymin") < n) & (f("bbox", "ymax") > s)
    return data.to_table(columns=columns, filter=inside if only is None else inside & only).to_pylist()


def towers(s3, release):
    """Every building of 70 m or more that can stand out above the horizon."""
    x, y = PLACE["origin"]
    out = []
    for r in read(s3, release, "building", (x - FAR[0], y - FAR[1], x + FAR[0], y + FAR[1]), ["geometry", "height", "names"], pc.field("height") >= 70):
        hull = shapely.from_wkb(r["geometry"]).convex_hull
        out.append(dict(name=(r["names"] or {}).get("primary"), h=r["height"], ring=[list(p[:2]) for p in hull.exterior.coords]))
    json.dump(out, open(os.path.join(WORK, "towers.json"), "w"))
    return f"towers: {len(out)}"


def fetch(s3, release, kind):
    out = []
    for r in read(s3, release, kind, PLACE["bbox"]):
        shape = sg.mapping(shapely.from_wkb(r.pop("geometry")))
        r.pop("bbox", None)
        out.append(dict(type="Feature", geometry=shape, properties=r))
    json.dump(dict(type="FeatureCollection", features=out), open(os.path.join(WORK, kind + ".geojson"), "w"), default=str)
    return f"{kind}: {len(out)}"


if __name__ == "__main__":
    os.makedirs(WORK, exist_ok=True)
    s3 = fs.S3FileSystem(anonymous=True, region="us-west-2")
    names = [i.base_name for i in s3.get_file_info(fs.FileSelector(BUCKET))]
    release = sys.argv[1] if len(sys.argv) > 1 else max(n for n in names if re.match(r"\d{4}-\d\d-\d\d", n))
    print("Overture Maps", release)
    with ThreadPoolExecutor(7) as pool:
        far = pool.submit(towers, s3, release)
        for line in pool.map(lambda k: fetch(s3, release, k), KINDS):
            print(line, flush=True)
        print(far.result())
