# one wheel in its own frame: x forward, y outwards, z up, origin at the hub. 225/40 R18, own rim design
import sys, pickle
from kit import *
import mesh as M
from surfaces import smax, smin, ss

R0 = 0.3172
HW = 0.1125


def tyre(K):
    # section (radius, y): bead, bulged side wall with a rim guard, rounded shoulder, slightly curved tread with two real grooves
    side = np.array(
        [
            (0.2235, -0.1030),
            (0.2310, -0.1066),
            (0.2385, -0.1078),
            (0.2430, -0.1108),
            (0.2570, -0.1125),
            (0.2740, -0.1122),
            (0.2900, -0.1096),
            (0.3030, -0.1040),
            (0.3115, -0.0975),
            (0.3152, -0.0900),
        ]
    )
    crown = lambda y: 0.3172 - 0.16 * y * y
    tr = [(crown(-0.064), -0.064)]
    for g in (-0.0225, 0.0225):
        tr += [
            (crown(g - 0.0055), g - 0.0055),
            (crown(g) - 0.0068, g - 0.0042),
            (crown(g) - 0.0068, g + 0.0042),
            (crown(g + 0.0055), g + 0.0055),
        ]
    tr += [(crown(0.064), 0.064)]
    pr = np.concatenate([side, np.array(tr), side[::-1] * [1, -1]])
    n = 60
    m = len(pr)
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pr, axis=0), axis=1))]
    # split the section at sharp edges so the grooves stay crisp
    d = unit(np.diff(pr, axis=0))
    nr = np.stack([d[:, 1], -d[:, 0]], 1)
    nr = nr if (nr * (pr[:-1] - [0.27, 0])).sum() > 0 else -nr
    rows = []
    nn = []
    ss_ = []
    seg = []
    k = 0
    for i in range(m):
        a = nr[i - 1] if i > 0 else nr[0]
        b = nr[i] if i < m - 1 else nr[-1]
        if (a * b).sum() < 0.80:
            rows += [pr[i], pr[i]]
            nn += [a, b]
            ss_ += [s[i]] * 2
            k += 2
        else:
            rows.append(pr[i])
            nn.append(unit(a + b))
            ss_.append(s[i])
            k += 1
        if i < m - 1:
            seg.append(k - 1)
    R = np.array(rows)
    Q = np.array(nn)
    M_ = len(R)
    a = np.linspace(0, 2 * np.pi, n + 1)
    V = np.stack(
        [
            R[:, 0][None] * np.cos(a)[:, None],
            np.broadcast_to(R[:, 1][None], (n + 1, M_)),
            R[:, 0][None] * np.sin(a)[:, None],
        ],
        -1,
    ).reshape(-1, 3)
    N = np.stack(
        [
            Q[:, 0][None] * np.cos(a)[:, None],
            np.broadcast_to(Q[:, 1][None], (n + 1, M_)),
            Q[:, 0][None] * np.sin(a)[:, None],
        ],
        -1,
    ).reshape(-1, 3)
    T = []
    for g in seg:
        i = np.arange(n)
        A = i * M_ + g
        B = (i + 1) * M_ + g
        T += [np.stack([A, B, B + 1], 1), np.stack([A, B + 1, A + 1], 1)]
    T = np.concatenate(T)
    f = V[T]
    fn = np.cross(f[:, 1] - f[:, 0], f[:, 2] - f[:, 0])
    T = T if (fn * N[T[:, 0]]).sum() > 0 else T[:, ::-1]
    K.add(
        "Tire",
        V,
        T,
        N,
        uv=np.stack([np.repeat(np.linspace(0, 1, n + 1), M_), np.tile(np.array(ss_) / s[-1], n + 1)], 1),
    )


def polar(r, a, y):
    return np.stack([r * np.sin(a), np.broadcast_to(y, np.shape(a * np.ones_like(r))), r * np.cos(a)], -1)


