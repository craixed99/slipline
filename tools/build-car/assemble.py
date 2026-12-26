# joins all parts, unwraps and bakes the paint texture, writes the game model
import sys, time, os

ARG = sys.argv[1:]
sys.argv = sys.argv[:1]
from rear import *
import shell as SHL, textures as X, xatlas
from glb import Glb
from PIL import Image

FAST = "fast" in ARG
ARG = [a for a in ARG if a != "fast"]
ID = ARG[0] if ARG else "osprey-95"
OUT = ARG[1] if len(ARG) > 1 else ID + ".glb"
TEX = int(ARG[2]) if len(ARG) > 2 else 2048
WB = 2.617
CGF = float(os.environ.get("CGF", 0.46)) * WB  # front axle to centre of mass
ZW = 0.3160
TF, TR = 0.7370, 0.7310
LOWF, LOWR = 0.042, 0.030  # wheel centre height, half tracks, lowering front/rear


def pose(P):
    P = P.copy()
    P[:, 2] -= LOWF + (LOWF - LOWR) / WB * P[:, 0]
    return P


def to_gl(P):
    return P[:, [1, 2, 0]]


t0 = time.time()
PT = pickle.load(open("parts.pkl", "rb"))
parts = []
K = Kit()
for f in ("k_shell", "k_front", "k_rear", "k_side", "k_in"):
    for m, L_ in pickle.load(open(f + ".pkl", "rb")).P.items():
        K.P.setdefault(m, []).extend(L_)
WH = pickle.load(open("k_wheel.pkl", "rb"))
# ---- unwrap the paint: panels first (they own the edge strips), then the small painted parts
P = K.P["Paint"]
np_ = len(SHL.PANELS)
res = TEX
at = None


def unwrap(tpu):
    a = xatlas.Atlas()
    for V, T, N, uv, m in P:
        a.add_mesh(V.astype(np.float32), T.astype(np.uint32), N.astype(np.float32))
    c = xatlas.ChartOptions()
    c.max_cost = 5.0
    c.normal_deviation_weight = 1.4
    c.roundness_weight = 0.01
    c.straightness_weight = 2.0
    c.max_iterations = 2
    p = xatlas.PackOptions()
    p.resolution = res
    p.padding = max(2, int(res / 512))
    p.texels_per_unit = tpu
    p.bilinear = True
    p.blockAlign = False
    p.create_image = False
    a.generate(c, p)
    return a


tpu = 330 * res / 2048 * 2
while True:
    a = unwrap(tpu)
    if a.atlas_count == 1 and a.width <= res and a.height <= res:
        break
    tpu *= 0.94
print(
    "unwrap: %d charts, %.0f px per metre, %dx%d, used %.0f %%, %.1fs"
    % (
        a.chart_count,
        tpu,
        a.width,
        a.height,
        100 * a.utilization if np.isscalar(a.utilization) else 0,
        time.time() - t0,
    )
)
sc = np.array([a.width / res, a.height / res])
newP = []
edge = []
for i, (V, T, N, uv, mir) in enumerate(P):
    vm, ix, u = a[i]
    vm = np.asarray(vm).astype(int)
    ix = np.asarray(ix).astype(np.int64).reshape(-1, 3)
    u = np.asarray(u) * sc
    newP.append((V[vm], ix, N[vm], u, mir))
    if i < np_:
        G, T2, M_, R = SHL.rounds(PT[SHL.PANELS[i]])
        m = len(R)
        ua = u[ix[R[:, 0], R[:, 1]]]
        ub = u[ix[R[:, 0], (R[:, 1] + 1) % 3]]
        edge.append((G, T2, M_, np.concatenate([ua, ub, ub, ua]), mir))
# ---- soft shading: light from all directions, measured with depth pictures of the whole car
occ = []


def addocc(V, T):
    occ.append((V, T))


for m, (V, T, N, uv) in K.merged().items():
    if m not in ("Glass", "LampGlass"):
        addocc(pose(V), T)
for w, (x, y) in dict(F=(0, TF), R=(-WB, TR)).items():
    for k in ("spin", "disc" + w, "cal" + w):
        for m, (V, T, N, uv) in WH[k].merged().items():
            for s in (1, -1):
                addocc(V * [1, s, 1] + [x, s * y, ZW], T)
n = 0
OV = []
OT = []
for V, T in occ:
    OV.append(V)
    OT.append(T + n)
    n += len(V)
OV = np.concatenate(OV)
OT = np.concatenate(OT)
print("occluders", len(OT))


