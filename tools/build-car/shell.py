# painted panels with rounded edges, inner lining, floor and wheel wells
from front import *

PANELS = ("paint", "fpaint", "rpaint", "sill")


def edges(p, skip):
    "border edges of a panel that get an edge strip: vertex a, vertex b, triangle, corner and the outward frame at both ends"
    V, T, N = p
    n = len(V)
    key = {}
    for c in range(3):
        for t, (a, b) in enumerate(zip(T[:, c].tolist(), T[:, (c + 1) % 3].tolist())):
            key[(a, b)] = (t, c)
    A = []
    B = []
    R = []
    OA = []
    OB = []
    for L_ in loops(T):
        cl = L_[0] == L_[-1]
        i = np.array(L_[:-1] if cl else L_)
        if len(i) < 3:
            continue
        P = V[i]
        o = edgeframes(P, N[i], cl)
        sk = skip(P)
        m = len(i)
        for k in range(m if cl else m - 1):
            j = (k + 1) % m
            if sk[k] and sk[j]:
                continue
            A.append(i[k])
            B.append(i[j])
            R.append(key[(i[k], i[j])])
            OA.append(o[k])
            OB.append(o[j])
    return np.array(A), np.array(B), np.array(R), np.array(OA), np.array(OB)


def noedge(
    p,
):  # no edge strip on the centre line, around the side windows, the grille, the screens and the plate recess (covered by other parts)
    s = mid(p) | (
        (np.abs(p[:, 1]) > 0.35)
        & (p[:, 2] > 0.88)
        & (p[:, 0] < -0.4)
        & (p[:, 0] > -2.75)
        & (np.abs(sdf(XZ(p), dlo)) < 0.002)
    )
    g = np.stack([p[:, 1], p[:, 2]], 1)
    return (
        s
        | ((p[:, 0] > 0.6) & (np.abs(sdf(g, grO)) < 0.002))
        | ((p[:, 0] < -3.3) & (p[:, 2] > 0.66) & (np.abs(sdf(g, recO)) < 0.002))
    )


def walls(p, r=0.0014, depth=0.013):
    V, T, N = p
    A, B, R, OA, OB = edges(p, noedge)
    q = [V[A] + OA * r - N[A] * r, V[B] + OB * r - N[B] * r, V[B] + OB * r - N[B] * depth, V[A] + OA * r - N[A] * depth]
    m = len(A)
    G = np.concatenate(q)
    M_ = np.concatenate([unit(OA), unit(OB), unit(OB), unit(OA)])
    i = np.arange(m)
    T2 = np.concatenate([np.stack([i + m, i, i + 3 * m], 1), np.stack([i + m, i + 3 * m, i + 2 * m], 1)])
    a = G[T2]
    ok = (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * M_[T2[:, 0]]).sum(1) > 0
    T2[~ok] = T2[~ok][:, ::-1]
    return G, T2, M_, None


def rounds(p, r=0.0014):
    "rounded edge strip; returns also (triangle, corner) of every edge so that it can take over the texture position"
    V, T, N = p
    A, B, R, OA, OB = edges(p, noedge)
    m = len(A)
    G = np.concatenate([V[A], V[B], V[B] + OB * r - N[B] * r, V[A] + OA * r - N[A] * r])
    M_ = np.concatenate([N[A], N[B], unit(OB + 0.25 * N[B]), unit(OA + 0.25 * N[A])])
    i = np.arange(m)
    T2 = np.concatenate([np.stack([i, i + 2 * m, i + m], 1), np.stack([i, i + 3 * m, i + 2 * m], 1)])
    a = G[T2]
    ok = (np.cross(a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]) * M_[T2].sum(1)).sum(1) > 0
    T2[~ok] = T2[~ok][:, ::-1]
    return G, T2, M_, R


