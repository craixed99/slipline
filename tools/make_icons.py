# Generates the original app icon and launch image (no third-party artwork).
# usage: python3 tools/make_icons.py <icon1024.png> <splash.png>...
from PIL import Image, ImageDraw, ImageFilter, ImageChops
import math, sys

def curve(size, off=0.0):
    pts = []
    for i in range(240):
        t = i / 239
        pts.append((size * (0.2 + 0.6 * t), size * (0.78 - 0.56 * t) + math.sin(t * math.pi * 1.6) * size * 0.12 + off * size))
    return pts

def stroke(draw, pts, width, fill):
    # stamp round brushes densely along the path: clean, round-capped thick line
    r = width / 2
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        n = max(1, int(math.hypot(x1 - x0, y1 - y0) / (r * 0.15)))
        for k in range(n):
            x = x0 + (x1 - x0) * k / n; y = y0 + (y1 - y0) * k / n
            draw.ellipse([x - r, y - r, x + r, y + r], fill=fill)

def icon(size=1024):
    S = size * 4  # supersample for smooth edges
    bg = Image.new('RGB', (S, S))
    d = ImageDraw.Draw(bg)
    for y in range(0, S, 4):
        t = y / S
        d.rectangle([0, y, S, y + 4], fill=(int(16 + 16 * t), int(18 + 12 * t), int(24 + 18 * t)))
    for o in (-0.04, 0.04):  # tyre marks
        stroke(d, curve(S, o), S * 0.05, (52, 57, 66))
    line = Image.new('RGB', (S, S))
    stroke(ImageDraw.Draw(line), curve(S), S * 0.055, (255, 210, 63))
    glow = line.filter(ImageFilter.GaussianBlur(S * 0.035)).point(lambda v: int(v * 0.7))
    out = ImageChops.add(ImageChops.lighter(bg, line), glow)
    return out.resize((size, size), Image.LANCZOS)

ico = icon(1024)
ico.save(sys.argv[1])
splash = Image.new('RGB', (2732, 2732), (13, 15, 19))
splash.paste(icon(512), ((2732 - 512) // 2, (2732 - 512) // 2))
for p in sys.argv[2:]:
    splash.save(p)
