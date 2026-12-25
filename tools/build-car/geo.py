# mesh tools: signed distance to 2D outlines, exact cuts, simplification with kept borders, walls, sweeps
import heapq, numpy as np, numba as nb


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


# ---------- 2D
@nb.njit(parallel=True, fastmath=True, cache=True)
def _sdf(px, py, ax, ay, closed):
    n = len(ax)
    m = n if closed else n - 1
    out = np.empty(len(px))
    for q in nb.prange(len(px)):
        x = px[q]
        y = py[q]
        best = 1e18
        ins = False
        for i in range(m):
            j = (i + 1) % n
            dx = ax[j] - ax[i]
            dy = ay[j] - ay[i]
            l = dx * dx + dy * dy
            t = ((x - ax[i]) * dx + (y - ay[i]) * dy) / l if l > 0 else 0.0
            t = min(max(t, 0.0), 1.0)
            ex = x - ax[i] - t * dx
            ey = y - ay[i] - t * dy
            d = ex * ex + ey * ey
            if d < best:
                best = d
            if closed and ((ay[i] > y) != (ay[j] > y)) and x < dx * (y - ay[i]) / dy + ax[i]:
                ins = not ins
        best = np.sqrt(best)
        out[q] = -best if ins else best
    return out


def sdf(p, poly, closed=True):
    p = np.asarray(p, float)
    poly = np.asarray(poly, float)
    return _sdf(p[:, 0].copy(), p[:, 1].copy(), poly[:, 0].copy(), poly[:, 1].copy(), closed)


def resample(p, n=None, step=None, closed=False):
    p = np.asarray(p, float)
    q = np.concatenate([p, p[:1]]) if closed else p
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]
    if n is None:
        n = max(int(round(s[-1] / step)), 2) + (0 if closed else 1)
    t = np.linspace(0, s[-1], n + 1)[:-1] if closed else np.linspace(0, s[-1], n)
    return np.stack([np.interp(t, s, q[:, k]) for k in range(q.shape[1])], 1)


def smooth(p, it=3, closed=False):
    p = np.asarray(p, float).copy()
    for _ in range(it):
        q = p.copy()
        if closed:
            q = 0.25 * np.roll(p, 1, 0) + 0.5 * p + 0.25 * np.roll(p, -1, 0)
        else:
            q[1:-1] = 0.25 * p[:-2] + 0.5 * p[1:-1] + 0.25 * p[2:]
        p = q
    return p


def rounded(poly, r, seg=5):
    "polygon with rounded corners; r = one radius or one per corner"
    P = np.asarray(poly, float)
    n = len(P)
    r = np.broadcast_to(r, (n,))
    out = []
    for i in range(n):
        a, b, c = P[i - 1], P[i], P[(i + 1) % n]
        u = unit(a - b)
        v = unit(c - b)
        co = np.clip(u @ v, -1, 1)
        th = np.arccos(co)
        if r[i] <= 1e-6 or th > 3.1:
            out.append(b[None])
            continue
        t = min(r[i] / np.tan(th / 2), 0.49 * np.linalg.norm(a - b), 0.49 * np.linalg.norm(c - b))
        rr = t * np.tan(th / 2)
        m = b + unit(u + v) * (rr / np.sin(th / 2))
        p0 = b + u * t
        p1 = b + v * t
        a0 = np.arctan2(*(p0 - m)[::-1])
        a1 = np.arctan2(*(p1 - m)[::-1])
        d = (a1 - a0 + np.pi) % (2 * np.pi) - np.pi
        k = np.linspace(0, 1, seg + 1)
        out.append(m + rr * np.stack([np.cos(a0 + d * k), np.sin(a0 + d * k)], 1))
    return np.concatenate(out)


# ---------- cutting
def compact(V, T, *A):
    u, inv = np.unique(T, return_inverse=True)
    return (V[u], inv.reshape(T.shape), *[a[u] for a in A])