def build(K, PT):
    for k in PANELS:
        K.add("Paint", *PT[k], mirror=True)
        V, T, N, _ = walls(PT[k])
        K.add("Under", V, T, N, mirror=True)
    for k in ("flip", "rlip"):
        K.add("Trim", *withrim(PT[k], r=0.0012, depth=0.012, skip=mid), mirror=True)
    # wheel wells: follow the arch, closed towards the middle
    for w, c, A, yi, a0, a1, zl in ((0, WF, AF, 0.445, -103, 101, 0.212), (1, WR, AR, 0.470, -94, 103, 0.212)):
        a = np.radians(
            np.unique(
                np.r_[np.linspace(a0, a1, 32), 85.45, 85.9] if w == 1 else np.r_[np.linspace(a0, a1, 32), -85.45, -85.9]
            )
        )
        q = np.clip(a, -1.75, 1.75)
        r = A[0] + A[1] * q + A[2] * q * q + A[3] * q**3 + A[4] * q**4 + 0.004
        zs = c[1] + r * np.cos(a)
        xs = c[0] + r * np.sin(a)
        atsill = (zs < 0.332) & (xs > -2.4) & (xs < -0.2)
        r = np.where(atsill, r - 0.0062, r)
        x = c[0] + r * np.sin(a)
        z = np.maximum(c[1] + r * np.cos(a), np.where(atsill, 0.192, zl))
        zq = np.maximum(z, 0.20)
        yo = np.maximum.reduce(
            [
                np.where(F(np.stack([x, 0 * x + 0.5, zq], 1)) < 0, ys(F, x, zq), 0)
                for F in ((body, fb) if w == 0 else (body, rb))
            ]
            + [
                np.where(
                    atsill,
                    bis(lambda y: sill(np.stack([x, y, np.clip(zq, 0.200, 0.324)], 1)), 0 * x + 0.735, 0 * x + 0.90)
                    + 0.006,
                    0,
                )
            ]
        )
        yo = np.where(yo < 0.6, 0.80, yo) - 0.010
        ring = lambda y, s=1.0: np.stack([c[0] + (x - c[0]) * s, 0 * x + y, c[1] + (z - c[1]) * s], 1)
        G = np.concatenate(
            [ring(yo), ring(yi + 0.02), ring(yi, 0.95), np.stack([c[0] + (x - c[0]) * 0.95, 0 * x + yi, 0 * x + zl], 1)]
        )
        K.add("Under", G, grid(4, len(a))[:, ::-1], angle=50, mirror=True)
    # floor
    K.add(
        "Under",
        np.array(
            [
                (0.38, 0, 0.218),
                (0.80, 0, 0.218),
                (0.775, 0.30, 0.218),
                (0.68, 0.54, 0.218),
                (0.50, 0.69, 0.218),
                (0.38, 0.71, 0.218),
            ]
        ),
        [(0, 2, 1), (0, 3, 2), (0, 4, 3), (0, 5, 4)],
        mirror=True,
    )
    K.add(
        "Under",
        np.array(
            [
                (-2.99, 0, 0.285),
                (-3.47, 0, 0.285),
                (-3.44, 0.33, 0.285),
                (-3.33, 0.55, 0.285),
                (-3.10, 0.70, 0.285),
                (-2.99, 0.72, 0.285),
            ]
        ),
        [(0, 1, 2), (0, 2, 3), (0, 3, 4), (0, 4, 5)],
        mirror=True,
    )
    for x0, x1, y1, z in ((-0.38, -2.23, 0.72, 0.215), (0.38, -0.38, 0.445, 0.225), (-2.23, -2.99, 0.470, 0.235)):
        K.add(
            "Under", np.array([(x0, 0, z), (x0, y1, z), (x1, y1, z), (x1, 0, z)]), [(0, 2, 1), (0, 3, 2)], mirror=True
        )


if __name__ == "__main__":
    PT = pickle.load(open("parts.pkl", "rb"))
    K = Kit()
    build(K, PT)
    print(K.count(), sum(K.count().values()))
    pickle.dump(K, open("k_shell.pkl", "wb"))
