"""Downloads the free map of the place into work/: python fetch.py [release].

The data is a part of Overture Maps (made from OpenStreetMap and others), read straight from its public bucket. Only the
box from place.json is downloaded. The newest release is used unless one is named (for example 2026-12-16.0).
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


def fetch(s3, release, kind):
    w, s, e, n = PLACE["bbox"]
    data = ds.dataset(f"{BUCKET}{release}/theme={KINDS[kind]}/type={kind}/", filesystem=s3, format="parquet")
    f = pc.field
    rows = data.to_table(filter=(f("bbox", "xmin") < e) & (f("bbox", "xmax") > w) & (f("bbox", "ymin") < n) & (f("bbox", "ymax") > s)).to_pylist()
    out = []
    for r in rows:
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
    with ThreadPoolExecutor(6) as pool:
        for line in pool.map(lambda k: fetch(s3, release, k), KINDS):
            print(line, flush=True)