def split(V, T, g, lock=None, snap=0.22, proj=None, vals=None):
    """cuts all triangles along g=0; g: function of (n,3) points. lock: vertices that may not move. returns V,T,lock (cut vertices are locked)"""
    V = V.copy()
    n = len(V)
    lock = np.zeros(n, bool) if lock is None else lock.copy()
    d = g(V)
    E = np.sort(np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]]), 1)
    key = E[:, 0] * n + E[:, 1]
    uk, ui = np.unique(key, return_index=True)
    E = E[ui]
    if snap > 0:  # move vertices that nearly touch the line onto it
        cr = (d[E[:, 0]] < 0) != (d[E[:, 1]] < 0)
        C = E[cr]
        t = d[C[:, 0]] / (d[C[:, 0]] - d[C[:, 1]])
        cand = np.full(n, 9.0)
        np.minimum.at(cand, C[:, 0], t)
        np.minimum.at(cand, C[:, 1], 1 - t)
        mv = np.where((cand < snap) & ~lock)[0]
        if len(mv):
            h = 2e-4
            G = np.stack([(g(V[mv] + np.eye(3)[a] * h) - g(V[mv] - np.eye(3)[a] * h)) / (2 * h) for a in range(3)], 1)
            P = V[mv].copy()
            nn = None
            for _ in range(3):
                dd = g(P)
                P = P - G * (dd / np.maximum((G * G).sum(1), 1e-6))[:, None]
                if proj is not None:
                    P = proj(P)
            ok = np.abs(g(P)) < 2e-4
            ok &= np.linalg.norm(P - V[mv], axis=1) < 0.02
            V[mv[ok]] = P[ok]
            d[mv[ok]] = 0
            lock[mv[ok]] = True
    d = np.where(np.abs(d) < 1e-6, 0, d)
    s = np.sign(d).astype(int)
    cr = s[E[:, 0]] * s[E[:, 1]] < 0
    C = E[cr]
    a, b = V[C[:, 0]].copy(), V[C[:, 1]].copy()
    fa = d[C[:, 0]].copy()
    fb = d[C[:, 1]].copy()
    for _ in range(4):  # secant on the edge
        t = np.clip(fa / (fa - fb), 0.02, 0.98)
        P = a + (b - a) * t[:, None]
        fp = g(P)
        L = (fp < 0) == (fa < 0)
        a = np.where(L[:, None], P, a)
        fa = np.where(L, fp, fa)
        b = np.where(L[:, None], b, P)
        fb = np.where(L, fb, fp)
    if len(C):
        P = a + (b - a) * np.clip(fa / np.where(fa == fb, 1, fa - fb), 0, 1)[:, None]
        if proj is not None:
            P = proj(P)
    else:
        P = np.zeros((0, 3))
    mid = dict(zip((C[:, 0] * n + C[:, 1]).tolist(), range(n, n + len(C))))
    V = np.concatenate([V, P])
    lock = np.concatenate([lock, np.ones(len(P), bool)])
    lock[:n] |= d == 0
    st = s[T]
    mix = (st.min(1) < 0) & (st.max(1) > 0)
    keep = T[~mix]
    out = []
    m = lambda i, j: mid[min(i, j) * n + max(i, j)]
    for t, q in zip(T[mix].tolist(), st[mix].tolist()):
        if 0 in q:
            k = q.index(0)
            i, j, l = t[k], t[(k + 1) % 3], t[(k + 2) % 3]
            p = m(j, l)
            out += [(i, j, p), (i, p, l)]
        else:
            k = [x for x in range(3) if q[x] != q[(x + 1) % 3] and q[x] != q[(x + 2) % 3]][0]
            i, j, l = t[k], t[(k + 1) % 3], t[(k + 2) % 3]
            p, r = m(i, j), m(i, l)
            out.append((i, p, r))
            if np.linalg.norm(V[p] - V[l]) < np.linalg.norm(V[j] - V[r]):
                out += [(p, j, l), (p, l, r)]
            else:
                out += [(p, j, r), (j, l, r)]
    return V, np.concatenate([keep, np.array(out, int).reshape(-1, 3)]), lock


def side(V, T, g):  # which triangles lie at g<0
    return g(V[T].mean(1)) < 0


def tidy(V, T, eps=1e-7):
    "drops triangles without area and welds identical points"
    k = np.round(V / 1e-6).astype(np.int64)
    _, i, inv = np.unique(k, axis=0, return_index=True, return_inverse=True)
    V = V[i]
    T = inv.reshape(-1)[T]
    ok = (T[:, 0] != T[:, 1]) & (T[:, 1] != T[:, 2]) & (T[:, 2] != T[:, 0])
    T = T[ok]
    u, j = np.unique(T, return_inverse=True)
    return V[u], j.reshape(T.shape)


