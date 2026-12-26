# meshes the outer panels and cuts them along the measured lines -> parts.npz (left half, y >= 0)
import sys, time, pickle
from surfaces import *
from kit import bis, _tri
from skimage.measure import marching_cubes
import mesh as M

H_ = float(sys.argv[1]) if len(sys.argv) > 1 else 0.012
D45 = 1 / np.sqrt(2)


def V45f(P):
    return np.stack([(np.abs(P[:, 1]) - P[:, 0]) * D45, P[:, 2]], 1)  # view from the front left / rear left


def V45r(P):
    return np.stack([(np.abs(P[:, 1]) + P[:, 0]) * D45, P[:, 2]], 1)


XZ = lambda P: P[:, [0, 2]]
YZ = lambda P: np.stack([np.abs(P[:, 1]), P[:, 2]], 1)
XY = lambda P: np.stack([P[:, 0], np.abs(P[:, 1])], 1)


def poly3(k, view, it=2, n=90):
    return smooth(resample(view(L[k]), n, closed=True), it, closed=True)


# ---- outlines
lampO = poly3("lamp", V45f, 1)
tl = L["taillight"]
tailO = V45r(tl)
tailO = rounded(np.concatenate([resample(tailO, 40), tailO[-1:] * 0.5 + tailO[:1] * 0.5]), 0.008, 4)
dlo = np.concatenate([XZ(resample(L["dlotop"], 60)), XZ(resample(L["dlobot"], 40))[::-1][1:-1]])
gF = XZ(L["glassF"])
gR = XZ(L["glassR"])
gQ = XZ(L["glassQ"])


# windscreen and rear screen seen from above (x,|y|): smooth curves through the measured points, centre top -> side -> corner -> centre bottom
def screen(top, sd, bot, r):
    ev = lambda a: np.polynomial.Polynomial(
        np.linalg.lstsq(np.stack([a[:, 1] ** 0, a[:, 1] ** 2, a[:, 1] ** 4], 1), a[:, 0], rcond=None)[0]
    )
    ft, fb_ = ev(top), ev(bot)
    c = np.polyfit(sd[:, 0], sd[:, 1], 4)
    y = lambda x: np.polyval(c, x)

    def corner(f, x):
        for _ in range(40):
            x = f(y(x) ** 2)
        return x, y(x)

    a, b = corner(ft, sd[0, 0]), corner(fb_, sd[-1, 0])
    t = np.linspace(0, 1, 40)
    T = np.stack([ft((t * a[1]) ** 2), t * a[1]], 1)
    S_ = np.stack([a[0] + (b[0] - a[0]) * t, y(a[0] + (b[0] - a[0]) * t)], 1)
    B_ = np.stack([fb_(((1 - t) * b[1]) ** 2), (1 - t) * b[1]], 1)
    o = np.concatenate([T, S_[1:], B_[1:]])
    import shapely.geometry as sg

    p = sg.Polygon(np.concatenate([o, (o * [1, -1])[::-1][1:-1]])).buffer(0)
    p = p.buffer(-r, quad_segs=10).buffer(r, quad_segs=10)
    q = np.array(p.exterior.coords)[:-1]
    return q, np.array([a, b])


wsO, wsC = screen(L["wscreentop"], L["wscreenside"], L["cowl"], 0.022)


# rear screen: straight sides, and an even curve along the top and where the glass meets the boot lid
RS_TOP = -2.405  # its upper edge in the middle


def rear_lines():
    y = np.linspace(0, 0.60, 16)
    top = np.stack([RS_TOP + 0.030 * (y / 0.495) ** 2, y], 1)
    f = lambda x: rearscreen(SF["U"]["D"](x, y), y) - x
    bot = np.stack([bis(f, np.full(16, -2.80), np.full(16, -3.25)), y], 1)
    x0, x1 = np.interp(0.495, y, top[:, 0]), np.interp(0.592, y, bot[:, 0])
    t = np.linspace(0, 1, 12)
    return top, np.stack([x0 + (x1 - x0) * t, 0.495 + (0.592 - 0.495) * t], 1), bot


rsO, rsC = screen(*rear_lines(), 0.022)


