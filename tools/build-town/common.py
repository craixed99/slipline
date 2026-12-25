"""Shared helpers: the place to build, coordinates and file locations.

All geometry is in metres: x east, y north, z up, relative to the place's origin (UTM zone 32, ETRS89, as used by
the German state surveys). The place itself is described in place.json, which is not in the repository.
"""
import json
import os

import numpy as np
from pyproj import Transformer

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.join(HERE, "work")
PLACE = json.load(open(os.path.join(HERE, "place.json")))
_utm = Transformer.from_crs(4326, 25832, always_xy=True)
E0, N0 = (round(v) for v in _utm.transform(*PLACE["origin"]))


def local(lonlat):
    """Longitude/latitude pairs to local metres."""
    c = np.asarray(lonlat, float)
    e, n = _utm.transform(c[..., 0], c[..., 1])
    return np.stack([np.asarray(e) - E0, np.asarray(n) - N0], -1)


def lonlat(xy):
    """Local metres to longitude/latitude."""
    c = np.asarray(xy, float)
    a, b = _utm.transform(c[..., 0] + E0, c[..., 1] + N0, direction="INVERSE")
    return np.stack([a, b], -1)


def features(kind):
    """Features of one Overture Maps type, as (geometry in local metres, properties)."""
    import shapely
    import shapely.geometry as sg

    for f in json.load(open(os.path.join(WORK, kind + ".geojson")))["features"]:
        yield shapely.transform(sg.shape(f["geometry"]), lambda c: local(c)), f["properties"]


def name(props):
    return (props.get("names") or {}).get("primary")


def smoothstep(t):
    t = np.clip(t, 0.0, 1.0)
    return t * t * (3 - 2 * t)
