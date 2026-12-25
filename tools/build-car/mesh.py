# meshing of implicit surfaces, projection onto them, and a small depth renderer
import numpy as np, numba as nb
from skimage.measure import marching_cubes


def grad(F, P, h=4e-4):
    g = np.empty_like(P)
    for a in range(3):
        d = np.zeros(3)
        d[a] = h
        g[:, a] = (F(P + d) - F(P - d)) / (2 * h)
    return g


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def normals(F, P):
    return unit(grad(F, P))


def project_on(F, P, it=3):
    P = P.copy()
    for _ in range(it):
        g = grad(F, P)
        P -= g * (F(P) / np.maximum((g * g).sum(1), 1e-9))[:, None]
    return P


def iso(F, lo, hi, h, it=3, level=0.0):
    n = [int(np.ceil((b - a) / h)) + 1 for a, b in zip(lo, hi)]
    ax = [a + h * np.arange(k) for a, k in zip(lo, n)]
    A = np.empty(n, np.float32)
    for i0 in range(0, n[0], 40):
        X, Y, Z = np.meshgrid(ax[0][i0 : i0 + 40], ax[1], ax[2], indexing="ij")
        A[i0 : i0 + 40] = F(np.stack([X, Y, Z], -1).reshape(-1, 3)).reshape(X.shape)
    V, T, _, _ = marching_cubes(A, level)
    V = V * h + np.array(lo)
    V = project_on((lambda P: F(P) - level) if level else F, V, it)
    # triangles must face outwards (along the gradient)
    c = V[T].mean(1)
    nn = np.cross(V[T[:, 1]] - V[T[:, 0]], V[T[:, 2]] - V[T[:, 0]])
    g = grad(F, c[:2000])
    if ((nn[:2000] * g).sum(1) < 0).mean() > 0.5:
        T = T[:, ::-1]
    return V, T.astype(np.int64)


@nb.njit(cache=True)
def _raster(uv, z, T, W, H):
    zb = np.full((H, W), 1e9)
    ib = np.full((H, W), -1, np.int64)
    ba = np.zeros((H, W, 3))
    for t in range(len(T)):
        a, b, c = T[t]
        if z[a] <= 0.05 or z[b] <= 0.05 or z[c] <= 0.05:
            continue
        x0, y0 = uv[a]
        x1, y1 = uv[b]
        x2, y2 = uv[c]
        ar = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
        if abs(ar) < 1e-12:
            continue
        xa = max(int(np.floor(min(x0, x1, x2) - 0.5)), 0)
        xb = min(int(np.ceil(max(x0, x1, x2) + 0.5)), W - 1)
        ya = max(int(np.floor(min(y0, y1, y2) - 0.5)), 0)
        yb = min(int(np.ceil(max(y0, y1, y2) + 0.5)), H - 1)
        for y in range(ya, yb + 1):
            for x in range(xa, xb + 1):
                w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / ar
                w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / ar
                w2 = 1 - w0 - w1
                if w0 >= -1e-9 and w1 >= -1e-9 and w2 >= -1e-9:
                    zz = 1 / (w0 / z[a] + w1 / z[b] + w2 / z[c])
                    if zz < zb[y, x]:
                        zb[y, x] = zz
                        ib[y, x] = t
                        ba[y, x, 0] = w0 * zz / z[a]
                        ba[y, x, 1] = w1 * zz / z[b]
                        ba[y, x, 2] = w2 * zz / z[c]
    return zb, ib, ba


def raster(uv, z, T, W, H):
    return _raster(uv.astype(np.float64), z.astype(np.float64), T.astype(np.int64), W, H)


def look(eye, at, fov, W, H, up=(0, 0, 1)):
    eye = np.array(eye, float)
    f = unit(np.array(at, float) - eye)
    r = unit(np.cross(f, up))
    d = np.cross(f, r)
    fl = 0.5 * H / np.tan(np.radians(fov) / 2)

    def pr(P):
        q = (P - eye) @ np.stack([r, d, f], 1)
        return np.stack([W / 2 + fl * q[:, 0] / q[:, 2], H / 2 + fl * q[:, 1] / q[:, 2]], 1), q[:, 2]

    pr.eye = eye
    return pr


def shade(pr, V, T, N, W, H, col=None, eye=None, ss=2, bg=(0.93, 0.94, 0.95), env="studio", curv=None):
    "quick studio picture: stripes in the reflection show every dent"
    uv, z = pr(V)
    zb, ib, ba = raster(uv * ss + (ss - 1) / 2, z, T, W * ss, H * ss)
    m = ib >= 0
    t = T[ib[m]]
    b = ba[m]
    P = (V[t] * b[..., None]).sum(1)
    n = unit((N[t] * b[..., None]).sum(1))
    e = unit(P - eye)
    s = (n * e).sum(1)
    n = np.where(s[:, None] > 0, -n, n)
    s = -np.abs(s)
    r = e - 2 * (e * n).sum(1)[:, None] * n
    base = np.array([0.10, 0.32, 0.36]) if col is None else None
    c = np.tile(base, (len(n), 1)) if col is None else (col[ib[m]] if len(col) == len(T) else col)
    if env == "zebra":
        q = (np.sin(18 * np.arctan2(r[:, 2], np.hypot(r[:, 0], r[:, 1]))) > 0) * 0.9 + 0.05
        I = np.repeat(q[:, None], 3, 1)
    else:
        up = r[:, 2]
        q = np.clip((up + 0.04) / 0.10, 0, 1)
        q = q * q * (3 - 2 * q)
        sky = (0.42 + 0.55 * np.clip(up, 0, 1) ** 0.7) * q + (0.26 - 0.10 * np.clip(-up, 0, 1)) * (1 - q)
        box = np.exp(-(((up - 0.78) / 0.10) ** 4)) * 0.9 + np.exp(-(((up - 0.12) / 0.05) ** 2)) * 0.25
        F0 = 0.05 + 0.95 * (1 - np.clip(-s, 0, 1)) ** 5
        L = unit(np.array([0.35, 0.55, 0.75]))
        dif = 0.62 + 0.45 * np.clip(n @ L, 0, 1) + 0.16 * n[:, 2]
        I = c * dif[:, None] * 1.0 + ((sky + box) * (0.10 + 0.9 * F0))[:, None] * 0.75
    im = np.tile(np.array(bg, float), (H * ss, W * ss, 1))
    im[m] = I
    im = np.clip(im, 0, 1)
    im = im.reshape(H, ss, W, ss, 3).mean((1, 3))
    return (255 * im ** (1 / 1.6)).astype(np.uint8) if env != "zebra" else (255 * im).astype(np.uint8)
