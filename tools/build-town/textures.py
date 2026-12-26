"""Paints the repeating textures: asphalt, paving, grass, roof tiles, leaves. Nearly grey: the meshes bring the colours."""
import math
import os
import random
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

rng = np.random.default_rng(11)
rnd = random.Random(11)


def tile_noise(n, cell, seed, octaves=1):
    """Smooth noise -0.5..0.5 that repeats at the edges."""
    out = np.zeros((n, n))
    amp = tot = 0.0
    a = 1.0
    for o in range(octaves):
        k = max(1, int(round(n / cell * 2**o)))
        r = np.random.default_rng(seed + o).random((k, k))
        u = np.arange(n) * k / n
        i = np.floor(u).astype(int)
        f = u - i
        f = f * f * (3 - 2 * f)
        x0, x1 = i % k, (i + 1) % k
        top = r[np.ix_(x0, x0)] * (1 - f)[None] + r[np.ix_(x0, x1)] * f[None]
        bot = r[np.ix_(x1, x0)] * (1 - f)[None] + r[np.ix_(x1, x1)] * f[None]
        out += a * (top * (1 - f)[:, None] + bot * f[:, None] - 0.5)
        tot += a
        a *= 0.55
    return out / tot


def wrap_blur(a, r):
    """Gaussian blur that repeats at the edges."""
    n = a.shape[0]
    f = np.fft.fftfreq(n) * 2 * math.pi
    g = np.exp(-0.5 * (r * f) ** 2)
    return np.real(np.fft.ifft2(np.fft.fft2(a) * g[:, None] * g[None]))


def save(path, v, tint=(1, 1, 1), alpha=None):
    """v: brightness 0..1 (height x width) or colour."""
    c = v[..., None] * np.asarray(tint) if v.ndim == 2 else v
    if alpha is not None:
        c = np.dstack([c, alpha])
    Image.fromarray((np.clip(c, 0, 1) * 255 + 0.5).astype(np.uint8)).save(path, optimize=True)


def asphalt(path, n=1024):  # 8 m
    v = 0.37 + 0.030 * tile_noise(n, 300, 1, 3) + 0.022 * tile_noise(n, 60, 5, 2)
    grain = rng.standard_normal((n, n))
    v += 0.020 * grain + 0.036 * wrap_blur(grain, 0.9)
    stones = rng.random((n, n))  # light and dark chippings
    v += 0.16 * np.clip(wrap_blur((stones > 0.985).astype(float), 0.7) * 3, 0, 1) * (0.4 + 0.6 * rng.random((n, n)))
    v -= 0.07 * np.clip(wrap_blur((stones < 0.012).astype(float), 0.8) * 3, 0, 1)
    im = Image.new("L", (n, n), 0)  # sealed cracks: faint dark lines
    d = ImageDraw.Draw(im)
    for _ in range(3):
        x, y, a = rnd.random() * n, rnd.random() * n, rnd.random() * 6.28
        for _ in range(60):
            a += rnd.uniform(-0.5, 0.5)
            x2, y2 = x + math.cos(a) * 9, y + math.sin(a) * 9
            for ox in (-n, 0, n):
                for oy in (-n, 0, n):
                    d.line((x + ox, y + oy, x2 + ox, y2 + oy), fill=120, width=2)
            x, y = x2, y2
    v -= 0.07 * wrap_blur(np.asarray(im) / 255.0, 0.8)
    save(path, v * 2.12, (0.96, 0.97, 1.0))  # light enough for white paint; the meshes make it dark


def paving(path, n=1024):  # 3 m: concrete blocks 10 x 20 cm
    rows, cols = 30, 15
    y, x = np.mgrid[0:n, 0:n] / n
    r = np.floor(y * rows).astype(int)
    fy = y * rows - r
    u = x * cols + 0.5 * (r % 2)
    c = np.floor(u).astype(int)
    fx = u - c
    tone = np.random.default_rng(2).random((rows, cols))[r % rows, c % cols]
    v = 0.74 + 0.10 * (tone - 0.5) + 0.05 * tile_noise(n, 200, 21, 3) + 0.05 * wrap_blur(rng.standard_normal((n, n)), 0.8)
    ex, ey = np.minimum(fx, 1 - fx) * 0.2 * n / 3, np.minimum(fy, 1 - fy) * 0.1 * n / 3  # pixels from the joint
    e = np.minimum(ex, ey)
    v *= 0.62 + 0.38 * np.clip((e - 0.4) / 2.0, 0, 1)
    v += 0.05 * np.clip(1 - np.abs(np.minimum(fx, fy * 0.5) * 60 - 5) / 3, 0, 1)
    save(path, v, (1.0, 0.99, 0.97))