@nb.njit(parallel=True, fastmath=True, cache=True)
def _lookup(zb, px, py, pz, ndl, rad, num, den, bias):
    H_, W_ = zb.shape
    for q in nb.prange(len(px)):
        if ndl[q] <= 0:
            continue
        den[q] += ndl[q] * rad
        x = px[q]
        y = py[q]
        ix = int(np.floor(x))
        iy = int(np.floor(y))
        if ix < 1 or iy < 1 or ix >= W_ - 2 or iy >= H_ - 2:
            num[q] += ndl[q] * rad
            continue
        fx = x - ix
        fy = y - iy
        v = 0.0
        for dy in (0, 1):
            for dx in (0, 1):
                v += (
                    ((1 - fx) if dx == 0 else fx)
                    * ((1 - fy) if dy == 0 else fy)
                    * (1.0 if zb[iy + dy, ix + dx] > pz[q] - bias else 0.0)
                )
        num[q] += ndl[q] * rad * v


def ambient(Q, N, nd=160, size=1150):
    num = np.zeros(len(Q))
    den = np.zeros(len(Q))
    g = (1 + 5**0.5) / 2
    c0 = np.array([-1.36, 0, 0.6])
    S = size / 5.0
    for i in range(nd):
        z = 1 - 2 * (i + 0.5) / nd
        a = 2 * np.pi * i / g
        d = np.array([np.sqrt(1 - z * z) * np.cos(a), np.sqrt(1 - z * z) * np.sin(a), z])
        rad = 1.0 if z > 0 else 0.30  # sky above, light from the ground below
        u = unit(np.cross(d, [0, 0, 1.0]) if abs(z) < 0.95 else np.cross(d, [1.0, 0, 0]))
        v = np.cross(d, u)
        H_ = int(size * 0.72)
        pr = lambda A: (np.stack([(A - c0) @ u * S + size / 2, (A - c0) @ v * S + H_ / 2], 1), 10 - (A - c0) @ d)
        uv, zz = pr(OV)
        zb, _, _ = M._raster(uv, zz, OT, size, H_)
        uq, zq = pr(Q)
        _lookup(zb, uq[:, 0], uq[:, 1], zq, (N @ d), rad, num, den, 0.0065)
    return num / np.maximum(den, 1e-9)


# ---- paint every pixel
UV = []
TT = []
PV = []
PN = []
n = 0
for V, T, N, u, m in newP:
    UV.append(u)
    TT.append(T + n)
    PV.append(V)
    PN.append(N)
    n += len(V)
UV = np.concatenate(UV)
TT = np.concatenate(TT)
PV = np.concatenate(PV)
PN = np.concatenate(PN)
_, ib, ba = M._raster(UV * res - 0.5, np.ones(len(UV)), TT, res, res)
mk = ib >= 0
tr = TT[ib[mk]]
b = ba[mk]
Q = (PV[tr] * b[..., None]).sum(1)
NQ = unit((PN[tr] * b[..., None]).sum(1))
print("pixels used %.0f %%  %.1fs" % (100 * mk.mean(), time.time() - t0))
step = 2
sel = np.zeros_like(mk)
sel[::step, ::step] = True
sub = sel[mk]
ao_s = ambient(pose(Q[sub]), NQ[sub], 64 if FAST else 160)
print("soft shading %.1fs" % (time.time() - t0))
from scipy import ndimage as nd