def loops(T):
    "border loops/lines as lists of vertex numbers (in triangle direction)"
    E = np.concatenate([T[:, [0, 1]], T[:, [1, 2]], T[:, [2, 0]]])
    n = int(T.max()) + 1
    k = E[:, 0] * n + E[:, 1]
    r = E[:, 1] * n + E[:, 0]
    B = E[~np.isin(k, r)]
    nx = {}
    for a, b in B.tolist():
        nx.setdefault(a, []).append(b)
    out = []
    indeg = {}
    for a, b in B.tolist():
        indeg[b] = indeg.get(b, 0) + 1
    while nx:
        st = next((a for a in nx if indeg.get(a, 0) == 0), next(iter(nx)))
        L = [st]
        a = st
        while a in nx:
            b = nx[a].pop()
            if not nx[a]:
                del nx[a]
            L.append(b)
            a = b
            if a == st:
                break
        out.append(L)
    return out


# ---------- simplification: quadric error with border planes, normal check, error limit
@nb.njit(cache=True)
def _solve3(A, b):
    d = (
        A[0, 0] * (A[1, 1] * A[2, 2] - A[1, 2] * A[2, 1])
        - A[0, 1] * (A[1, 0] * A[2, 2] - A[1, 2] * A[2, 0])
        + A[0, 2] * (A[1, 0] * A[2, 1] - A[1, 1] * A[2, 0])
    )
    x = np.zeros(3)
    if abs(d) < 1e-14:
        return False, x
    x[0] = (
        b[0] * (A[1, 1] * A[2, 2] - A[1, 2] * A[2, 1])
        - A[0, 1] * (b[1] * A[2, 2] - A[1, 2] * b[2])
        + A[0, 2] * (b[1] * A[2, 1] - A[1, 1] * b[2])
    ) / d
    x[1] = (
        A[0, 0] * (b[1] * A[2, 2] - A[1, 2] * b[2])
        - b[0] * (A[1, 0] * A[2, 2] - A[1, 2] * A[2, 0])
        + A[0, 2] * (A[1, 0] * b[2] - b[1] * A[2, 0])
    ) / d
    x[2] = (
        A[0, 0] * (A[1, 1] * b[2] - b[1] * A[2, 1])
        - A[0, 1] * (A[1, 0] * b[2] - b[1] * A[2, 0])
        + b[0] * (A[1, 0] * A[2, 1] - A[1, 1] * A[2, 0])
    ) / d
    return True, x


@nb.njit(cache=True)
def _cost(Q, wt, V, a, b):
    # Q: 10 numbers (xx xy xz yy yz zz x y z 1)
    q = Q[a] + Q[b]
    w = wt[a] + wt[b]
    A = np.array([[q[0], q[1], q[2]], [q[1], q[3], q[4]], [q[2], q[4], q[5]]])
    r = np.array([-q[6], -q[7], -q[8]])
    m = 0.5 * (V[a] + V[b])
    L = V[a] - V[b]
    ll = (L * L).sum()
    e = 1e-3 * w
    A[0, 0] += e
    A[1, 1] += e
    A[2, 2] += e
    r += e * m
    ok, x = _solve3(A, r)
    if not ok or ((x - m) ** 2).sum() > 1.0 * ll:
        x = m
    c = (
        x[0] * x[0] * q[0]
        + 2 * x[0] * x[1] * q[1]
        + 2 * x[0] * x[2] * q[2]
        + x[1] * x[1] * q[3]
        + 2 * x[1] * x[2] * q[4]
        + x[2] * x[2] * q[5]
        + 2 * (x[0] * q[6] + x[1] * q[7] + x[2] * q[8])
        + q[9]
    )
    return max(c, 0.0) / max(w, 1e-20), x