def grass(path, n=1024):  # 5 m
    base = 0.62 + 0.20 * tile_noise(n, 180, 31, 4)
    im = Image.new("L", (n, n), 128)
    d = ImageDraw.Draw(im)
    for _ in range(52000):  # blades
        x, y = rnd.random() * n, rnd.random() * n
        a, l = rnd.gauss(-math.pi / 2, 0.75), rnd.uniform(5, 13)
        v = int(rnd.gauss(134, 42))
        d.line((x, y, x + math.cos(a) * l, y + math.sin(a) * l), fill=max(0, min(255, v)), width=1)
        if x > n - 14 or y < 14:
            d.line((x - n, y, x - n + math.cos(a) * l, y + math.sin(a) * l), fill=max(0, min(255, v)), width=1)
            d.line((x, y + n, x + math.cos(a) * l, y + n + math.sin(a) * l), fill=max(0, min(255, v)), width=1)
    b = np.asarray(im) / 255.0 - 0.5
    v = base + 0.42 * b
    hue = tile_noise(n, 90, 41, 3)
    c = np.stack([v * (1 + 0.16 * hue), v, v * (1 - 0.22 * hue)], -1)
    save(path, c)


def roof(path, n=1024):  # 4 m: 16 columns, 12 rows of clay tiles; v runs up the slope
    rows, cols = 12, 16
    yy, x = np.mgrid[0:n, 0:n] / n
    y = 1 - yy - 0.5 / n
    r = np.floor(y * rows).astype(int)
    fy = y * rows - r  # 0 at the lower edge of a tile
    c = np.floor(x * cols).astype(int)
    fx = x * cols - c
    tone = np.random.default_rng(5).random((rows, cols))[r, c]
    wave = 0.5 + 0.5 * np.cos((fx - 0.32) * 2 * math.pi)  # the roll of a pantile
    v = 0.60 + 0.26 * wave * (0.75 + 0.25 * fy) + 0.10 * (tone - 0.5)
    v *= 1 - 0.55 * np.exp(-((1 - fy) / 0.10) ** 2) * (0.6 + 0.4 * (1 - wave))  # shadow under the row above
    v *= 1 + 0.10 * np.exp(-((fy) / 0.07) ** 2)
    v *= 1 - 0.32 * np.exp(-(np.minimum(np.abs(fx - 0.86), np.abs(fx + 0.14)) / 0.05) ** 2)
    v += 0.09 * tile_noise(n, 260, 51, 4) + 0.03 * wrap_blur(rng.standard_normal((n, n)), 0.9)
    save(path, v)


# see-through pictures in the upper half of the leaf texture: 4 x 2 cells; the lower half is a closed hedge
CELLS = ["broad", "loose", "needles", "blossom", "pickets", "bars", "lattice", "railing"]


def cell(name):
    """Texture rectangle (u0, v0, u1, v1) of a cell of the leaf texture."""
    k, e = CELLS.index(name), 1.5 / 1024
    u, v = k % 4 * 0.25, 0.75 - k // 4 * 0.25
    return u + e, v + e, u + 0.25 - e, v + 0.25 - e


