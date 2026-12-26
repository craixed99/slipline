# details of the front: lamps, grille, intakes, number plate
from cutbody import *
from kit import *


def xf(F, y, z, lo=0.25, hi=1.05):
    y, z = np.broadcast_arrays(np.asarray(y, float), np.asarray(z, float))
    sh = y.shape
    y = y.ravel()
    z = z.ravel()
    return bis(lambda x: F(np.stack([x, y, z], 1)), np.full(len(y), lo), np.full(len(y), hi)).reshape(sh)


def xb(F, y, z):
    return xf(F, y, z, -2.95, -3.85)


def ys(F, x, z):
    x, z = np.broadcast_arrays(np.asarray(x, float), np.asarray(z, float))
    sh = x.shape
    x = x.ravel()
    z = z.ravel()
    return bis(lambda y: F(np.stack([x, y, z], 1)), np.full(len(x), 0.2), np.full(len(x), 1.2)).reshape(sh)


def zt(F, x, y):
    x, y = np.broadcast_arrays(np.asarray(x, float), np.asarray(y, float))
    sh = x.shape
    x = x.ravel()
    y = y.ravel()
    return bis(lambda z: F(np.stack([x, y, z], 1)), np.full(len(x), 0.45), np.full(len(x), 1.6)).reshape(sh)


mid = lambda p: np.abs(p[:, 1]) < 1e-5


def moved(p, d):
    V, T, N = p
    return V + N * np.reshape(d, (-1, 1) if np.ndim(d) else ()), T, N


def disc(c, ax, prof, n=28):  # turned part: profile (radius, forward) around axis ax through c
    V, T = revolve(prof, n, "x")
    ax = unit(np.array(ax, float))
    up = np.array([0, 0, 1.0])
    l = unit(np.cross(up, ax))
    u = np.cross(ax, l)
    return V @ np.stack([ax, l, u]) + np.array(c), T