def rear_pane(F, inset=0.027):
    "left half of the rear screen: one clean pane through the edge of its opening -> black border, clear glass"
    import shapely.geometry as sg

    def terms(x, y):
        q, w = x + 2.7, y * y
        return np.stack([q**0, q, q * q, q**3, w, w * q, w * w], 1)

    e = resample(rsO, 240, closed=True)
    z = bis(lambda z: F(np.stack([e[:, 0], np.abs(e[:, 1]), z], 1)), np.full(240, 0.45), np.full(240, 1.6))
    c = np.linalg.lstsq(terms(*e.T), z, rcond=None)[0]
    print("  rear pane: %.1f mm off the edge of its opening at most" % (1e3 * np.abs(terms(*e.T) @ c - z).max()))
    half = sg.box(-4, 0, 0, 2)
    pg = sg.Polygon(rsO)
    inner = pg.buffer(-inset, join_style=1, quad_segs=6)

    def chain(k):  # its outline from the middle of the top round the side to the middle of the bottom
        q = np.array(k.intersection(half).exterior.coords)[:-1]
        m = np.where(q[:, 1] < 1e-7)[0]
        q = np.roll(q, -m[1] if m[1] == m[0] + 1 else -m[0], 0)
        q[[0, -1], 1] = 0
        q = np.array(sg.LineString(q).simplify(0.0002).coords)
        return q if q[0, 0] > q[-1, 0] else q[::-1]

    o, i = chain(pg), chain(inner)
    n, m = len(o), len(i)
    k = np.arange(n + m - 1)
    seg = np.concatenate([np.stack([k, k + 1], 1)[k != n - 1], [(0, n), (n - 1, n + m - 1), (n, n + m - 1)]])
    r = _tri.triangulate(dict(vertices=np.concatenate([o, i]), segments=seg), "pq20a0.003Q")
    P, T = r["vertices"], r["triangles"].astype(np.int64)
    a = P[T]
    d = (a[:, 1] - a[:, 0])[:, ::-1] * (a[:, 2] - a[:, 0])
    T[d[:, 1] - d[:, 0] < 0] = T[d[:, 1] - d[:, 0] < 0][:, ::-1]
    q, y = P[:, 0] + 2.7, P[:, 1]
    V = np.stack([P[:, 0], y, terms(P[:, 0], y) @ c], 1)
    N = unit(np.stack([-(c[1] + 2 * c[2] * q + 3 * c[3] * q * q + c[5] * y * y), -2 * y * (c[4] + c[5] * q + 2 * c[6] * y * y), 0 * q + 1], 1))
    import shapely

    clear = shapely.contains_xy(inner, *P[T].mean(1).T)
    out = []
    for s in (~clear, clear):
        k = np.unique(T[s])
        m = np.zeros(len(P), int)
        m[k] = np.arange(len(k))
        out.append((V[k], m[T[s]], N[k]))
    return out
XY2 = lambda P: P[:, [0, 1]]


def yz2(P):
    return np.stack([np.abs(P[:, 1]), P[:, 2]], 1)


