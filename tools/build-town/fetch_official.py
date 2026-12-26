"""Downloads the state survey's houses (LoD2), heights (DGM1) and aerial photos (DOP20) of the place:

    python fetch_official.py [lod2] [dgm1] [dop]

The surveys offer heights and photos as web coverage services (WCS 2.0), which cut any box out of the whole state, and the
houses as one ZIP file per municipality. The addresses of the state's services are in place.json. What is already in work/
is not downloaded again, so the script can simply be started once more after an interruption.
"""
import io
import json
import os
import re
import sys
import time
import zipfile
from concurrent.futures import ThreadPoolExecutor
from urllib.error import HTTPError, URLError
from urllib.parse import quote, urlencode, urljoin
from urllib.request import Request, urlopen
from xml.etree import ElementTree

import numpy as np
from PIL import Image

from common import E0, N0, PLACE, WORK, local

# address and name (or a part of it) of the coverages with the heights and the photos; address of the list of ZIP files
# with houses, and the names of those that are wanted
SURVEY = PLACE.get("survey", {})
SIZES = dict(dgm1=(1.0, 1000), dom1=(1.0, 1000), dop=(0.4, 500))  # metres per pixel wanted, metres per picture
AROUND = 700  # metres on all sides of the lap
AT_ONCE = 3  # the services are for everybody


def ask(url, tries=4, **query):
    """The answer of a service, and its kind."""
    # brackets and commas stay as they are: not every server understands them encoded
    address = url + ("?" + urlencode([(k, v) for k, vs in query.items() for v in (vs if isinstance(vs, list) else [vs])], safe="(),:/") if query else "")
    for i in range(tries):
        try:
            with urlopen(Request(address, headers={"User-Agent": "town-builder"}), timeout=120) as r:
                return r.read(), r.headers.get("Content-Type", "")
        except HTTPError as e:
            if e.code < 500 or i == tries - 1:
                raise SystemExit(f"{address}\n{e.code}: {e.read(600).decode('utf8', 'replace')}")
        except (URLError, TimeoutError, ConnectionError) as e:
            if i == tries - 1:
                raise SystemExit(f"{address}\n{e}")
        time.sleep(3 * 2**i)


def named(root, name):
    return [e for e in root.iter() if e.tag.rsplit("}", 1)[-1] == name]


class Coverage:
    def __init__(self, url, name):
        self.url = url
        text = ElementTree.fromstring(ask(url, SERVICE="WCS", VERSION="2.0.1", REQUEST="GetCapabilities")[0])
        ids = [e.text.strip() for e in named(text, "CoverageId")]
        some = sorted((i for i in ids if name in i.lower()), key=len)
        if not some:
            raise SystemExit(f"{url} has no coverage with {name} in its name, only: {', '.join(ids[:20])}")
        self.id = some[0]
        about = ElementTree.fromstring(ask(url, SERVICE="WCS", VERSION="2.0.1", REQUEST="DescribeCoverage", COVERAGEID=self.id)[0])
        box = (named(about, "Envelope") + named(about, "EnvelopeWithTimePeriod"))[0]
        labels = box.get("axisLabels").split()
        first = float(named(box, "lowerCorner")[0].text.split()[0])
        # east has six digits (or a 32 in front), north has seven and starts with a 5
        self.east, self.north = (labels[0], labels[1]) if not 5e6 < first < 6.2e6 else (labels[1], labels[0])
        self.zone = 32e6 if max(float(v) for v in named(box, "lowerCorner")[0].text.split()) > 3e7 else 0
        way = np.array([e.text.split() for e in named(about, "offsetVector")], float)
        self.step = float(np.abs(way).max()) if len(way) else None
        print(f"{self.id}: axes {self.east}, {self.north}, {self.step} m per pixel")

    def picture(self, e, n, size, step):
        """A square of so many metres with its lower left corner at (e, n), as a GeoTIFF."""
        query = dict(SERVICE="WCS", VERSION="2.0.1", REQUEST="GetCoverage", COVERAGEID=self.id, FORMAT="image/tiff",
                     SUBSET=[f"{self.east}({e + self.zone:.0f},{e + self.zone + size:.0f})", f"{self.north}({n:.0f},{n + size:.0f})"])
        if self.step and step > 1.01 * self.step:
            query["SCALEFACTOR"] = f"{self.step / step:.6g}"
        data, kind = ask(self.url, **query)
        if "multipart" in kind.lower():  # a description first, then the picture
            line = b"--" + re.search(r'boundary="?([^";]+)', kind).group(1).encode()
            data = max((part.split(b"\r\n\r\n", 1)[-1] for part in data.split(line)), key=len)
        if data[:4] not in (b"II*\0", b"MM\0*", b"II+\0", b"MM\0+"):
            raise SystemExit(f"{self.id}: no picture, but: " + data[:600].decode("utf8", "replace"))
        return data