def build(K, PT):
    # ---- head lamp
    V, T, N = PT["lens"]
    FL = lambda P: body(P) - (-0.0030 + 0.0042 * ss(np.abs(sdf(V45f(P), lampO)), 0.004, 0.018))
    import shapely.geometry as sg

    inn = np.array(sg.Polygon(lampO).buffer(-0.0050).exterior.coords)[:-1]
    _, Tl, Pl = lensmesh(FL, inn, "f", (0.005, 0.013), 0.024)
    a = Pl[Tl]
    Nl = M.normals(FL, Pl)
    Tl = Tl[:, ::-1] if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * Nl[Tl[:, 0]]).sum() < 0 else Tl
    K.add("LampGlass", Pl, Tl, Nl, mirror=True)
    s = PT["lampseal"]
    K.add("Trim", *withrim(moved(s, -0.0022), r=0.0008, depth=0.010), mirror=True)
    idx = [l for l in loops(T) if len(l) > 20][0][:-1]
    B = V[idx]
    n = len(idx)
    O = B[:, 1:]  # outline seen from the front
    zc = 0.654
    W = np.stack([B - N[idx] * 0.004, B - [0.055, 0, 0], B - [0.115, 0, 0]])
    W[1:, :, 2] = zc + (W[1:, :, 2] - zc) * np.array([0.965, 0.93])[:, None]
    K.add("LampBody", W.reshape(-1, 3), grid(3, n, False, True)[:, ::-1], mirror=True, angle=50)

    def plateyz(xfun, ylo, yhi, st, mat, angle=30, cuts=()):  # face inside the lamp, cut exactly to the outline
        ny = max(int((yhi - ylo) / st), 1) + 1
        Y, Z = np.meshgrid(np.linspace(ylo, yhi, ny), np.linspace(0.555, 0.755, 18), indexing="ij")
        Q = np.stack([0 * Y, Y, Z], -1).reshape(-1, 3)
        t = grid(ny, 18)
        g = lambda P: sdf(P[:, 1:], O) + 0.0005
        Q, t, _ = split(Q, t, g, snap=0.1)
        t = t[side(Q, t, g)]
        for g2 in cuts:
            Q, t, _ = split(Q, t, g2, snap=0.1)
            t = t[side(Q, t, g2)]
        Q, t = compact(Q, t)
        Q[:, 0] = xfun(Q[:, 1], Q[:, 2])
        K.add(mat, Q, t, mirror=True, angle=angle)

    yd = lambda z: np.interp(z, [0.592, 0.708], [0.636, 0.649])
    hole = lambda c, R: (lambda P: R - np.hypot(P[:, 1] - c[1], P[:, 2] - c[2]))
    lo = (0.654, 0.5735, 0.6475)
    hi = (0.722, 0.4545, 0.6490)
    plateyz(lambda y, z: 0 * y + 0.698, 0.34, 0.5125, 0.02, "LampBody", cuts=[hole(hi, 0.0525)])
    plateyz(
        lambda y, z: 0 * y + 0.627,
        0.5125,
        0.655,
        0.02,
        "LampBody",
        cuts=[hole(lo, 0.0515), lambda P: P[:, 1] - yd(P[:, 2])],
    )
    zz = np.linspace(0.55, 0.76, 400)
    zz = zz[sdf(np.stack([0 * zz + 0.5125, zz], 1), O) < -0.001]
    z0, z1 = zz.min(), zz.max()
    K.add(
        "LampBody",
        np.array([(0.698, 0.5125, z0), (0.698, 0.5125, z1), (0.627, 0.5125, z1), (0.627, 0.5125, z0)]),
        [(0, 2, 1), (0, 3, 2)],
        mirror=True,
    )

    def rings(c, R, depth, mat="Chrome"):
        K.add(
            mat,
            *disc(
                c,
                (1, 0, 0),
                [
                    (R * 0.98, -depth),
                    (R + 0.0045, -depth),
                    (R + 0.0045, -0.0015),
                    (R + 0.0030, 0),
                    (R + 0.0010, 0),
                    (R - 0.0008, -0.0022),
                ],
                32,
            ),
            mirror=True,
            angle=45
        )

    rings(lo, 0.049, 0.055)
    a = np.linspace(0, 1, 7)
    K.add("LampBody", *disc(lo, (1, 0, 0), [(0.0485, -0.002), (0.043, -0.012), (0.0375, -0.020)], 32), mirror=True)
    R = 0.0365
    t = np.linspace(0, np.pi / 2 * 0.93, 7)
    K.add(
        "Projector",
        *disc(
            (lo[0] - 0.027, lo[1], lo[2]),
            (1, 0, 0),
            [(R * np.cos(q), R * 0.78 * np.sin(q)) for q in t] + [(0, R * 0.78)],
            28,
        ),
        mirror=True,
        angle=80
    )
    K.add(
        "Chrome",
        *disc((lo[0] - 0.022, lo[1], lo[2]), (1, 0, 0), [(0.0372, -0.004), (0.0400, 0.002), (0.0372, 0.004)], 32),
        mirror=True
    )
    rings(hi, 0.050, 0.055)
    q = np.linspace(1, 0, 7)
    K.add(
        "Chrome",
        *disc(hi, (1, 0, 0), [(0.0495 * k, -0.003 - 0.040 * (1 - k * k)) for k in q], 32),
        mirror=True,
        angle=80
    )
    K.add(
        "LampGlow",
        *disc(
            (hi[0] - 0.018, hi[1], hi[2]), (1, 0, 0), [(0.0085, -0.02), (0.0085, 0), (0.006, 0.005), (0, 0.0065)], 14
        ),
        mirror=True,
        angle=60
    )
    # indicator chamber: wall along the divider, ribbed reflector, amber bulb
    a, b = L["lampdiv"][0], L["lampdiv"][-1]
    tt = np.linspace(-0.2, 1.2, 60)[:, None]
    line = a + (b - a) * tt
    line = line[sdf(line[:, 1:], O) < -0.0008]
    line = resample(line, 7)
    line[:, 0] = xf(body, line[:, 1], line[:, 2]) - 0.0065
    m = len(line)
    w = np.array([0, 0.0028, 0])
    bk = np.array([-0.075, 0, 0])
    Q = (
        np.concatenate([line - w, line + w, line + w + bk, line - w + bk])
        .reshape(4, m, 3)
        .transpose(1, 0, 2)
        .reshape(-1, 3)
    )
    K.add("Chrome", Q, grid(m, 4, False, True), mirror=True, angle=30)
    st = 0.0052
    plateyz(
        lambda y, z: xf(body, np.minimum(y, 0.7625), z) - 0.034 - 0.0035 * (np.round((y - 0.630) / st) % 2),
        0.630,
        0.630 + st * 28,
        st,
        "Chrome",
        20,
        cuts=[lambda P: yd(P[:, 2]) - P[:, 1]],
    )
    K.add(
        "Amber",
        *disc(
            (0.567, 0.700, 0.648),
            (0.8, 0.6, 0),
            [(0.013, -0.02), (0.013, 0), (0.010, 0.008), (0.005, 0.012), (0, 0.013)],
            16,
        ),
        mirror=True,
        angle=70
    )
    # ---- grille: chrome frame, slats, dark back
    p = smooth(resample(grO, 132, closed=True), 1, closed=True)
    X = xf(body, p[:, 0], p[:, 1])
    path = np.stack([X, p[:, 0], p[:, 1]], 1)
    nn = normalsF(body, path)
    a = np.linspace(0, 2 * np.pi, 8, endpoint=False)
    sec = np.stack(
        [
            0.0052 * np.sign(np.cos(a)) * np.abs(np.cos(a)) ** 0.75,
            0.0042 * np.sign(np.sin(a)) * np.abs(np.sin(a)) ** 0.75 + 0.0014,
        ],
        1,
    )
    K.add("Chrome", *sweep(path, sec, nn, closed=True), angle=60)
    g = PT["grillehole"]
    gv = g[0] - [0.052, 0, 0]
    K.add("Under", gv, g[1], mirror=True)
    idx = np.arange(132)
    K.add("Under", np.concatenate([path - nn * 0.001, path - [0.056, 0, 0]]), grid(2, 132, False, True), angle=60)
    zs = np.linspace(0.6045, 0.6985, 8)
    yw = lambda z: 0.317 + (z - 0.589) / (0.7135 - 0.589) * 0.028 - 0.0015
    for z in zs:
        y = np.linspace(-yw(z), yw(z), 23)
        x = xf(body, y, z) - 0.0085
        pth = np.stack([x, y, np.full(23, z)], 1)
        sec = np.array(
            [(-0.0019, -0.030), (0.0019, -0.030), (0.0024, -0.003), (0.0013, 0), (-0.0013, 0), (-0.0024, -0.003)]
        )
        K.add("Trim", *sweep(pth, sec, (1, 0, 0)), angle=40)
    # the maker's rings on the slats (size and place measured in three photos)
    zr_ = 0.654
    nr = normalsF(body, np.array([[float(xf(body, 0.0, zr_)), 0, zr_]]))[0]
    at = lambda u, v, d: np.stack([xf(body, u, zr_ + v), u, zr_ + v], 1) + d[:, None] * nr
    for V, T in four_rings(at, 0.284, 0.0965, 0.0112, 0.0105, 0.0100, 40):
        K.add("Chrome", V, T, angle=50)
    # ---- intakes
    for k, dep in (("intakeS", 0.042), ("intakeC", 0.050)):
        V, T, N = PT[k]
        K.add("Under", V - [dep, 0, 0], T, mirror=True)
        a, b, c = rim(V, T, N, r=0.0004, depth=dep, skip=mid, dirn=(-1.0, 0, 0))
        K.add("Under", a, b[:, ::-1], -c, mirror=True)
    slat = np.array(
        [(-0.0026, -0.026), (0.0026, -0.026), (0.0034, -0.004), (0.0018, 0), (-0.0018, 0), (-0.0034, -0.004)]
    )
    for z in (0.3245, 0.3462, 0.3680):
        y = np.linspace(-0.3165, 0.3165, 21)
        x = xf(fb, y, z) - 0.009
        K.add("Trim", *sweep(np.stack([x, y, np.full(21, z)], 1), slat, (1, 0, 0)), angle=40)
    P2 = L["intakeS"]
    for z in (0.3245, 0.3462, 0.3680):
        y = np.linspace(0.34, 0.72, 200)
        x = xf(fb, y, z)
        ok = sdf(V45f(np.stack([x, y, np.full(200, z)], 1)), intS) < -0.001
        a, b = y[ok].min(), y[ok].max()
        h = np.sqrt(max(0.0395**2 - (z - 0.3465) ** 2, 0))
        for y0, y1, m in ((a, 0.452 - h, 5), (0.452 + h, b, 13)):
            y = np.linspace(y0, y1, m)
            K.add(
                "Trim",
                *sweep(np.stack([xf(fb, y, z) - 0.010, y, np.full(m, z)], 1), slat, (1, 0.35, 0)),
                angle=40,
                mirror=True
            )
    # fog lamps
    yo = 0.452
    zo = 0.3465
    xo = float(xf(fb, yo, zo))
    c = (xo - 0.014, yo, zo)
    K.add(
        "Trim",
        *disc(c, (1, 0.12, 0), [(0.0400, -0.035), (0.0400, 0.001), (0.0370, 0.004), (0.0345, 0.001)], 30),
        mirror=True,
        angle=45
    )
    K.add(
        "Chrome",
        *disc(c, (1, 0.12, 0), [(0.0345 * k, -0.002 - 0.026 * (1 - k * k)) for k in np.linspace(1, 0, 6)], 30),
        mirror=True,
        angle=80
    )
    K.add(
        "LampGlass",
        *disc(c, (1, 0.12, 0), [(0.0347 * k, -0.001 + 0.005 * (1 - k * k)) for k in np.linspace(1, 0, 5)], 30),
        mirror=True,
        angle=80
    )
    K.add(
        "Chrome",
        *disc((c[0] - 0.012, yo, zo), (1, 0.12, 0), [(0.009, -0.01), (0.009, 0), (0.006, 0.004), (0, 0.005)], 12),
        mirror=True,
        angle=60
    )
    # ---- number plate
    xc = float(xf(fb, 0.0, 0.457))
    K.add("Trim", *(lambda v, t: (v + [xc + 0.0035, 0, 0.457], t))(*rbox((0.009, 0.532, 0.122), 0.0035, 1)))
    plate(K, (xc + 0.0088, 0, 0.457), (1, 0, 0.02))