intS = poly3("intakeS", V45f, 2)
recO = rounded([(-0.302, 0.695), (0.302, 0.695), (0.318, 0.836), (-0.318, 0.836)], [0.022, 0.022, 0.012, 0.012], 5)
exO = rounded([(0.342, 0.10), (0.518, 0.10), (0.518, 0.322), (0.342, 0.322)], [0.001, 0.001, 0.026, 0.026], 6)
if __name__ == "__main__":
    np.set_printoptions(precision=3, suppress=True, linewidth=180)
    t0 = time.time()
    PARTS = {}

    def mesh(F, lo, hi, h):
        V, T = M.iso(F, lo, hi, h, 2)
        return V, T

    def cut(V, T, Lk, g, F, snap=0.22):
        return split(V, T, g, lock=Lk, proj=lambda P: M.project_on(F, P, 1), snap=snap)

    def cutaway(V, T, K, g, F):
        V, T, K = cut(V, T, K, g, F)
        return V, T[~side(V, T, g)], K  # removes g<0

    def take(name, F, V, T, sel, eps=0.00035, maxlen=0.14, angle=16.0):
        if not sel.any():
            print("empty", name)
            return
        v, t = compact(V, T[sel])
        v, t = tidy(v, t)
        n = M.normals(F, v)
        a = len(t)
        v, t, n = simplify(v, t, n, eps=eps, maxlen=maxlen, angle=angle)
        PARTS[name] = (v, t, M.normals(F, v))
        print("  %-12s %6d -> %5d triangles" % (name, a, len(t)))

    # --- upper body
    V, T = mesh(body, (-3.62, -0.03, 0.30), (0.95, 0.95, 1.46), H_)
    print("mesh", len(T), "%.1fs" % (time.time() - t0))
    K = None
    V, T, K = cutaway(V, T, K, lambda P: P[:, 1], body)  # left half
    for g in (
        lambda P: arch(P, 0),
        lambda P: arch(P, 1),
        lambda P: fb(P) - 0.0058,
        lambda P: rb(P) - 0.0058,
        lambda P: P[:, 2] - 0.334,
    ):
        V, T, K = cutaway(V, T, K, g, body)
    print("outer cuts", len(T), "%.1fs" % (time.time() - t0))
    fr = lambda P: P[:, 0] > 0.2
    re = lambda P: P[:, 0] < -3.0
    big = lambda ok, v: np.where(ok, v, 9.0)
    gLampO = lambda P: np.where(fr(P) & (np.abs(P[:, 1]) > 0.25), sdf(V45f(P), lampO), 0.5)
    gLamp = lambda P: gLampO(P) + 0.0065  # lens inside its black seal
    gTailO = lambda P: np.where(re(P) & (np.abs(P[:, 1]) > 0.35), sdf(V45r(P), tailO), 0.5)
    gTail = lambda P: gTailO(P) + 0.0035
    side_ = lambda P: (np.abs(P[:, 1]) > 0.35) & (P[:, 2] > 0.85) & (P[:, 0] < -0.4) & (P[:, 0] > -2.75)
    gDlo = lambda P: np.where(side_(P), sdf(XZ(P), dlo), 0.5)
    belt = L["dlobot"][np.argsort(L["dlobot"][:, 0])]
    zb = lambda P: np.interp(P[:, 0], belt[:, 0], belt[:, 2]) + 0.013 - P[:, 2]  # black strip under the glass
    gl = lambda q: (lambda P: np.where(side_(P), np.maximum(sdf(XZ(P), q), zb(P)), 0.5))
    gGF, gGR, gGQ = gl(gF), gl(gR), gl(gQ)
    gWs = lambda P: np.where((P[:, 0] > -1.3) & (P[:, 2] > 0.86) & (P[:, 0] < 0.1), sdf(XY2(P), wsO), 0.5)
    gRs = lambda P: np.where((P[:, 0] < -2.1) & (P[:, 0] > -3.35) & (P[:, 2] > 0.94), sdf(XY2(P), rsO), 0.5)
    grO = rounded([(-0.345, 0.7135), (0.345, 0.7135), (0.317, 0.589), (-0.317, 0.589)], [0.020, 0.020, 0.030, 0.030], 6)
    gGr = lambda P: np.where(P[:, 0] > 0.6, sdf(YZ(P), grO), 0.5)
    cuts = dict(
        lampO=gLampO,
        lamp=gLamp,
        tailO=gTailO,
        tail=gTail,
        dlo=gDlo,
        gF=gGF,
        gR=gGR,
        gQ=gGQ,
        ws=gWs,
        wsG=lambda P: gWs(P) + 0.031,
        rs=gRs,
        rsG=lambda P: gRs(P) + 0.027,
        gr=gGr,
        rec=lambda P: np.where(P[:, 0] < -3.3, sdf(YZ(P), recO), 0.5),
        lamp2=lambda P: gLampO(P) + 0.0145,
        tail2=lambda P: gTailO(P) + 0.0085,
        tail3=lambda P: gTailO(P) + 0.017,
    )
    for k, g in cuts.items():
        V, T, K = cut(V, T, K, g, body)
    print("inner cuts", len(T), "%.1fs" % (time.time() - t0))
    I = {k: side(V, T, g) for k, g in cuts.items()}
    lens = I["lamp"]
    seal = I["lampO"] & ~I["lamp"]
    tail = I["tail"]
    tseal = I["tailO"] & ~tail
    glass = I["gF"] | I["gR"] | I["gQ"]
    frame = I["dlo"] & ~glass
    paint = ~(I["lampO"] | I["tailO"] | I["dlo"] | I["ws"] | I["rs"] | I["gr"] | I["rec"])
    take("paint", body, V, T, paint)
    take("lens", body, V, T, lens, 0.0002, 0.05)
    take("lampseal", body, V, T, seal, 0.0003)
    take("tail", body, V, T, tail, 0.0002, 0.05)
    take("tailseal", body, V, T, tseal, 0.0003)
    take("frame", body, V, T, frame)
    take("glassF", body, V, T, I["gF"])
    take("glassR", body, V, T, I["gR"])
    take("glassQ", body, V, T, I["gQ"])
    take("wsborder", body, V, T, I["ws"] & ~I["wsG"])
    take("wsglass", body, V, T, I["wsG"])
    PARTS["rsborder"], PARTS["rsglass"] = rear_pane(body)
    take("grillehole", body, V, T, I["gr"])
    # --- front bumper
    V, T = mesh(fb, (0.12, -0.03, 0.17), (1.02, 0.95, 0.66), H_ * 0.9)
    K = None
    ztop = 0.236  # paint ends here, black lip below
    gIS = lambda P: np.where(P[:, 0] > 0.5, sdf(V45f(P), intS), 0.5)
    icO = rounded([(-0.318, 0.389), (0.318, 0.389), (0.318, 0.3035), (-0.318, 0.3035)], 0.012, 4)
    gIC = lambda P: np.where(P[:, 0] > 0.5, sdf(YZ(P), icO), 0.5)
    for g in (
        lambda P: P[:, 1],
        lambda P: arch(P, 0),
        lambda P: np.where(P[:, 2] > 0.48, upper(P) + 0.010, 0.1),
        lambda P: P[:, 2] - 0.196,
    ):
        V, T, K = cutaway(V, T, K, g, fb)
    cb = dict(iS=gIS, iC=gIC, low=lambda P: P[:, 2] - ztop)
    for k, g in cb.items():
        V, T, K = cut(V, T, K, g, fb)
    I = {k: side(V, T, g) for k, g in cb.items()}
    take("fpaint", fb, V, T, ~(I["iS"] | I["iC"] | I["low"]))
    take("flip", fb, V, T, I["low"], 0.0005)
    take("intakeS", fb, V, T, I["iS"], 0.0005)
    take("intakeC", fb, V, T, I["iC"], 0.0005)
    # --- rear bumper
    V, T = mesh(rb, (-3.75, -0.03, 0.17), (-2.68, 0.95, 0.70), H_ * 0.9)
    K = None
    for g in (
        lambda P: P[:, 1],
        lambda P: arch(P, 1),
        lambda P: np.where(P[:, 2] > 0.52, upper(P) + 0.010, 0.1),
        lambda P: P[:, 2] - 0.262,
        lambda P: np.where(P[:, 0] < -3.2, sdf(np.stack([P[:, 1], P[:, 2]], 1), exO), 0.5),
    ):
        V, T, K = cutaway(V, T, K, g, rb)
    g = lambda P: P[:, 2] - 0.284
    V, T, K = cut(V, T, K, g, rb)
    lo = side(V, T, g)
    take("rpaint", rb, V, T, ~lo)
    take("rlip", rb, V, T, lo, 0.0005)
    # --- sill
    V, T = mesh(sill, (-2.5, 0.60, 0.17), (-0.1, 0.87, 0.35), H_ * 0.8)
    K = None
    for g in (lambda P: P[:, 1] - 0.70, lambda P: arch(P, 0), lambda P: arch(P, 1)):
        V, T, K = cutaway(V, T, K, g, sill)
    take("sill", sill, V, T, np.ones(len(T), bool), 0.0009, 0.6, 30.0)
    print("all parts", sum(len(p[1]) for p in PARTS.values()), "triangles (one half) %.1fs" % (time.time() - t0))
    pickle.dump(PARTS, open("parts.pkl", "wb"))
