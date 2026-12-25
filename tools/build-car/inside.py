# interior: seats, dashboard, wheel, doors, shelf, roof lining
from front import *


def sbox(P, c, s, r, R=None):  # rounded box, distance
    q = P - np.array(c, float)
    q = q @ R if R is not None else q
    d = np.abs(q) - (np.array(s, float) / 2 - r)
    return np.linalg.norm(np.maximum(d, 0), axis=1) + np.minimum(d.max(1), 0) - r


def solid(K, mat, F, lo, hi, h, eps=0.0012, mirror=False, angle=30):
    V, T = M.iso(F, lo, hi, h, 2)
    V, T = tidy(V, T)
    v, t, n = simplify(V, T, M.normals(F, V), eps=eps, maxlen=0.35, angle=angle)
    K.add(mat, v, t, M.normals(F, v), mirror=mirror)


def build(K, PT):
    Rb = rot("y", -15)
    Rh = rot("y", -12)

    def seat(P):
        back = sbox(P, (-1.665, 0.365, 0.80), (0.125, 0.50, 0.62), 0.055, Rb)
        bol = np.minimum(
            sbox(P, (-1.625, 0.165, 0.76), (0.13, 0.075, 0.46), 0.036, Rb),
            sbox(P, (-1.625, 0.565, 0.76), (0.13, 0.075, 0.46), 0.036, Rb),
        )
        base = sbox(P, (-1.36, 0.365, 0.515), (0.55, 0.51, 0.17), 0.06, rot("y", 6))
        return smin(smin(back, bol, 0.05), base, 0.07)

    solid(K, "Interior", seat, (-1.90, 0.05, 0.38), (-1.02, 0.68, 1.18), 0.020, mirror=True)
    solid(
        K,
        "Interior",
        lambda P: np.minimum(
            sbox(P, (-1.760, 0.365, 1.205), (0.095, 0.275, 0.165), 0.043, Rh),
            np.minimum(
                sbox(P, (-1.735, 0.315, 1.10), (0.014, 0.014, 0.12), 0.006, Rh),
                sbox(P, (-1.735, 0.415, 1.10), (0.014, 0.014, 0.12), 0.006, Rh),
            ),
        ),
        (-1.86, 0.20, 1.03),
        (-1.66, 0.53, 1.31),
        0.0135,
        mirror=True,
    )
    R2 = rot("y", -22)
    arch_ = lambda P: np.maximum(
        np.hypot(P[:, 0] - WR[0], P[:, 2] - WR[1]) - 0.385, 0.452 - np.abs(P[:, 1])
    )  # room for the wheel arch
    solid(
        K,
        "Interior",
        lambda P: np.maximum(
            smin(
                sbox(P, (-2.475, 0, 0.79), (0.15, 1.26, 0.50), 0.06, R2),
                sbox(P, (-2.20, 0, 0.555), (0.56, 1.28, 0.18), 0.07),
                0.06,
            ),
            -arch_(P),
        ),
        (-2.75, -0.70, 0.40),
        (-1.88, 0.70, 1.10),
        0.026,
    )
    solid(
        K,
        "Interior",
        lambda P: sbox(P, (-2.612, 0.36, 1.052), (0.085, 0.255, 0.125), 0.038, R2),
        (-2.70, 0.20, 0.96),
        (-2.52, 0.52, 1.15),
        0.014,
        mirror=True,
    )
    # parcel shelf up to the rear window
    y = np.linspace(-0.60, 0.60, 9)
    x1 = xb_g(y, 1.006)
    xs_ = np.linspace(0, 1, 7)[:, None] * (x1 + 0.012 + 2.545) - 2.545
    hw = ys(upper, np.linspace(-2.545, float(x1[0]) + 0.012, 7), np.full(7, 1.0)) - 0.012
    K.add(
        "Interior",
        np.stack([xs_, (y / 0.60) * hw[:, None], 0 * xs_ + 0.996 + 0 * y], -1).reshape(-1, 3),
        grid(7, 9)[:, ::-1],
    )
    xe = x1 + 0.012
    K.add(
        "Interior",
        np.concatenate(
            [
                np.stack([xe, y / 0.60 * hw[-1], 0 * y + 0.996], 1),
                np.stack([xb_g(y / 0.60 * hw[-1], 1.010) + 0.005, y / 0.60 * hw[-1], 0 * y + 1.010], 1),
            ]
        ),
        grid(2, 9)[:, ::-1],
        angle=80,
    )
    # trim beside the rear bench, above the wheel arch
    x = np.linspace(-1.96, -3.0, 8)
    hw = ys(body, x, 0 * x + 0.90) - 0.010
    K.add(
        "Interior",
        np.concatenate([np.stack([x, 0 * x + 0.52, 0 * x + 0.80], 1), np.stack([x, hw, 0 * x + 0.80], 1)]),
        grid(2, 8),
        mirror=True,
    )
    K.add(
        "Interior",
        np.array([(x[0], 0.52, 0.40), (x[0], hw[0], 0.40), (x[0], hw[0], 0.80), (x[0], 0.52, 0.80)]),
        [(0, 1, 2), (0, 2, 3), (0, 2, 1), (0, 3, 2)],
        mirror=True,
    )
    # dashboard: profile across the car
    pr = smooth(
        resample(
            np.array(
                [
                    (-0.52, 0.925),
                    (-0.60, 0.962),
                    (-0.76, 0.972),
                    (-0.865, 0.950),
                    (-0.905, 0.905),
                    (-0.915, 0.800),
                    (-0.885, 0.690),
                    (-0.860, 0.560),
                    (-0.55, 0.560),
                ]
            ),
            26,
        ),
        2,
    )
    y = np.linspace(-0.70, 0.70, 15)
    w = 1 - 0.10 * (np.abs(y) / 0.7) ** 4
    V = np.stack(
        [np.repeat(pr[None, :, 0], 15, 0), np.repeat(y[:, None], 26, 1), 0.56 + (pr[None, :, 1] - 0.56) * w[:, None]],
        -1,
    ).reshape(-1, 3)
    K.add("Interior", V, grid(15, 26), angle=50)
    c = L["cowl"]
    c = c[np.argsort(np.abs(c[:, 1]))]
    ay = np.minimum(np.abs(y), np.abs(c[:, 1]).max())
    cx = np.interp(ay, np.abs(c[:, 1]), c[:, 0]) - 0.30 * (np.abs(y) - ay)
    cz_ = np.interp(ay, np.abs(c[:, 1]), c[:, 2])
    K.add(
        "Interior",
        np.concatenate([np.stack([cx + 0.006, y, cz_ - 0.016], 1), np.stack([0 * y - 0.525, y, 0.56 + 0.367 * w], 1)]),
        grid(2, 15)[:, ::-1],
        angle=60,
    )  # up to the windscreen
    x = np.linspace(-0.37, -0.93, 7)
    hw = ys(body, x, 0 * x + 0.925) - 0.008
    K.add(
        "Interior",
        np.concatenate([np.stack([x, 0 * x + 0.66, 0 * x + 0.918], 1), np.stack([x, hw, 0 * x + 0.918], 1)]),
        grid(2, 7),
        mirror=True,
    )  # out to the doors
    solid(
        K,
        "Interior",
        lambda P: sbox(P, (-0.875, 0.365, 0.975), (0.24, 0.40, 0.09), 0.04, rot("y", 8)),
        (-1.03, 0.14, 0.90),
        (-0.72, 0.60, 1.05),
        0.014,
    )
    K.add("Trim", *(lambda v, t: (v @ rot("y", -6).T + [-0.912, 0, 0.80], t))(*rbox((0.012, 0.19, 0.20), 0.004, 1)))
    solid(
        K,
        "Interior",
        lambda P: smin(
            sbox(P, (-1.33, 0, 0.50), (0.90, 0.17, 0.24), 0.04),
            sbox(P, (-1.05, 0, 0.56), (0.30, 0.17, 0.22), 0.05, rot("y", 18)),
            0.06,
        ),
        (-1.82, -0.12, 0.36),
        (-0.85, 0.12, 0.72),
        0.022,
    )
    # steering wheel
    c = np.array([-1.055, 0.365, 0.915])
    ax = unit(np.array([-0.90, 0, 0.42]))
    up = unit(np.array([0, 0, 1.0]) - ax * ax[2])
    r = np.cross(ax, up)
    th = np.linspace(0, 2 * np.pi, 30, endpoint=False)
    p = c + 0.182 * (np.cos(th)[:, None] * r + np.sin(th)[:, None] * up)
    a = np.linspace(0, 2 * np.pi, 7, endpoint=False)
    K.add("Interior", *sweep(p, np.stack([0.0155 * np.cos(a), 0.0135 * np.sin(a)], 1), ax, closed=True), angle=70)
    for d in (-12, 192, 270):
        q = np.radians(d)
        K.add(
            "Interior",
            *sweep(
                np.array([c - ax * 0.022, c - ax * 0.012 + 0.178 * (np.cos(q) * r + np.sin(q) * up)]),
                np.array([(-0.020, -0.006), (0.020, -0.006), (0.017, 0.005), (-0.017, 0.005)]),
                ax,
            ),
            angle=40
        )
    K.add(
        "Interior",
        *disc(c - ax * 0.024, ax, [(0.062, -0.02), (0.060, 0.008), (0.046, 0.020), (0, 0.025)], 20),
        angle=60
    )
    K.add("Interior", *tube([c - ax * 0.03, c - ax * 0.20], 0.030, 10))
    # inner door skins, pillars and roof lining: the body pushed inwards, only where it can be seen
    V, T = M.iso(lambda P: upper(P) + 0.010, (-3.30, -0.03, 0.86), (-0.40, 0.80, 1.42), 0.024, 2)
    g = lambda P: P[:, 1]
    V, T, k = split(V, T, g)
    T = T[~side(V, T, g)]
    win = [
        (XZ, dlo, -0.009, lambda P: np.abs(P[:, 1]) > 0.35),
        (XY2, wsO, 0.004, lambda P: P[:, 0] > -1.25),
        (XY2, rsO, 0.004, lambda P: P[:, 0] < -2.15),
    ]
    for f, o, m, ok in win:
        h = lambda P: np.where(ok(P) & (P[:, 2] > 0.85), sdf(f(P), o) - m, 0.5)
        V, T, k = split(V, T, h, lock=k, snap=0.15)
        T = T[~side(V, T, h)]
    T = T[(V[T][:, :, 2].mean(1) > 0.90) & ((V[T][:, :, 0].mean(1) > -2.95) | (V[T][:, :, 0].mean(1) > -3.22))]
    if len(T):
        v, t = compact(V, T)
        v, t = tidy(v, t)
        F = lambda P: upper(P) + 0.010
        v, t, n = simplify(v, t, M.normals(F, v), eps=0.002, maxlen=0.4, angle=40)
        K.add("Lining", v, t[:, ::-1], -M.normals(F, v), mirror=True)
    x = np.r_[np.linspace(-0.42, -2.20, 9), -2.222, -2.235, -2.26, -2.30, -2.36, -2.45, -2.62]
    zt_ = 0.93
    f_ = np.linspace(0, 1, len(x))
    low_ = np.maximum(0.40, WR[1] + np.sqrt(np.maximum(0.402**2 - (x - WR[0]) ** 2, 0)))
    # stays above the rear wheel arch
    y = ys(body, x, zt_ + 0.012 * f_ * 3.2) - 0.014
    K.add(
        "Interior",
        np.concatenate(
            [
                np.stack([x, y, 0 * x + zt_ + 0.012 * f_ * 3.2], 1),
                np.stack([x, y - 0.05, 0 * x + zt_ - 0.01 + 0.036 * f_], 1),
                np.stack([x, y - 0.03, low_], 1),
            ]
        ),
        grid(3, len(x))[:, ::-1],
        angle=50,
        mirror=True,
    )  # ends above the rear wheel arch
    V, T, N = PT["frame"]
    K.add("Interior", V - N * 0.012, T[:, ::-1], -N, mirror=True)  # inner side of the window frames
    for b in ("wsborder", "rsborder"):
        V, T, N = PT[b]
        K.add("Under", V - N * 0.0045, T[:, ::-1], -N, mirror=True)  # and of the black borders of the screens
    # floor of the cabin and inner mirror
    for x0, x1_, y1 in ((-0.5, -2.2, 0.72), (-2.2, -2.6, 0.45)):
        K.add(
            "Interior",
            np.array([(x0, -y1, 0.40), (x0, y1, 0.40), (x1_, y1, 0.40), (x1_, -y1, 0.40)]),
            [(0, 1, 2), (0, 2, 3)],
        )
    v, t = rbox((0.022, 0.235, 0.066), 0.010, 2)
    xm = float(xf(upper, np.array([0.0]), np.array([1.285]), -1.9, -0.3)[0])
    K.add("Trim", v @ rot("y", -8).T + [xm - 0.075, 0, 1.272], t, angle=60)
    K.add("Trim", *tube([(xm - 0.066, 0, 1.285), (xm - 0.012, 0, 1.312)], 0.008, 6))


def xb_g(y, z):
    return xf(upper, y, z, -2.2, -3.2)


if __name__ == "__main__":
    PT = pickle.load(open("parts.pkl", "rb"))
    K = Kit()
    build(K, PT)
    print(K.count(), sum(K.count().values()))
    pickle.dump(K, open("k_in.pkl", "wb"))