def face(r):
    return 0.0435 + 0.0330 * np.clip((r - 0.055) / 0.160, 0, 1.1) ** 1.65  # dished: the spokes rise towards the lip


def outward(V, T, up=1):
    a = V[T]
    return T if np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])[:, 1].sum() * up > 0 else T[:, ::-1]


def build(K):
    tyre(K)
    p = 2 * np.pi / 5
    # rim well: outer lip, step, drop centre (seen from outside and inside)
    pr = np.array(
        [
            (0.2350, 0.0975),
            (0.2338, 0.1005),
            (0.2300, 0.1010),
            (0.2268, 0.0985),
            (0.2235, 0.0900),
            (0.2195, 0.0835),
            (0.2140, 0.0800),
            (0.2085, 0.0690),
            (0.2062, 0.0400),
            (0.2062, -0.0300),
            (0.2110, -0.0650),
            (0.2190, -0.0960),
            (0.2230, -0.1035),
            (0.2310, -0.1045),
            (0.2350, -0.1010),
        ]
    )
    V, T = revolve(pr, 60, "y")
    a = V[T]
    fn = np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])
    c = a.mean(1)
    T = T if (fn * c * [1, 0, 1]).sum() < 0 else T[:, ::-1]
    K.add("Rim", V, T, angle=28)
    # spokes: machined top, chamfer, sloping flanks
    k = np.array([0, 0.10, 0.22, 0.36, 0.52, 0.68, 0.80, 0.89, 0.95, 1.0])
    r = 0.0665 + 0.1525 * k
    for i in range(5):
        for sg in (-1, 1):
            ca = sg * (0.105 + 0.128 * np.clip((r - 0.055) / 0.160, 0, 1)) + i * p
            w = (
                0.0125
                - 0.0034 * k
                + 0.0115 * np.clip((k - 0.80) / 0.2, 0, 1) ** 2
                + 0.0050 * np.clip((0.22 - k) / 0.22, 0, 1) ** 2
            )
            t = 0.0340 - 0.0110 * k
            h = face(r) - 0.0030 * np.clip((k - 0.86) / 0.14, 0, 1) ** 2
            G = []
            for d, z in (
                (-1, -1.0),
                (-1, -0.30),
                (-0.80, 0),
                (0.80, 0),
                (1, -0.30),
                (1, -1.0),
            ):  # section: d across, z down
                sl = 1 + 0.42 * (-z - 0.30) / 0.70 if z < -0.30 else 1.0
                off = d * w * sl
                zz = 0.0 if z == 0 else (-0.0036 if z == -0.30 else -t)
                G.append(polar(r, ca + off / r, h + zz))
            G = np.stack(G, 1)
            V = G.reshape(-1, 3)
            T = grid(len(r), 6, False, True)
            a = V[T]
            cc = G.mean(1)
            ref = a.mean(1) - cc[np.minimum(T.min(1) // 6, len(r) - 1)]
            T = T if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * ref).sum() > 0 else T[:, ::-1]
            K.add("Rim", V, T, angle=33)
        # web between the two spokes of a pair, a little lower than the spokes
        rr = np.array([0.0680, 0.0790, 0.0900, 0.1010])
        aa = np.linspace(-1, 1, 5)
        G = np.stack(
            [
                polar(
                    q + (0.0060 * np.abs(aa) ** 2 if n == 3 else 0 * aa),
                    i * p + aa * (0.105 + 0.128 * (q - 0.055) / 0.160),
                    face(q) - 0.0055,
                )
                for n, q in enumerate(rr)
            ],
            0,
        )
        E = G[-1] - [0, 0.020, 0]
        V = np.concatenate([G.reshape(-1, 3), E])
        T = grid(5, 5)
        T = np.concatenate([outward(V, T[(T < 20).all(1)]), T[~(T < 20).all(1)]])
        f = V[T[-1]]
        K.add("Rim", V[:20], outward(V[:20], grid(4, 5)), angle=30)
        q = grid(2, 5)
        W = np.concatenate([G[-1], E])
        a = W[q]
        ou = polar(np.array([1.0]), np.array([i * p]), 0.0)[0]
        q = q if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * ou).sum() > 0 else q[:, ::-1]
        K.add("Rim", W, q, angle=30)
    # hub face with bolt pockets and centre bore
    ci = lambda c, R, n: np.stack(
        [
            c[0] + R * np.cos(np.linspace(0, 2 * np.pi, n, endpoint=False)),
            c[1] + R * np.sin(np.linspace(0, 2 * np.pi, n, endpoint=False)),
        ],
        1,
    )
    bc = [(0.0550 * np.sin(p * i), 0.0550 * np.cos(p * i)) for i in range(5)]
    P, T = patch(
        ci((0, 0), 0.0705, 50), None, holes=[(ci((0, 0), 0.0318, 30), (0, 0))] + [(ci(c, 0.0118, 14), c) for c in bc]
    )
    Y = 0.0462
    V = np.stack([P[:, 0], 0 * P[:, 0] + Y, P[:, 1]], 1)
    K.add("Rim", V, outward(V, T))
    V, T = revolve([(0.0705, Y), (0.0735, Y - 0.0030), (0.0745, 0.012)], 50, "y")
    a = V[T]
    T = T if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * a.mean(1) * [1, 0, 1]).sum() > 0 else T[:, ::-1]
    K.add("Rim", V, T, angle=35)
    for c in bc:
        V, T = revolve([(0.0118, Y), (0.0112, Y - 0.013), (0, Y - 0.013)], 14, "y")
        a = V[T]
        T = (
            T
            if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * (a.mean(1) * [1, 0, 1] - [0, 1, 0])).sum() < 0
            else T[:, ::-1]
        )
        K.add("Rim", V + [c[0], 0, c[1]], T, angle=35)
        V, T = revolve(
            [
                (0.0084, Y - 0.013),
                (0.0084, Y - 0.0050),
                (0.0068, Y - 0.0030),
                (0.0038, Y - 0.0030),
                (0.0034, Y - 0.0060),
                (0, Y - 0.0060),
            ],
            6,
            "y",
        )
        a = V[T]
        T = (
            T
            if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * (a.mean(1) - [0, Y - 0.01, 0])).sum() > 0
            else T[:, ::-1]
        )
        K.add("Chrome", V + [c[0], 0, c[1]], T, angle=25)
    # centre cap with the maker's rings
    for mat, prf, an in (
        (
            "Chrome",
            [
                (0.0318, Y - 0.002),
                (0.0316, Y + 0.0012),
                (0.0302, Y + 0.0026),
                (0.0278, Y + 0.0026),
                (0.0268, Y + 0.0014),
            ],
            40,
        ),
        ("GlossBlack", [(0.0268, Y + 0.0014), (0.015, Y + 0.0026), (0, Y + 0.0030)], 80),
    ):
        V, T = revolve(prf, 30, "y")
        a = V[T]
        T = outward(V, T)
        K.add(mat, V, T, angle=an)
    dome = lambda r: np.interp(r, [0, 0.015, 0.0268], [Y + 0.0030, Y + 0.0026, Y + 0.0014])
    for V, T in four_rings(lambda u, v, d: np.stack([u, dome(np.hypot(u, v)) + d, v], 1), 0.0400, 0.0134, 0.0019, 0.0009, 0.0006, 20, 1):
        K.add("Chrome", V, T, angle=60)


