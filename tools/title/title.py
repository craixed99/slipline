"""Draws the game's title (title.svg): the owner's logo, redrawn as clean shapes from the picture they sent.

    python3 title.py            writes title.svg next to this file
    node render.js              writes the picture the menu loads, and puts the drawing on the loading page
"""
import math
import os

RED, WHITE = "#e95263", "#f4f0fb"
LETTERS = [
    # S
    "M309.4 162L315.4 143L320.2 139.8H383C388.6 139.8 391.4 136 391.2 131.6C391 126.8 388 123.9 382 123.9L346 123.4C335 122.6 327 113.4 328.4 102.4L331.6 86.4"
    "C334 75 343.6 67.8 356 67.8H405C417 67.8 423.6 74.8 421.9 83.6L419.4 95.3H397.1V91C397.1 88.5 395.7 87.3 393.2 87.3H362.4C358.2 87.3 356 91 355.9 94.7"
    "C355.8 98.9 358 101.7 362.2 101.7H388.6C404 101.7 417.4 111.4 418 127C418.6 146.6 408.4 162 391 162Z",
    # L, its foot cut by the slash
    "M428.4 162L445.2 75.2L449.4 67.8H473.9L459.6 139.8H514.3L510.1 157.2L497.4 162Z",
    # I and the feet of I and P under the slash
    "M520.2 154.4L537.8 69.8L539.6 67.8H566.1L550.6 144.4Z",
    "M519.3 162L520.7 157.9L598.4 134.9L592.8 162H565L568.3 146.4L550.2 151.7L547.6 162Z",
    # P: its bowl runs out into the slash
    "M569.6 139.6L585.2 67.8H653.6C668.6 67.8 676.8 78 676.4 91.6C676 103.6 671.4 112 662 117.9C650 125 631 129.4 608.6 132.7L611.4 129.9C598 131.6 585 135.4 569.6 139.6Z"
    "M607.8 88.9L603.2 109.5H640.4C646.6 109.5 650 105 650.6 98.4C651.1 92.4 648.4 88.9 643 88.9Z",
    # L in two parts, with the thin tip of the slash
    "M687 108L695.4 67.8H723L717.7 98L763.4 87.4Z",
    "M677.2 162L687.7 112.2L716.4 103.6L709.2 139.8H764.4L759.2 162Z",
    # I N E
    "M771.4 162L790.8 67.8H819L800.2 162Z",
    "M818.4 162L837.4 67.8H861L892.8 123.6L904 67.8H931.8L913 162H886.6L856.4 110L846 162Z",
    "M932.4 162L951.2 67.8H1027.3L1023 87.9H975.4L971.8 103.8H1014.4L1010.2 124.1H968L964.4 139.8H1015.9L1011.1 162Z",
]
WINGS = ("M359.4 202.5C373 201.7 388 201 402 200.7L418.6 200.5C420.4 200.5 420.4 201.6 419.6 202.4C418.4 203.7 416.8 204.3 414.8 204.4C396 204.6 376 203.6 359.4 202.5Z"
         "M924.6 200.5C943 200.9 964 201.7 984.4 202.7C964 203.7 944 204.5 927 204.6C923.8 204.6 922.6 203.4 922.8 201.9C922.9 201 923.6 200.5 924.6 200.5Z")
BASE, HEIGHT, SLANT, STROKE = 212.85, 21.6, 0.185, 2.5  # the small letters are strokes in an upright frame, then slanted
SMALL = [("D", 455.6, 15.2), ("R", 500.6, 13.1), ("I", 542.7, 0), ("F", 573.0, 11.8), ("T", 608.4, 16.2),
         ("S", 684.7, 14.2), ("E", 728.0, 12.7), ("R", 768.9, 13.1), ("I", 810.7, 0), ("E", 840.0, 12.7), ("S", 879.6, 14.2)]


def arc(cx, cy, rx, ry, a, b, n=16):
    return [(cx + rx * math.cos(math.radians(a + (b - a) * i / n)), cy + ry * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)]


def strokes(ch, w):
    h, m = HEIGHT, HEIGHT * 0.45
    if ch == "D":
        r = min(w * 0.6, h / 2 - 0.4)
        return [[(0, 0), (0, h)] + arc(w - r, h - r, r, r, 90, 0) + arc(w - r, r, r, r, 0, -90) + ["Z"]]
    if ch == "R":
        r = (h - m) / 2
        return [[(0, 0), (0, h)] + arc(w - r, h - r, r, r, 90, -90) + [(0, m)], [(w - r - 0.8, m), (w + 0.2, 0)]]
    if ch == "I":
        return [[(0, 0), (0, h)]]
    if ch == "F":
        return [[(0, 0), (0, h), (w, h)], [(0, h / 2), (w - 2.4, h / 2)]]
    if ch == "E":
        return [[(w, h), (0, h), (0, 0), (w, 0)], [(0, h / 2), (w - 2.2, h / 2)]]
    if ch == "T":
        return [[(0, h), (w, h)], [(w / 2, h), (w / 2, 0)]]
    q = h / 4  # S
    return [arc(w / 2, 3 * q, w / 2, q, 24, 270) + arc(w / 2, q, w / 2, q, 90, -156)[1:]]


def small():
    out = ""
    for ch, x0, w in SMALL:
        for s in strokes(ch, w):
            for i, p in enumerate(s):
                out += "Z" if p == "Z" else "%s%.2f %.2f" % ("L" if i else "M", x0 + p[0] + SLANT * p[1], BASE - p[1])
    return out


if __name__ == "__main__":
    svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="302 62 732 158"><g transform="translate(.5 .5)"><path fill="{RED}" fill-rule="evenodd" d="{"".join(LETTERS)}"/>'
           f'<path fill="none" stroke="{WHITE}" stroke-width="{STROKE}" d="{small()}"/><path fill="{WHITE}" d="{WINGS}"/></g></svg>\n')
    open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "title.svg"), "w").write(svg)
    print(len(svg), "bytes")