def leaf(path, n=1024):
    s = 2
    C = 256 * s

    def leaflet(d, x, y, a, l, w, col):
        ca, sa = math.cos(a), math.sin(a)
        pts = [(t * l, w * math.sin(math.pi * t**0.8)) for t in np.linspace(0, 1, 7)]
        pts += [(p, -q) for p, q in pts[::-1]]
        d.polygon([(x + ca * p - sa * q, y + sa * p + ca * q) for p, q in pts], fill=col)
        d.line((x, y, x + ca * l * 0.9, y + sa * l * 0.9), fill=tuple(int(v * 0.82) for v in col[:3]) + (255,), width=s)

    def colour(k):
        g = 0.55 + 0.45 * k + rnd.uniform(-0.09, 0.09)
        h = rnd.uniform(-0.06, 0.06)
        return (int(max(0, min(255, 214 * g * (1 + h)))), int(max(0, min(255, 226 * g))), int(max(0, min(255, 170 * g * (1 - h)))), 255)

    def twig(count, size, seed, blossom=0.0):
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for i in range(count):
            r, a = 0.41 * math.sqrt(rnd.random()), rnd.random() * 6.283
            r *= 0.80 + 0.2 * math.sin(3 * a + seed) + 0.1 * math.sin(7 * a)
            x, y = (0.5 + r * math.cos(a)) * C, (0.5 + r * math.sin(a)) * C
            if rnd.random() < blossom * i / count:
                g = int(rnd.uniform(215, 255))
                for q in range(5):
                    w = q * 1.257 + a
                    d.ellipse((x + 7 * s * math.cos(w) - 5 * s, y + 7 * s * math.sin(w) - 5 * s, x + 7 * s * math.cos(w) + 5 * s, y + 7 * s * math.sin(w) + 5 * s), fill=(g, g, g, 255))
            else:
                leaflet(d, x, y, a + rnd.gauss(0, 0.9), rnd.uniform(0.056, 0.09) * size * C, rnd.uniform(0.016, 0.026) * size * C, colour(i / count))
        return im

    def needles():
        """A spray of a conifer, hanging outwards from the middle."""
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for i in range(46):
            a = rnd.random() * 6.283
            L = rnd.uniform(0.30, 0.46) * C
            x, y = C / 2, C / 2
            for q in range(16):
                a += rnd.gauss(0, 0.07)
                x1, y1 = x + math.cos(a) * L / 16, y + math.sin(a) * L / 16
                col = colour(min(1, 0.2 + 0.8 * i / 46))
                w = 0.040 * C * (1 - 0.6 * q / 16)
                for side in (-1, 1):
                    b = a + side * 0.75
                    d.line((x, y, x + math.cos(b) * w, y + math.sin(b) * w), fill=col, width=int(3.2 * s))
                d.line((x, y, x1, y1), fill=col, width=int(4 * s))
                x, y = x1, y1
        return im

    def pickets():
        """Vertical boards on two rails, 2 m wide; repeats sideways."""
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for y in (0.24, 0.74):
            d.rectangle((0, y * C, C, (y + 0.075) * C), fill=(148, 146, 142, 255))
        for k in range(14):
            x, g = (k + 0.5) / 14 * C, int(rnd.uniform(196, 236))
            w, top = 0.0235 * C, 0.035 * C
            d.polygon([(x - w, C), (x - w, top + w), (x, top), (x + w, top + w), (x + w, C)], fill=(g, g, g, 255))
            d.line((x + w, C, x + w, top + w), fill=(int(g * 0.72),) * 3 + (255,), width=2 * s)
        return im

    def bars():
        """Welded steel mesh fence."""
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for k in range(20):
            x = (k + 0.5) / 20 * C
            d.rectangle((x - 2.6 * s, 0.015 * C, x + 2.6 * s, C), fill=(205, 205, 205, 255))
        for y in (0.05, 0.28, 0.51, 0.74, 0.96):
            d.rectangle((0, y * C - 3.4 * s, C, y * C + 3.4 * s), fill=(228, 228, 228, 255))
        return im

    def lattice():
        """Crossed half-round poles, the classic garden fence."""
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for y in (0.22, 0.80):
            d.rectangle((0, y * C, C, (y + 0.07) * C), fill=(150, 146, 138, 255))
        for sgn in (1, -1):
            for k in range(-9, 10):
                g = int(rnd.uniform(186, 232)) if sgn > 0 else int(rnd.uniform(160, 200))
                x = k / 8 * C
                d.line((x, C, x + sgn * 0.62 * C, 0.05 * C), fill=(g, g, g, 255), width=int(9 * s))
        return im

    def railing():
        im = Image.new("RGBA", (C, C), (0, 0, 0, 0))
        d = ImageDraw.Draw(im)
        for k in range(16):
            x = (k + 0.5) / 16 * C
            d.rectangle((x - 2.4 * s, 0.05 * C, x + 2.4 * s, 0.93 * C), fill=(196, 196, 196, 255))
        for y, w in ((0.035, 7), (0.92, 4)):
            d.rectangle((0, (y * C) - w * s, C, (y * C) + w * s), fill=(232, 232, 232, 255))
        for x in (0.0, 1.0):
            d.rectangle((x * C - 7 * s, 0, x * C + 7 * s, C), fill=(214, 214, 214, 255))
        return im

    cells = [twig(330, 1.0, 2.2), twig(210, 1.05, 6.7), needles(), twig(330, 0.9, 4.1, 0.75), pickets(), bars(), lattice(), railing()]
    N, H = n * s, n * s // 2
    im = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    for k, c in enumerate(cells):
        im.paste(c, (k % 4 * C, k // 4 * C))
    hedge = Image.new("RGBA", (N, H + 200), (58, 70, 40, 255))
    dh = ImageDraw.Draw(hedge)
    count = 11000
    for i in range(count):
        x, y, a, l, w, c = rnd.random() * N, rnd.uniform(0, H + 200), rnd.random() * 6.283, rnd.uniform(24, 40) * s, rnd.uniform(6.5, 11) * s, colour(i / count * 0.95)
        for ox in ((0,) if 0.05 * N < x < 0.95 * N else (-N, 0, N)):
            leaflet(dh, x + ox, y, a, l, w, c)
    im.paste(hedge.crop((0, 100, N, H + 100)), (0, H))
    a = np.stack([np.asarray(b.resize((n, n), Image.BOX)) for b in im.split()], -1).astype(float)
    q = n // 4
    for r in range(2):  # see-through pixels take the colour of what is around them, so that no dark rims appear
        for c in range(4):
            part = a[r * q : (r + 1) * q, c * q : (c + 1) * q]
            solid = part[..., 3] > 200
            fill = np.array([part[solid][:, k].mean() for k in range(3)])
            w = part[..., 3:4] / 255
            part[..., :3] = np.where(w > 0.99, part[..., :3], np.where(w > 0.02, part[..., :3] / np.maximum(w, 0.05) * w + fill * (1 - w), fill))
    Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(path, optimize=True)


def paint(folder):
    for f in (asphalt, paving, grass, roof, leaf):
        p = os.path.join(folder, f.__name__ + ".png")
        f(p)
        print(f.__name__, os.path.getsize(p) // 1024, "KB")


if __name__ == "__main__":
    paint(sys.argv[1])