def brake(K, front=True):
    Rd = 0.166 if front else 0.150
    yo = -0.004
    pr = [
        (0.075, yo - 0.030),
        (Rd - 0.004, yo - 0.030),
        (Rd, yo - 0.027),
        (Rd, yo - 0.019),
        (Rd - 0.012, yo - 0.018),
        (Rd - 0.012, yo - 0.012),
        (Rd, yo - 0.011),
        (Rd, yo - 0.003),
        (Rd - 0.004, yo),
        (0.090, yo),
        (0.088, yo + 0.0),
        (0.082, yo + 0.016),
        (0.060, yo + 0.018),
    ]
    V, T = revolve(pr, 44, "y")
    K.add("Disc", V, T, angle=35)
    # ring of holes, dark
    for k in range(16):
        for i, (rr, of) in enumerate(((0.144 if front else 0.129, 0), (0.120 if front else 0.108, 0.5))):
            b = 2 * np.pi * (k + of) / 16
            V, T = revolve([(0.0050, 0), (0, 0)], 6, "y")
            V = V + [rr * np.sin(b), yo + 0.0006, rr * np.cos(b)]
            K.add(
                "Under",
                V,
                T[:, ::-1] if (np.cross(V[T][:, 1] - V[T][:, 0], V[T][:, 2] - V[T][:, 0])[:, 1].sum() < 0) else T,
            )