def normalsF(F, P):
    return M.normals(F, P)


def plate(K, c, n):
    n = unit(np.array(n, float))
    up = unit(np.array([0, 0, 1.0]) - n * n[2])
    r = np.cross(up, n)
    o = rounded([(-0.26, -0.055), (0.26, -0.055), (0.26, 0.055), (-0.26, 0.055)], 0.007, 4)
    V = np.array(c) + o[:, :1] * r + o[:, 1:] * up
    T = fill(o)
    m = len(o)
    K.add("Plate", V, T, np.tile(n, (m, 1)), uv=np.stack([o[:, 0] / 0.52 + 0.5, 0.5 - o[:, 1] / 0.11], 1))
    K.add("Trim", np.concatenate([V, V - n * 0.004]), grid(2, m, False, True)[:, ::-1], angle=50)


grO = rounded([(0.345, 0.7135), (-0.345, 0.7135), (-0.317, 0.589), (0.317, 0.589)], [0.020, 0.020, 0.030, 0.030], 6)[
    ::-1
]
if __name__ == "__main__":
    PT = pickle.load(open("parts.pkl", "rb"))
    K = Kit()
    build(K, PT)
    print(K.count(), sum(K.count().values()))
    pickle.dump(K, open("k_front.pkl", "wb"))
