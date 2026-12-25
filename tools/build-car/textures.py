# small textures: tail lamp (colour and glow), number plate, tyre
import os, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from geo import *

F = os.path.join(
    os.path.dirname(os.path.abspath(__file__)),
    "../../unity/Assets/Slipline/Resources/Slipline/Fonts/Montserrat-Bold.ttf",
)


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, 12.92 * c, 1.055 * c ** (1 / 2.4) - 0.055)


def img(a):
    return Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8))


def st(d, w=0.5):
    return np.clip(0.5 - d / w, 0, 1)  # 1 inside


def tail(S0, S1, Z0, Z1, outline, W=1024, H=512):
    # tail lamp as seen at 45 degrees: amber strip on top, red below, clear field at the inner bottom
    s = S0 + (np.arange(W) + 0.5) / W * (S1 - S0)
    z = Z1 - (np.arange(H) + 0.5) / H * (Z1 - Z0)
    S, Z = np.meshgrid(s, z)
    d = sdf(np.stack([S.ravel(), Z.ravel()], 1), outline).reshape(S.shape)
    px = (S1 - S0) / W
    D = 1 / np.sqrt(2)
    cv = lambda p: (p[1] + p[0]) * D
    # measured corners (x,y,z) of the fields
    wf = [(-3.391, 0.669), (-3.437, 0.588), (-3.444, 0.582), (-3.402, 0.664)]
    wz = [0.7535, 0.7535, 0.6985, 0.6985]
    white = rounded([(cv(p), q) for p, q in zip(wf, wz)], 0.004, 4)
    amb = 0.8225
    col = lambda zz: np.interp(
        zz,
        [0.695, 0.756, 0.822, 0.88],
        [(-3.398 + 0.667) * D, (-3.384 + 0.676) * D, (-3.339 + 0.688) * D, (-3.327 + 0.685) * D],
    )
    dw = sdf(np.stack([S.ravel(), Z.ravel()], 1), white).reshape(S.shape)
    A = np.zeros((H, W, 3))
    E = np.zeros((H, W, 3))
    lin = lambda *c: np.array(c, float)
    prism = 0.5 + 0.5 * np.cos(2 * np.pi * S / 0.0046)
    pr2 = 0.5 + 0.5 * np.cos(2 * np.pi * Z / 0.0046)
    inner = st(col(Z) - S, px)  # 1 = inner column (towards the plate)
    red = lin(0.42, 0.008, 0.012) * (0.72 + 0.28 * prism * pr2)[..., None] * (1 - 0.28 * inner[..., None])
    # two round reflectors shine through the outer column
    for cs, cz, R in (((-3.293 + 0.705) * D, 0.757, 0.043),):
        r = np.hypot(S - cs, Z - cz) / R
        red = red * (1 + 0.55 * np.exp(-((r / 0.75) ** 4))[..., None] * (0.6 + 0.4 * np.cos(9 * r)[..., None]))
    a = st(amb - Z, px)[..., None]
    am = lin(0.60, 0.135, 0.012) * (0.75 + 0.25 * prism)[..., None] * (1 + 0.35 * inner[..., None])
    A = red * (1 - a) + am * a
    w = st(dw, px)[..., None]
    wh = lin(0.56, 0.55, 0.55) * (0.62 + 0.38 * pr2)[..., None]
    A = A * (1 - w) + wh * w
    ln = (
        np.exp(-(((Z - amb) / 0.0011) ** 2))
        + np.exp(-((dw / 0.0011) ** 2))
        + 0.8 * np.exp(-(((S - col(Z)) / 0.0009) ** 2)) * (dw > 0)
    )
    A *= (1 - 0.72 * np.clip(ln, 0, 1))[..., None]
    A *= np.clip(0.45 + (-d) / 0.012, 0.45, 1)[..., None]
    g = np.zeros_like(S)
    r = np.hypot((S - (-3.300 + 0.700) * D) / 0.050, (Z - 0.757) / 0.050)
    g += np.exp(-(r**2) * 0.9) * 0.9 + 0.28
    g *= 0.75 + 0.25 * prism * pr2
    g *= st(Z - amb + 0.002, px) * (1 - st(dw - 0.002, px))
    E[..., 0] = g
    E[..., 1] = g * 0.010
    E[..., 2] = g * 0.014
    return img(srgb(A)), img(srgb(E))


