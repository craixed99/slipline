"""Heights from the official terrain model (DGM1: one height per square metre, as the German state surveys publish it).

read(box) puts all files in work/dgm1/ together, folders inside it included: .xyz, .txt or .csv with "east north height" in
each line, .asc grids and .tif pictures. Where no file has a height the result is NaN; terrain.py fills such places with the
free height tiles.
"""
import glob
import os

import numpy as np
from scipy.ndimage import gaussian_filter

from common import E0, N0, WORK

FOLDER = os.path.join(WORK, "dgm1")


def lines(path):
    text = open(path, encoding="latin-1").read().replace(",", " ").replace(";", " ")
    if text.lstrip()[:1].isalpha():
        text = text.split("\n", 1)[1]  # names of the columns
    return np.array(text.split(), float).reshape(-1, 3).T


def grid(path):
    f = open(path, encoding="latin-1")
    head = {}
    for _ in range(5):
        k, v = f.readline().split()
        head[k.lower()] = float(v)
    rest = f.read().split()
    if rest[0].lower() == "nodata_value":
        rest = rest[2:]
    h = np.array(rest, float).reshape(int(head["nrows"]), int(head["ncols"]))
    size = head["cellsize"]
    west, south = (head[k + "center"] if k + "center" in head else head[k + "corner"] + size / 2 for k in ("xll", "yll"))
    row, col = np.indices(h.shape)
    return west + col * size, south + (h.shape[0] - 1 - row) * size, h


def picture(path):
    from PIL import Image

    Image.MAX_IMAGE_PIXELS = None
    im = Image.open(path)
    tags = im.tag_v2
    h = np.asarray(im, float)
    (dx, dy), (i, j, _, e, n) = tags[33550][:2], tags[33922][:5]
    keys = np.array(tags.get(34735, ()), int).reshape(-1, 4)
    half = 0.0 if any(k[0] == 1025 and k[3] == 2 for k in keys) else 0.5  # the corner belongs to a point or to an area
    row, col = np.indices(h.shape)
    return e + (col - i + half) * dx, n - (row - j + half) * dy, h


READ = {".xyz": lines, ".txt": lines, ".csv": lines, ".asc": grid, ".tif": picture, ".tiff": picture}


def read(box):
    """The heights under a box of local metres, one per metre: (array [x][y], x of its first column, y of its first row)."""
    x0, y0 = np.floor(box[0]), np.floor(box[1])
    out = np.full((int(box[2] - x0) + 2, int(box[3] - y0) + 2), np.nan)
    half = None
    for path in sorted(glob.glob(os.path.join(FOLDER, "**", "*"), recursive=True)):
        way = READ.get(os.path.splitext(path)[1].lower())
        if way is None:
            continue
        e, n, h = (np.ravel(v) for v in way(path))
        if not len(e):
            continue
        x, y = e - E0 - (32e6 if e[0] > 1e7 else 0), n - N0  # some states write the zone in front
        if half is None:
            half = (round(2 * float(x[0])) % 2 / 2, round(2 * float(y[0])) % 2 / 2)  # heights at full or at half metres
        i, j = np.round(x - x0 - half[0]).astype(int), np.round(y - y0 - half[1]).astype(int)
        ok = np.isfinite(h) & (np.abs(h) < 5000) & (i >= 0) & (j >= 0) & (i < out.shape[0]) & (j < out.shape[1])
        out[i[ok], j[ok]] = h[ok]
        print(f"   {os.path.basename(path)}: {ok.sum()} heights")
    if half is None:
        raise SystemExit("no heights in " + FOLDER)
    return out, x0 + half[0], y0 + half[1]


def softened(h, by):
    """h blurred by so many metres, without mixing in the places that have no height."""
    known = np.isfinite(h)
    w = gaussian_filter(known.astype(float), by)
    s = gaussian_filter(np.where(known, h, 0.0), by) / np.maximum(w, 1e-9)
    return np.where(known, s, np.nan)