def caliper(K, front=True):
    "four-piston caliper: a bevelled bridge over the disc with two raised piston covers"
    Rd = 0.166 if front else 0.150
    ce = np.radians(78 if front else -78)
    w = np.radians(31 if front else 25)
    ri, ro = Rd - 0.066, Rd + 0.016
    y0, y1 = -0.062, 0.0235
    sec = rounded([(ri, y0), (ro, y0), (ro, y1), (ri, y1)], [0.006, 0.012, 0.013, 0.010], 3)
    a = np.radians([-1.6, 0, 0, 1.6])
    st = (
        [(-w, 0.80), (-w + 0.03, 0.95), (-w + 0.075, 1.0)]
        + [(q, 1.0) for q in np.linspace(-w * 0.45, w * 0.45, 5)]
        + [(w - 0.075, 1.0), (w - 0.03, 0.95), (w, 0.80)]
    )
    c0 = np.array([(ri + ro) / 2, (y0 + y1) / 2])
    G = np.stack(
        [
            polar((c0[0] + (sec[:, 0] - c0[0]) * sc), 0 * sec[:, 0] + ce + an, c0[1] + (sec[:, 1] - c0[1]) * sc)
            for an, sc in st
        ],
        0,
    )
    m = len(sec)
    V = G.reshape(-1, 3)
    T = grid(len(st), m, False, True)
    f = fill(sec) if np.cross(np.r_[sec[1] - sec[0], 0], np.r_[sec[2] - sec[1], 0])[2] > 0 else fill(sec[::-1])
    a = V[T]
    cc = G.mean(1)
    ref = a.mean(1) - cc[np.minimum(T.min(1) // m, len(st) - 1)]
    if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * ref).sum() < 0:
        T = T[:, ::-1]
    for e in (0, len(st) - 1):
        q = f + e * m
        a = V[q]
        d = G[e].mean(0) - G[1 if e == 0 else e - 1].mean(0)
        T = np.concatenate([T, q if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * d).sum() > 0 else q[:, ::-1]])
    K.add("Caliper", V, T, angle=32)
    for an in (-w * 0.50, w * 0.50):
        V, T = revolve(
            [(0.0215, -0.002), (0.0205, 0.0030), (0.0175, 0.0048), (0.0130, 0.0048), (0.0115, 0.0036), (0, 0.0036)],
            20,
            "y",
        )
        T = outward(V, T)
        K.add("Caliper", V + polar(np.array([Rd - 0.028]), np.array([ce + an]), y1)[0], T, angle=30)


if __name__ == "__main__":
    out = {}
    for nm, fr in (("F", True), ("R", False)):
        s = Kit()
        if fr:
            build(s)
            out["spin"] = s
        d = Kit()
        brake(d, fr)
        c = Kit()
        caliper(c, fr)
        out["disc" + nm] = d
        out["cal" + nm] = c
    for k, v in out.items():
        print(k, v.count(), sum(v.count().values()))
    pickle.dump(out, open("k_wheel.pkl", "wb"))
