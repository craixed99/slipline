# details of the rear: lamps, plate recess with grip bar, exhaust, third brake light
from front import *


def tail_uv(V):
    s = V45r(V)
    return s


TS0, TS1 = float(tailO[:, 0].min()) - 0.002, float(tailO[:, 0].max()) + 0.002
TZ0, TZ1 = float(tailO[:, 1].min()) - 0.002, float(tailO[:, 1].max()) + 0.002


def build(K, PT):
    FL = lambda P: body(P) - (-0.0032 + 0.0056 * ss(np.abs(sdf(V45r(P), tailO)), 0.002, 0.016))
    import shapely.geometry as sg

    inn = np.array(sg.Polygon(tailO).buffer(-0.0024).exterior.coords)[:-1]
    s, T, V = lensmesh(FL, inn, "r", (0.0035, 0.008, 0.014), 0.020)
    N = M.normals(FL, V)
    a = V[T]
    T = T[:, ::-1] if (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * N[T[:, 0]]).sum() < 0 else T
    uv = np.stack([(s[:, 0] - TS0) / (TS1 - TS0), (TZ1 - s[:, 1]) / (TZ1 - TZ0)], 1)
    K.add("TailLight", V, T, N, uv=uv, mirror=True)
    K.add("Trim", *withrim(moved(PT["tailseal"], -0.0028), r=0.0006, depth=0.008), mirror=True)
    # ---- plate recess: walls and tilted floor (painted)
    p = resample(recO, 110, closed=True)
    X = xb(U, p[:, 0], p[:, 1])
    top = np.stack([X, p[:, 0], p[:, 1]], 1)
    fl = lambda z: np.interp(z, [0.695, 0.836], [-3.4835, -3.4275])
    q = p * [0.988, 1] + [0, 0]
    q[:, 1] = 0.7655 + (p[:, 1] - 0.7655) * 0.975
    bot = np.stack([fl(q[:, 1]), q[:, 0], q[:, 1]], 1)
    nt = M.normals(U, top)
    inw = unit(np.concatenate([np.zeros((110, 1)), np.array([[0, 0.7655]]) - p], 1))
    R = [top, top - nt * 0.0025 + inw * 0.0012, bot]
    K.add("Paint", np.concatenate(R), grid(3, 110, False, True), angle=60)
    f = fill(q) if np.cross(q[1] - q[0], q[2] - q[1]) > 0 else fill(q[::-1])
    a = bot[f]
    f = f[:, ::-1] if np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0])[:, 0].sum() > 0 else f
    K.add("Paint", bot, f)
    n = unit(np.array([-(0.836 - 0.695), 0, (-3.4275 + 3.4835)]))
    zc = 0.7735
    c = np.array([fl(zc), 0, zc]) + n * 0.0065
    plate(K, c + n * 0.0035, n)
    v, t = rbox((0.006, 0.530, 0.120), 0.0025, 1)
    v = v @ np.stack([n, (0, 1, 0), np.cross(n, (0, 1, 0))])
    K.add(
        "Trim",
        v + c - n * 0.0012,
        t if np.linalg.det(np.stack([n, (0, 1, 0), np.cross(n, (0, 1, 0))])) > 0 else t[:, ::-1],
    )
    # grip bar above the plate, with lock
    y = np.r_[-0.3205, -0.3195, -0.3165, -0.311, np.linspace(-0.29, 0.29, 19), 0.311, 0.3165, 0.3195, 0.3205]
    e = np.interp(np.abs(y), [0.311, 0.3165, 0.3195, 0.3205], [1, 0.86, 0.55, 0.18])
    zb = 0.8565
    path = np.stack([xb(U, y, zb) + 0.004, y, 0 * y + zb], 1)
    h = 0.0195
    w = 0.0165
    sec = rounded([(-h, -0.004), (h, -0.004), (h * 0.93, w), (-h * 0.93, w)], [0.0005, 0.0005, 0.0045, 0.0065], 3)
    nn = M.normals(U, path) * [1, 0.3, 1]
    V, T = sweep(path, sec, nn)
    m = len(sec)
    G = V.reshape(-1, m, 3)
    cc = path[:, None]
    G = cc + (G - cc) * e[:, None, None]
    K.add("Paint", G.reshape(-1, 3), T, angle=50)
    K.add(
        "Chrome",
        *disc(
            (path[13, 0] - 0.0195, 0, zb),
            (-1, 0, 0.12),
            [(0.0098, -0.004), (0.0098, 0.0012), (0.0080, 0.0026), (0.0062, 0.0012), (0, 0.0010)],
            20,
        ),
        angle=40
    )
    # the maker's rings on the boot lid (size and place measured in three photos)
    zr_ = 0.937
    nr = M.normals(U, np.array([[float(xb(U, 0.0, zr_)), 0, zr_]]))[0]
    at = lambda u, v, d: np.stack([xb(U, u, zr_ + v), u, zr_ + v], 1) + d[:, None] * nr
    for V, T in four_rings(at, 0.1825, 0.0585, 0.0066, 0.0048, 0.0015, 36):
        K.add("Chrome", V, T, angle=50)
    # ---- exhaust: two polished pipes in the cut-out
    for yy in (0.3885, 0.4715):
        K.add(
            "Chrome",
            *disc(
                (-3.474, yy, 0.2785),
                (-1, 0, 0.02),
                [
                    (0.0345, -0.16),
                    (0.0345, 0.018),
                    (0.0338, 0.0215),
                    (0.0322, 0.0225),
                    (0.0308, 0.0212),
                    (0.0302, 0.017),
                    (0.0302, -0.06),
                ],
                24,
            ),
            angle=50,
            mirror=True
        )
        K.add("Under", *disc((-3.474, yy, 0.2785), (-1, 0, 0.02), [(0.0302, -0.055), (0, -0.055)], 24), mirror=True)
    K.add(
        "Under",
        np.array([(-3.40, 0.30, 0.268), (-3.40, 0.56, 0.268), (-3.40, 0.56, 0.36), (-3.40, 0.30, 0.36)]),
        [(0, 2, 1), (0, 3, 2)],
        mirror=True,
    )
    # ---- third brake light behind the rear window
    x0 = -2.80
    z0 = float(zt(body, x0, 0.0))
    v, t = rbox((0.030, 0.230, 0.026), 0.006, 1)
    K.add("Trim", v + [x0 + 0.018, 0, z0 - 0.036], t)
    v, t = rbox((0.006, 0.206, 0.017), 0.0025, 1)
    K.add("TailLight", v + [x0 + 0.001, 0, z0 - 0.0355], t, uv=np.tile([0.06, 0.70], (len(v), 1)), angle=40)


if __name__ == "__main__":
    PT = pickle.load(open("parts.pkl", "rb"))
    K = Kit()
    build(K, PT)
    print(K.count(), sum(K.count().values()))
    pickle.dump(K, open("k_rear.pkl", "wb"))
    print("tail map", TS0, TS1, TZ0, TZ1)
