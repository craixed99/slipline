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
    v += 0.030 * grain + 0.05 * wrap_blur(grain, 0.9)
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
    save(path, v, (0.985, 0.995, 1.03))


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


def leaf(path, n=512):
    """Upper half: two leafy twigs with see-through gaps; lower half: a closed hedge that repeats sideways."""
    s = 2
    N = n * s
    im = Image.new("RGBA", (N, N), (88, 100, 62, 0))
    d = ImageDraw.Draw(im)

    def leaflet(d, x, y, a, l, w, col):
        ca, sa = math.cos(a), math.sin(a)
        pts = []
        for t in np.linspace(0, 1, 7):
            pts.append((t * l, w * math.sin(math.pi * t**0.8)))
        pts += [(p, -q) for p, q in pts[::-1]]
        d.polygon([(x + ca * p - sa * q, y + sa * p + ca * q) for p, q in pts], fill=col)
        d.line((x, y, x + ca * l * 0.9, y + sa * l * 0.9), fill=tuple(int(v * 0.82) for v in col[:3]) + (255,), width=s)

    def colour(k):
        g = 0.55 + 0.45 * k + rnd.uniform(-0.09, 0.09)
        h = rnd.uniform(-0.06, 0.06)
        return (int(max(0, min(255, 214 * g * (1 + h)))), int(max(0, min(255, 226 * g))), int(max(0, min(255, 170 * g * (1 - h)))), 255)

    for cx in (0.25, 0.75):
        layer = Image.new("RGBA", (N, N), (0, 0, 0, 0))
        dl = ImageDraw.Draw(layer)
        items = []
        for _ in range(330):
            r, a = 0.205 * math.sqrt(rnd.random()), rnd.random() * 6.283
            r *= 0.80 + 0.2 * math.sin(3 * a + cx * 9) + 0.1 * math.sin(7 * a)
            items.append((r, a))
        for i, (r, a) in enumerate(items):
            x, y = (cx + r * math.cos(a)) * N, (0.25 + r * math.sin(a)) * N
            leaflet(dl, x, y, a + rnd.gauss(0, 0.9), rnd.uniform(0.028, 0.045) * N, rnd.uniform(0.008, 0.013) * N, colour(i / len(items)))
        im.alpha_composite(layer)
    d = ImageDraw.Draw(im)
    d.rectangle((0, N // 2, N, N), fill=(70, 82, 48, 255))
    hedge = Image.new("RGBA", (N, N), (58, 70, 40, 255))
    dh = ImageDraw.Draw(hedge)
    for i in range(5200):
        x, y, a, l, w, c = rnd.random() * N, rnd.uniform(0.5, 1.0) * N, rnd.random() * 6.283, rnd.uniform(0.022, 0.036) * N, rnd.uniform(0.006, 0.010) * N, colour((i / 5200) * 0.95)
        for ox in ((0,) if 0.05 * N < x < 0.95 * N else (-N, 0, N)):
            leaflet(dh, x + ox, y, a, l, w, c)
    im.paste(hedge.crop((0, N // 2, N, N)), (0, N // 2))
    small = Image.merge("RGBA", [b.resize((n, n), Image.BOX) for b in im.split()])
    a = np.asarray(small).astype(float)
    solid = a[..., 3] > 200  # see-through pixels take a leaf colour, so that no dark rims appear
    fill = np.array([a[: n // 2][solid[: n // 2]][:, k].mean() for k in range(3)])
    a[..., :3] = np.where((a[..., 3] > 0)[..., None], a[..., :3], fill)
    w = a[..., 3:4] / 255
    a[..., :3] = a[..., :3] * w + fill * (1 - w) * 0.9 + a[..., :3] * (1 - w) * 0.1
    Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(path, optimize=True)


def paint(folder):
    for f in (asphalt, paving, grass, roof, leaf):
        p = os.path.join(folder, f.__name__ + ".png")
        f(p)
        print(f.__name__, os.path.getsize(p) // 1024, "KB")


if __name__ == "__main__":
    paint(sys.argv[1])