A = np.zeros((res // step, res // step))
Wt = np.zeros_like(A)
m2 = mk[::step, ::step]
A[m2] = ao_s
Wt[m2] = 1
bl = lambda X_, s: nd.gaussian_filter(X_, s)
Ab = bl(A, 1.6 * res / 2048) / np.maximum(bl(Wt, 1.6 * res / 2048), 1e-6)
A = np.where(m2, Ab, 0)
i0 = nd.distance_transform_edt(~m2, return_distances=False, return_indices=True)
A = A[tuple(i0)]
ao = nd.zoom(A, step, order=1)[mk]


@nb.njit(parallel=True, fastmath=True, cache=True)
def _dist(Q, A, B):
    out = np.empty(len(Q))
    for q in nb.prange(len(Q)):
        best = 1e9
        x, y, z = Q[q, 0], Q[q, 1], Q[q, 2]
        for i in range(len(A)):
            ax, ay, az = A[i, 0], A[i, 1], A[i, 2]
            dx, dy, dz = B[i, 0] - ax, B[i, 1] - ay, B[i, 2] - az
            l = dx * dx + dy * dy + dz * dz
            t = ((x - ax) * dx + (y - ay) * dy + (z - az) * dz) / l if l > 0 else 0.0
            t = min(max(t, 0.0), 1.0)
            e = (ax + t * dx - x) ** 2 + (ay + t * dy - y) ** 2 + (az + t * dz - z) ** 2
            if e < best:
                best = e
        out[q] = np.sqrt(best)
    return out


def seg(lines):
    return np.concatenate([l[:-1] for l in lines]), np.concatenate([l[1:] for l in lines])


Qa = Q * [1, 0, 1] + np.abs(Q) * [0, 1, 0]
onpanel = np.zeros(mk.sum(), bool)
cnt = np.cumsum([0] + [len(p[1]) for p in newP])
tid = ib[mk]
onbody = tid < cnt[1]


def onsurf(l):
    l = smooth(resample(l, 90), 2)
    return M.project_on(body, l * [1, 1, 1], 3)


yl = lambda y, z: np.stack([xb(U, y, z), y, z], 1)
bg = L["bootgap"]
bg = bg[bg[:, 1] >= -0.02]
bg = np.concatenate(
    [[[rsC[1][0] + 0.004, rsC[1][1] - 0.004, bg[0, 2] + 0.004]], bg[bg[:, 0] < rsC[1][0] - 0.06]]
)  # starts at the corner of the rear screen
gaps = [onsurf(L["gapA"]), onsurf(L["gapB"]), onsurf(L["gapC"]), onsurf(L["bonnetgap"]), onsurf(bg)]
d = _dist(Qa, *seg(gaps))
px = 1 / tpu
line = np.clip(0.5 - (d - 0.0017) / (1.3 * px), 0, 1) * onbody
halo = np.exp(-((d / 0.0075) ** 2)) * onbody
yy = np.linspace(0, 0.530, 40)
cr = [
    yl(yy, 0.8895 - 0.0 * yy),
]
yy2 = np.linspace(0, 0.478, 40)
cr.append(yl(yy2, 0.6845 + 0 * yy2))
keep = (np.abs(Q[:, 1]) > 0.322) | (Q[:, 2] < 0.70)
dc = _dist(Qa, *seg(cr))
crease_ = np.clip(0.5 - (dc - 0.0010) / (1.5 * px), 0, 1) * onbody * keep * (Q[:, 0] < -3.3)
# seam under the tail lamp, bowls under the door handles
sm = [yl(np.full(12, 0.700), np.linspace(0.682, 0.628, 12))]
ds = _dist(Qa, *seg(sm))
seam = np.clip(0.5 - (ds - 0.0009) / (1.4 * px), 0, 1) * onbody * (Q[:, 0] < -3)
bowl = np.zeros(len(Q))
rimb = np.zeros(len(Q))
for x0, z0 in ((-1.392, 0.8045), (-2.262, 0.8305)):
    u = (Q[:, 0] - x0) / 0.050
    w = (Q[:, 2] - z0) / 0.0265
    r = (np.abs(u) ** 2.6 + np.abs(np.minimum(w, 0.4)) ** 2.6) ** (1 / 2.6)
    ins = np.clip((1 - r) / 0.10, 0, 1) * onbody * (np.abs(Q[:, 1]) > 0.7) * (w < 1.1)
    bowl = np.maximum(bowl, ins * (0.30 + 0.42 * np.clip(w + 0.45, 0, 1)))
    rimb = np.maximum(rimb, np.exp(-(((r - 1.02) / 0.055) ** 2)) * (w < -0.15) * onbody * (np.abs(Q[:, 1]) > 0.7))
shade = 0.955 * (1 - 0.88 * (1 - np.clip(ao, 0, 1) ** 1.05))
shade = np.clip(shade, 0.05, 1)
shade *= (1 - 0.16 * halo) * (1 - 0.90 * line) * (1 - 0.42 * crease_) * (1 - 0.55 * seam) * (1 - bowl)
shade = np.clip(shade + 0.05 * rimb, 0, 1)
IM = np.zeros((res, res))
IM[mk] = shade
i0 = nd.distance_transform_edt(~mk, return_distances=False, return_indices=True)
IM = IM[tuple(i0)]
S8 = (X.srgb(IM) * 255 + 0.5).astype(np.uint8)
Image.fromarray(S8).save("paint.png")
print("paint texture %.1fs" % (time.time() - t0))
# ---- write the model
g = Glb()
mt = g.material
big = Image.fromarray(np.repeat(S8[..., None], 3, 2))
a_, e_ = X.tail(TS0, TS1, TZ0, TZ1, tailO)
mt("Paint", (0.0137, 0.147, 0.107), 0.55, 0.30, tex=g.texture(big))
mt("Glass", (0.010, 0.013, 0.016), 0.0, 0.03, alpha=0.72)
mt("LampGlass", (0.80, 0.86, 0.92), 0.0, 0.02, alpha=0.14)
mt("Trim", (0.0100, 0.0103, 0.0112), 0.0, 0.58)
mt("GlossBlack", (0.0022, 0.0022, 0.0026), 0.2, 0.10)
mt("Chrome", (0.69, 0.71, 0.745), 1.0, 0.10)
mt("Alu", (0.56, 0.575, 0.60), 1.0, 0.27)
mt("LampBody", (0.150, 0.156, 0.168), 0.80, 0.36)
mt("Projector", (0.055, 0.075, 0.110), 0.55, 0.04)
mt("LampGlow", (1, 1, 1), 0.0, 0.4, emit=(1, 0.95, 0.86), strength=2.2)
mt("Amber", (0.62, 0.16, 0.010), 0.0, 0.18, emit=(0.10, 0.022, 0.0))
mt("TailLight", (1, 1, 1), 0.0, 0.10, tex=g.texture(a_), emit=(1, 1, 1), etex=g.texture(e_), strength=0.7)
mt("Plate", (1, 1, 1), 0.0, 0.6, tex=g.texture(X.plate()))
mt("MirrorGlass", (0.62, 0.66, 0.70), 1.0, 0.03)
mt("Interior", (0.0200, 0.0200, 0.0215), 0.0, 0.78)
mt("Lining", (0.11, 0.108, 0.10), 0.0, 0.9)
mt("Under", (0.0026, 0.0026, 0.0028), 0.0, 0.92)
mt("Tire", (1, 1, 1), 0.0, 0.84, tex=g.texture(X.tyre(0.40)))
mt("Rim", (0.584, 0.604, 0.644), 1.0, 0.26)
mt("Disc", (0.205, 0.216, 0.235), 0.85, 0.42)
mt("Caliper", (0.50, 0.016, 0.012), 0.15, 0.32)
K2 = Kit()
for m, L_ in K.P.items():
    if m != "Paint":
        K2.P[m] = L_
K2.P["Paint"] = newP + edge
off = np.array([0, 0, CGF])
mg = K2.merged()
order = [m for m in g.mat if m in mg]
bodyparts = {m: (to_gl(pose(mg[m][0])) + off, mg[m][1], to_gl(mg[m][2]), mg[m][3]) for m in order}
root = g.node(ID)
g.node("Body", root, g.mesh("Body", bodyparts))


def wheel(kit, s):
    return {
        m: (
            to_gl(V * [1, s, 1]),
            T if s > 0 else T[:, ::-1],
            to_gl(N * [1, s, 1]),
            uv if uv is None or s > 0 else uv * [-1, 1],
        )
        for m, (V, T, N, uv) in sorted(kit.merged().items(), key=lambda q: list(g.mat).index(q[0]))
    }


def both(a, b):
    k = Kit()
    for q in (a, b):
        for m, l in q.P.items():
            k.P.setdefault(m, []).extend(l)
    return k


sp = {s: g.mesh("Wheel" + ("L" if s > 0 else "R"), wheel(WH["spin"], s)) for s in (1, -1)}
for nm, s, x, y in (("WheelFL", 1, 0, TF), ("WheelFR", -1, 0, TF), ("WheelRL", 1, -WB, TR), ("WheelRR", -1, -WB, TR)):
    w = nm[5]
    pv = g.node(nm, root, None, (s * y, ZW, x + CGF))
    q = g.node("Spin", pv, sp[s])
    if (w, s) not in sp:
        sp[(w, s)] = g.mesh("Disc" + w, wheel(WH["disc" + w], s))
        sp[("c" + w, s)] = g.mesh("Caliper" + w, wheel(WH["cal" + w], s))
    g.node("Disc", q, sp[(w, s)])
    g.node("Caliper", pv, sp[("c" + w, s)])
size = g.save(OUT)
tri = sum(len(v[1]) for v in bodyparts.values())
wt = sum(WH[k].count()[m] for k in ("spin", "discF", "calF") for m in WH[k].count())
print({m: len(v[1]) for m, v in bodyparts.items()})
print(
    "body %d triangles, wheel %d, total %d; file %.2f MB; %.1fs" % (tri, wt, tri + 4 * wt, size / 1e6, time.time() - t0)
)
V = np.concatenate([v[0] for v in bodyparts.values()])
print("body box (x left, y up, z forward)", V.min(0).round(3), V.max(0).round(3))
