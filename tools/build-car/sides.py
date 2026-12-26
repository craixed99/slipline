# details of the sides and the top: glass, trims, mirrors, handles, rub strips, wipers, aerial
from front import *


def surf(F, x, z, off=0.0):  # points on the side of the car
    y = ys(F, x, z)
    P = np.stack([x, y, z], 1)
    n = M.normals(F, P)
    return P + n * off, n


def onside(poly, F, off, mat, K, size=0.012, edge=0.0012, depth=0.006, **k):
    "raised plate: 2D outline (x,z) laid onto the side of the car"
    P, T = patch(poly, size)
    V, n = surf(F, P[:, 0], P[:, 1], off)
    a = V[T]
    fn = np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
    T = T[:, ::-1] if (fn * n[T[:, 0]]).sum() < 0 else T
    K.add(mat, *withrim((V, T, n), r=edge, depth=depth), mirror=True, **k)


def build(K, PT):
    # ---- windows
    K.add(
        "Trim",
        *withrim(moved(PT["frame"], -0.0020), r=0.0009, depth=0.009, skip=lambda p: np.abs(sdf(XZ(p), dlo)) < 0.003),
        mirror=True
    )
    for g in ("glassF", "glassR", "glassQ"):
        K.add("Glass", *moved(PT[g], -0.0062), mirror=True)
    for b, g in (("wsborder", "wsglass"), ("rsborder", "rsglass")):
        K.add("GlossBlack", *moved(PT[b], -0.0022), mirror=True)
        K.add("Glass", *moved(PT[g], -0.0024), mirror=True)
    # rubber seals around the windscreen (sides and top) and the rear screen
    for o, c in ((wsO, wsC), (rsO, rsC)):
        n_ = len(o)
        a = np.linspace(0, 1, n_, endpoint=False)
        d = resample(o, 400, closed=True)
        ct = np.abs(d - [d[:, 0].max() if o is rsO else d[:, 0].min(), 0]).sum(1).argmin()
        d = np.roll(d, -ct, 0)
        d = d if d[5, 1] > 0 else np.roll(d[::-1], 1, 0)
        k = int(np.argmax(d[5:, 1] <= 0)) + 5
        h = np.concatenate([[[d[0, 0], 0.0]], d[1:k], [[d[k, 0], 0.0]]])  # centre top -> side -> centre bottom
        if o is wsO:
            h = h[: np.abs(h - c[1]).sum(1).argmin() + 1]
        h = resample(h, 46 if o is wsO else 64)
        z = zt(body, h[:, 0], h[:, 1])
        P = np.stack([h[:, 0], h[:, 1], z], 1)
        n = M.normals(body, P)
        K.add(
            "Trim",
            *sweep(
                P + n * 0.0002, np.array([(-0.0040, -0.003), (0.0040, -0.003), (0.0032, 0.0011), (-0.0032, 0.0011)]), n
            ),
            angle=30,
            mirror=True
        )
    # bright strip around the side windows
    p = resample(dlo, 150, closed=True)
    ar = np.cross(p, np.roll(p, -1, 0)).sum()
    p = p if ar > 0 else p[::-1]
    g = 0.0042
    import shapely.geometry as sg

    q = np.array(sg.Polygon(p).buffer(-g, join_style=1).exterior.coords)[:-1]
    q = resample(q, 100, closed=True)
    path, n = surf(body, q[:, 0], q[:, 1], 0.0004)
    a = np.linspace(0, 2 * np.pi, 5, endpoint=False) + 0.31
    K.add(
        "Alu",
        *sweep(path, np.stack([0.0037 * np.cos(a), 0.0024 * np.sin(a)], 1), n, closed=True),
        angle=70,
        mirror=True
    )
    # black strips on the roof
    l = np.concatenate([L["roofseam"], [[rsC[0][0] - 0.026, rsC[0][1] + 0.021, 0]]])  # past the corner of the rear screen
    l = resample(l, 26)
    P = l.copy()
    P[:, 2] = zt(body, l[:, 0], l[:, 1])
    n = M.normals(body, P)
    K.add(
        "Trim",
        *sweep(P + n * 0.0003, np.array([(-0.0052, -0.002), (0.0052, -0.002), (0.0044, 0.0012), (-0.0044, 0.0012)]), n),
        angle=30,
        mirror=True
    )
    # ---- mirror
    c0 = np.array([-0.778, 0.8615, 1.004])
    u = unit(np.array([-0.40, 0.916, -0.03]))
    w = np.array([0, 0, 1.0])
    w = unit(w - u * (w @ u))
    f = np.cross(u, w)
    f = f if f[0] > 0 else -f
    B = np.stack([u, f, w])

    def loc(P):
        return (P - c0) @ B.T

    def house(P):
        q = loc(P)
        a, b, c = q[:, 0], q[:, 1], q[:, 2]
        tp = 1 - 0.20 * np.clip(a / 0.11, -1, 1)
        A, C = 0.112, 0.0655 * tp
        F = np.where(b > 0, 0.068, 0.200)
        cc = c + 0.004 * np.clip(a / 0.11, -1, 1)
        r = (np.abs(a / A) ** 3.0 + np.abs(cc / C) ** 3.0 + np.abs(b / F) ** 2.4) ** (1 / 2.8)
        return (r - 1) * 0.050

    cut = -0.036
    V, T = M.iso(
        lambda P: smax(house(P), (cut - loc(P)[:, 1]), 0.012), (-0.95, 0.70, 0.90), (-0.60, 1.02, 1.10), 0.0042, 3
    )
    F1 = lambda P: smax(house(P), (cut - loc(P)[:, 1]), 0.012)
    low = lambda P: loc(P)[:, 2] + 0.030
    V, T, k = split(V, T, low, snap=0.2, proj=lambda P: M.project_on(F1, P, 1))
    s = side(V, T, low)
    for sel, mat in ((~s, "Paint"), (s, "Trim")):
        v, t = compact(V, T[sel])
        v, t = tidy(v, t)
        v, t, n = simplify(v, t, M.normals(F1, v), eps=0.0005, maxlen=0.06, angle=26)
        K.add(mat, v, t, M.normals(F1, v), mirror=True)
    # mirror glass: outline of the housing at the back, 6 mm in
    an = np.linspace(0, 2 * np.pi, 40, endpoint=False)
    pts = []
    for q in an:
        d = u * np.cos(q) * 1.0 + w * np.sin(q) * 0.62
        o = c0 + f * (cut)
        r = bis(lambda t: house(o + d * t[:, None]), [0.0], [0.2])[0]
        pts.append(o + d * (r - 0.0125))
    G = np.array(pts) - f * 0.0012
    K.add(
        "MirrorGlass", np.concatenate([[G.mean(0)], G]), [(0, 1 + (i + 1) % 40, 1 + i) for i in range(40)], mirror=True
    )
    # arm and black corner plate
    arm = np.array([(-0.655, 0.752, 0.938), (-0.668, 0.785, 0.942), (-0.700, 0.815, 0.950), (-0.745, 0.845, 0.960)])
    a = np.linspace(0, 2 * np.pi, 10, endpoint=False)
    K.add(
        "Trim",
        *sweep(
            resample(smooth(arm, 1), 7),
            np.stack([0.034 * np.cos(a), 0.015 * np.sin(a)], 1),
            (0, 0, 1),
            scale=np.linspace(1.15, 0.95, 7),
        ),
        mirror=True,
        angle=70
    )
    tri = rounded([(-0.572, 0.9235), (-0.772, 0.9330), (-0.772, 0.9850 + 0.075)], [0.004, 0.004, 0.012], 3)
    onside(tri, body, 0.0012, "Trim", K, size=0.05, depth=0.010)
    # ---- door handles: black surround, painted flap, lock
    for H, lock in (((-1.296, -1.457, 0.8325, 0.838), True), ((-2.181, -2.327, 0.8585, 0.8635), False)):
        x0, x1, za, zb = H
        sl = (zb - za) / (x1 - x0)
        q = lambda x, z: (x, z + (za + (x - x0) * sl))
        o = rounded([q(x0, -0.0190), q(x0, 0.0190), q(x1, 0.0190), q(x1, -0.0190)], 0.0085, 4)[::-1]
        onside(o, body, 0.0016, "Trim", K, size=0.03, depth=0.004)
        xr = x1 + (0.030 if lock else 0.008)
        i = rounded([q(x0 - 0.007, -0.0125), q(x0 - 0.007, 0.0130), q(xr, 0.0130), q(xr, -0.0125)], 0.0060, 4)[::-1]
        onside(i, body, 0.0072, "Paint", K, size=0.03, edge=0.0024, depth=0.006)
        if lock:
            P, n = surf(body, np.array([x1 + 0.0155]), np.array([zb]), 0.0016)
            K.add(
                "Chrome",
                *disc(
                    P[0],
                    n[0],
                    [(0.0085, -0.002), (0.0085, 0.0016), (0.0070, 0.0026), (0.0048, 0.0014), (0, 0.0014)],
                    16,
                ),
                mirror=True,
                angle=40
            )
    # ---- rub strips, split at the door gaps
    zz = lambda x: np.interp(x, [-2.24, -0.375], [0.5390, 0.5250])
    gx = [
        float(np.interp(0.53, *(lambda g: (g[np.argsort(g[:, 2]), 2], g[np.argsort(g[:, 2]), 0]))(L[k])))
        for k in ("gapA", "gapB", "gapC")
    ]
    print("door gaps at strip height", np.round(gx, 3))
    ed = [-0.383] + [e for g in gx for e in (g + 0.0025, g - 0.0025)] + [-2.238]
    for x0, x1 in zip(ed[::2], ed[1::2]):
        if x0 - x1 < 0.03:
            continue
        m = max(int((x0 - x1) / 0.11), 2) + 1
        x = np.r_[x0, x0 - 0.002, np.linspace(x0 - 0.008, x1 + 0.008, m), x1 + 0.002, x1]
        e = np.r_[0.35, 0.8, np.ones(m), 0.8, 0.35]
        path, n = surf(body, x, zz(x), -0.001)
        a = np.linspace(0, np.pi, 7)
        sec = np.concatenate(
            [
                np.stack([0.0135 * np.cos(a) * (1 - 0.0 * a), 0.0098 * np.sin(a) ** 0.6], 1),
                [(-0.0135, -0.004), (0.0135, -0.004)],
            ]
        )
        K.add("Paint", *sweep(path, sec, n, scale=e), angle=60, mirror=True)
    # ---- side repeaters
    o = rounded([(-0.387, 0.7145), (-0.387, 0.7325), (-0.437, 0.7325), (-0.437, 0.7145)], 0.0085, 4)[::-1]
    onside(o, body, 0.0034, "Amber", K, size=0.03, edge=0.0018, depth=0.005)
    # ---- wipers and washer jets
    fs = lambda y, z: xf(upper, y, z, -1.25, -0.12)
    cz = lambda y: np.interp(np.abs(y), np.abs(L["cowl"][16:, 1]), L["cowl"][16:, 2])
    for y0, y1, py, d0, d1 in ((0.585, 0.02, 0.46, 0.028, 0.060), (-0.03, -0.600, -0.10, 0.034, 0.030)):
        y = np.linspace(y0, y1, 15)
        z = cz(y) + np.linspace(d0, d1, 15)
        P = np.stack([fs(y, z), y, z], 1)
        n = M.normals(upper, P)
        K.add(
            "Trim",
            *sweep(
                P + n * 0.0075,
                np.array(
                    [
                        (-0.0045, 0.004),
                        (-0.0012, 0.004),
                        (-0.0010, -0.0065),
                        (0.0010, -0.0065),
                        (0.0012, 0.004),
                        (0.0045, 0.004),
                        (0.0030, 0.0085),
                        (-0.0030, 0.0085),
                    ]
                ),
                n,
            ),
            angle=40
        )
        A = np.array([fs(np.array([py]), cz(py) + 0.001)[0] + 0.004, py, cz(py) + 0.004])
        k = 7
        e = P[k] + n[k] * 0.018
        m = 0.5 * (A + e) + n[k] * 0.012
        K.add(
            "Trim",
            *sweep(
                resample(np.array([A, 0.5 * (A + m), m, e]), 8),
                np.array([(-0.0075, -0.003), (0.0075, -0.003), (0.0055, 0.004), (-0.0055, 0.004)]),
                n[k],
                scale=np.linspace(1.25, 0.7, 8),
            ),
            angle=40
        )
        K.add(
            "Trim", *disc(A, (0.35, 0, 1), [(0.013, -0.02), (0.013, 0.006), (0.009, 0.011), (0, 0.012)], 14), angle=40
        )
    for yy in (0.27,):
        x = -0.215
        z = float(zt(body, x, yy))
        v, t = rbox((0.030, 0.022, 0.012), 0.004, 1)
        K.add("Trim", v + [x, yy, z + 0.002], t, mirror=True)
    # ---- aerial
    x = RS_TOP + 0.075
    z = float(zt(body, x, 0.0))
    v, t = rbox((0.060, 0.026, 0.018), 0.0085, 2)
    K.add("Trim", v * [1, 1, 1] + [x, 0, z + 0.004], t, angle=60)
    K.add("Trim", *tube([(x - 0.004, 0, z + 0.008), (x - 0.06, 0, z + 0.062), (x - 0.125, 0, z + 0.124)], 0.0024, 6))
    # ---- fuel flap (right side only)
    o = resample(np.array(L["fuelflap"]), 56, closed=True)
    o = o if np.cross(o, np.roll(o, -1, 0)).sum() > 0 else o[::-1]
    P, n = surf(body, o[:, 0], o[:, 1], 0.0003)
    V, T = sweep(
        P, np.array([(-0.0017, -0.001), (0.0017, -0.001), (0.0017, 0.0002), (-0.0017, 0.0002)]), n, closed=True
    )
    K.add("Under", V * [1, -1, 1], T[:, ::-1], angle=30)


if __name__ == "__main__":
    PT = pickle.load(open("parts.pkl", "rb"))
    K = Kit()
    build(K, PT)
    print(K.count(), sum(K.count().values()))
    pickle.dump(K, open("k_side.pkl", "wb"))