def plate(text="SLIPLINE", size=(1024, 256)):
    W, H = 1024, 216
    k = 2
    im = Image.new("RGB", (W * k, H * k), (243, 243, 238))
    d = ImageDraw.Draw(im)
    u = W * k / 520
    d.rounded_rectangle([u * 2, u * 2, W * k - u * 2, H * k - u * 2], u * 6, outline=(24, 24, 26), width=int(u * 2.6))
    d.rounded_rectangle([u * 4.5, u * 4.5, u * 43, H * k - u * 4.5], u * 3, fill=(28, 66, 160))
    f = ImageFont.truetype(F, int(u * 88))
    a, b, c, e = d.textbbox((0, 0), text, font=f)
    t = Image.new("L", (c - a + 20, e - b + 20), 0)
    ImageDraw.Draw(t).text((10 - a, 10 - b), text, font=f, fill=255)
    tw = int(u * 400)
    th = int(u * 76)
    t = t.resize((tw, th), Image.LANCZOS)
    x = int(u * (43 + (520 - 43) / 2) - tw / 2)
    im.paste((18, 18, 20), (x, int(H * k / 2 - th / 2)), t)
    return im.resize(size, Image.LANCZOS)


def tyre(sec, W=1024, H=512):
    "u around the wheel, v across the section; sec = length of the section in m"
    y = (np.arange(H) + 0.5) / H * sec
    x = (np.arange(W) + 0.5) / W * 2 * np.pi * 0.317
    X, Y = np.meshgrid(x, y)
    base = np.full((H, W), 0.0165)
    e = np.minimum(Y, sec - Y)  # e = distance from the bead
    wall = 0.093
    tr = e > wall + 0.010
    c = Y - sec / 2
    # tread: slanted cuts in the shoulder and middle blocks, fine sipes
    per = 2 * np.pi * 0.317 / 64
    cut = lambda q, w: np.clip(1 - np.abs(((q / per + 0.5) % 1) - 0.5) * per / w, 0, 1)
    sh = np.abs(c) > 0.040
    k = np.where(sh, cut(X + np.abs(c) * 0.35, 0.0030), cut(X + c * 0.9, 0.0018) * (np.abs(c) > 0.012))
    base = np.where(tr, 0.021 * (1 - 0.80 * np.clip(k * 1.6, 0, 1)), base)
    g = np.exp(-(((np.abs(c) - 0.064) / 0.0030) ** 4))
    base = np.where(tr, base * (1 - 0.85 * g), base)
    # side wall: fine rings and lettering
    base = np.where(
        ~tr,
        base
        * (
            1
            + 0.22 * np.cos(2 * np.pi * e / 0.0085) * np.exp(-(((e - 0.028) / 0.014) ** 2))
            + 0.35 * np.exp(-(((e - 0.088) / 0.0022) ** 2))
        ),
        base,
    )
    im = Image.new("L", (W * 2, H * 2), 0)
    d = ImageDraw.Draw(im)
    m = 2 * W / (2 * np.pi * 0.317)
    my = 2 * H / sec
    f = ImageFont.truetype(F, int(0.0215 * my * 1.25))
    for side in (0, 1):
        for q, txt in enumerate(("SLIPLINE", "225/40 R18", "SLIPLINE", "225/40 R18")):
            a, b, c2, e2 = d.textbbox((0, 0), txt, font=f)
            t = Image.new("L", (c2 - a + 4, e2 - b + 4), 0)
            ImageDraw.Draw(t).text((2 - a, 2 - b), txt, font=f, fill=255)
            hh = int((0.0200 if q % 2 == 0 else 0.0130) * my)
            ww = int(t.width * hh / t.height * m / my * 0.92)
            t = t.resize((ww, hh), Image.LANCZOS)
            t = t if side else t.transpose(Image.ROTATE_180)
            yc = (0.060 if side == 0 else sec - 0.060) * my
            im.paste(255, (int((q + 0.5) * W * 2 / 4 - ww / 2), int(yc - hh / 2)), t)
    L = np.asarray(im.resize((W, H), Image.LANCZOS)) / 255.0
    base = base + 0.040 * L
    return img(srgb(np.repeat(base[..., None], 3, 2)))