def houses():
    """The ZIP files with the houses; their links change every day, so they are looked up in the list."""
    url, *names = SURVEY["lod2"]
    folder = os.path.join(WORK, "lod2")
    os.makedirs(folder, exist_ok=True)
    todo = [n for n in names if not os.path.isdir(os.path.join(folder, n))]
    print(f"lod2: {len(names)} files, {len(todo)} to download")
    if not todo:
        return
    links = {d["name"]: d["downloadLink"]["uri"] for d in json.loads(ask(url)[0])["searchresult"]["downloads"]}
    for n in todo:
        with urlopen(Request(urljoin(url, quote(links[n])), headers={"User-Agent": "town-builder"}), timeout=300) as r:
            data = r.read()
        part = os.path.join(folder, n + ".part")
        os.makedirs(part, exist_ok=True)
        for i, f in enumerate(f for f in zipfile.ZipFile(io.BytesIO(data)).infolist() if f.filename.lower().endswith((".gml", ".xml"))):
            with open(os.path.join(part, f"{i:03d}.gml"), "wb") as out:  # never a name from the file as a path
                out.write(zipfile.ZipFile(io.BytesIO(data)).read(f))
        os.replace(part, os.path.join(folder, n))
        print(f"   {len(data) // 1024} KB, {len(os.listdir(os.path.join(folder, n)))} files", flush=True)


def fetch(kind):
    if kind == "lod2":
        return houses()
    (url, name), (step, size) = SURVEY[kind], SIZES[kind]
    folder = os.path.join(WORK, kind)
    os.makedirs(folder, exist_ok=True)
    lap = local(PLACE["loop"]) + [E0, N0]
    lo, hi = np.floor((lap.min(0) - AROUND) / size).astype(int), np.ceil((lap.max(0) + AROUND) / size).astype(int)
    tiles = [(int(i * size), int(j * size)) for i in range(lo[0], hi[0]) for j in range(lo[1], hi[1])]
    path = lambda t: os.path.join(folder, f"{t[0]}_{t[1]}.tif")
    todo = [t for t in tiles if not os.path.exists(path(t))]
    print(f"{kind}: {len(tiles)} pictures of {size} x {size} m, {len(todo)} to download")
    if not todo:
        return
    c = Coverage(url, name)

    def one(t):
        data = c.picture(*t, size, step)
        im = Image.open(io.BytesIO(data))
        want = size / max(step, c.step or 0)
        if abs(im.width - want) > 3 or abs(im.height - want) > 3:
            raise SystemExit(f"{kind} {t}: {im.width} x {im.height} pixels instead of {want:.0f}")
        with open(path(t) + ".part", "wb") as f:
            f.write(data)
        os.replace(path(t) + ".part", path(t))
        return f"   {t[0]}, {t[1]}: {im.width} x {im.height} {im.mode}, {len(data) // 1024} KB"

    with ThreadPoolExecutor(AT_ONCE) as pool:
        for line in pool.map(one, todo):
            print(line, flush=True)


if __name__ == "__main__":
    for k in sys.argv[1:] or SURVEY:
        fetch(k)