@nb.njit(cache=True)
def _qem(V, N, T, B, eps, maxlen, cosn, target, wb):

    nv = len(V)
    nt = len(T)
    Q = np.zeros((nv, 10))
    wt = np.zeros(nv)
    K = 48
    adj = np.full((nv, K), -1, np.int64)
    cnt = np.zeros(nv, np.int64)
    alive = np.ones(nt, np.bool_)
    stamp = np.zeros(nv, np.int64)
    vb = np.zeros(nv, np.bool_)
    for t in range(nt):
        a, b, c = T[t]
        n = np.cross(V[b] - V[a], V[c] - V[a])
        l = np.sqrt((n * n).sum())
        for q in range(3):
            v = T[t, q]
            if cnt[v] < K:
                adj[v, cnt[v]] = t
                cnt[v] += 1
        if l < 1e-14:
            continue
        n = n / l
        d = -(n * V[a]).sum()
        w = l / 6
        p = (
            np.array(
                [
                    n[0] * n[0],
                    n[0] * n[1],
                    n[0] * n[2],
                    n[1] * n[1],
                    n[1] * n[2],
                    n[2] * n[2],
                    n[0] * d,
                    n[1] * d,
                    n[2] * d,
                    d * d,
                ]
            )
            * w
        )
        for q in range(3):
            Q[T[t, q]] += p
            wt[T[t, q]] += w
        for q in range(3):
            if B[t, q]:  # border edge: plane through the edge, at right angles to the triangle
                i = T[t, q]
                j = T[t, (q + 1) % 3]
                e = V[j] - V[i]
                m = np.cross(e, n)
                lm = np.sqrt((m * m).sum())
                if lm < 1e-14:
                    continue
                m = m / lm
                dd = -(m * V[i]).sum()
                ww = wb * (e * e).sum()
                pp = (
                    np.array(
                        [
                            m[0] * m[0],
                            m[0] * m[1],
                            m[0] * m[2],
                            m[1] * m[1],
                            m[1] * m[2],
                            m[2] * m[2],
                            m[0] * dd,
                            m[1] * dd,
                            m[2] * dd,
                            dd * dd,
                        ]
                    )
                    * ww
                )
                Q[i] += pp
                Q[j] += pp
                vb[i] = True
                vb[j] = True
    H = [(0.0, 0, 0, 0, 0)]
    H.pop()
    for t in range(nt):
        for q in range(3):
            i = T[t, q]
            j = T[t, (q + 1) % 3]
            if i < j or B[t, q]:
                c, _ = _cost(Q, wt, V, i, j)
                heapq.heappush(H, (c, i, j, 0, 0))
    left = nt
    mark = np.full(nv, -1, np.int64)
    while H and left > target:
        c, a, b, sa, sb = heapq.heappop(H)
        if stamp[a] != sa or stamp[b] != sb:
            continue
        if c > eps * eps:
            break
        # shared triangles / neighbours
        sh = 0
        be = False
        for k in range(cnt[a]):
            t = adj[a, k]
            for q in range(3):
                if T[t, q] == b:
                    sh += 1
                    for r in range(3):
                        if B[t, r] and (
                            (T[t, r] == a and T[t, (r + 1) % 3] == b) or (T[t, r] == b and T[t, (r + 1) % 3] == a)
                        ):
                            be = True
        if sh == 0 or sh > 2:
            continue
        if vb[a] and vb[b] and not be:
            continue
        if cnt[a] + cnt[b] - 2 * sh > K - 1:
            continue
        # link condition
        com = 0
        for k in range(cnt[a]):
            for q in range(3):
                mark[T[adj[a, k], q]] = a
        for k in range(cnt[b]):
            for q in range(3):
                v = T[adj[b, k], q]
                if v != a and v != b and mark[v] == a:
                    com += 1
                    mark[v] = -1
        for k in range(cnt[a]):
            for q in range(3):
                mark[T[adj[a, k], q]] = -1
        if com != sh:
            continue
        _, x = _cost(Q, wt, V, a, b)
        nm = N[a] * wt[a] + N[b] * wt[b]
        nm = nm / max(np.sqrt((nm * nm).sum()), 1e-12)
        bad = False
        if (N[a] * N[b]).sum() < cosn:
            continue
        for u, o in ((a, b), (b, a)):
            for k in range(cnt[u]):
                t = adj[u, k]
                i, j, l = T[t]
                if i == o or j == o or l == o:
                    continue
                P = np.empty((3, 3))
                O = np.empty((3, 3))
                for q in range(3):
                    O[q] = V[T[t, q]]
                    P[q] = x if T[t, q] == u else V[T[t, q]]
                n0 = np.cross(O[1] - O[0], O[2] - O[0])
                n1 = np.cross(P[1] - P[0], P[2] - P[0])
                l0 = np.sqrt((n0 * n0).sum())
                l1 = np.sqrt((n1 * n1).sum())
                if l1 < 1e-13:
                    bad = True
                    break
                if l0 > 1e-13 and (n0 * n1).sum() < 0.6 * l0 * l1:
                    bad = True
                    break
                m = 0.0
                for q in range(3):
                    e = ((P[q] - P[(q + 1) % 3]) ** 2).sum()
                    m = max(m, e)
                    w = T[t, q]
                    if w != u and (N[w] * nm).sum() < cosn:
                        bad = True
                if bad or m > maxlen * maxlen:
                    bad = True
                    break
                if l1 / m < 0.03 and l1 / m < 0.7 * l0 / max(
                    ((O[0] - O[1]) ** 2).sum(), max(((O[1] - O[2]) ** 2).sum(), ((O[2] - O[0]) ** 2).sum())
                ):
                    bad = True
                    break
            if bad:
                break
        if bad:
            continue
        V[a] = x
        N[a] = nm
        Q[a] += Q[b]
        wt[a] += wt[b]
        stamp[a] += 1
        stamp[b] = -1
        vb[a] = vb[a] or vb[b]
        nk = 0
        tmp = np.full(K, -1, np.int64)
        for k in range(cnt[a]):
            t = adj[a, k]
            if T[t, 0] == b or T[t, 1] == b or T[t, 2] == b:
                alive[t] = False
                left -= 1
                # hand the border flag on, take the triangle out of its third corner's list
                for q in range(3):
                    v = T[t, q]
                    if v != a and v != b:
                        z = 0
                        for r in range(cnt[v]):
                            if adj[v, r] != t:
                                adj[v, z] = adj[v, r]
                                z += 1
                        cnt[v] = z
                # border edges a-v or b-v of the removed triangle move to its neighbour across the other edge
                for q in range(3):
                    if B[t, q]:
                        i = T[t, q]
                        j = T[t, (q + 1) % 3]
                        if (i == a and j == b) or (i == b and j == a):
                            continue
                        v = j if (i == a or i == b) else i
                        o = b if (i == a or j == a) else a
                        for r in range(cnt[v]):
                            s = adj[v, r]
                            for y in range(3):
                                p1 = T[s, y]
                                p2 = T[s, (y + 1) % 3]
                                if alive[s] and ((p1 == o and p2 == v) or (p1 == v and p2 == o)):
                                    B[s, y] = True
            else:
                tmp[nk] = t
                nk += 1
        for k in range(cnt[b]):
            t = adj[b, k]
            if alive[t]:
                for q in range(3):
                    if T[t, q] == b:
                        T[t, q] = a
                tmp[nk] = t
                nk += 1
        for k in range(K):
            adj[a, k] = tmp[k]
        cnt[a] = nk
        cnt[b] = 0
        for k in range(nk):
            for q in range(3):
                v = T[adj[a, k], q]
                if v != a and mark[v] != a:
                    mark[v] = a
                    c, _ = _cost(Q, wt, V, a, v)
                    heapq.heappush(H, (c, a, v, stamp[a], stamp[v]))
        for k in range(nk):
            for q in range(3):
                mark[T[adj[a, k], q]] = -1
    return V, N, T[alive]


def simplify(V, T, N, eps=0.0004, maxlen=0.16, angle=22.0, target=0, wb=30.0):
    n = len(V)
    E = np.stack([T, np.roll(T, -1, 1)], -1)
    k = np.minimum(E[..., 0], E[..., 1]) * n + np.maximum(E[..., 0], E[..., 1])
    u, inv, c = np.unique(k, return_inverse=True, return_counts=True)
    B = c[inv.reshape(k.shape)] == 1
    V2, N2, T2 = _qem(
        V.astype(float).copy(),
        N.astype(float).copy(),
        T.astype(np.int64).copy(),
        B.copy(),
        eps,
        maxlen,
        np.cos(np.radians(angle)),
        target,
        wb,
    )
    return compact(V2, T2, N2)
