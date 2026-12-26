# joins all parts, unwraps and bakes the paint texture, writes the game model and its pictures
#   assemble.py <id> <model.glb> <size of the paint texture> [embed] [fast]
# The pictures of the paint, tail lamps, plate and tyres become files of their own next to the model, named after it and the
# material (osprey-95-Paint.png), so that Unity can compress them. "embed" puts them into the model instead, for other programs.
import sys, time, os

ARG = sys.argv[1:]
sys.argv = sys.argv[:1]
from rear import *
import shell as SHL, textures as X, xatlas
from glb import Glb
from PIL import Image

FAST = "fast" in ARG
EMBED = "embed" in ARG
ARG = [a for a in ARG if a not in ("fast", "embed")]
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
centre = []  # of the wheel it turns with


def addocc(V, T, c=None):
    occ.append((V, T))
    centre.append(c)


for m, (V, T, N, uv) in K.merged().items():
    if m not in ("Glass", "LampGlass"):
        addocc(pose(V), T)
AXLE = dict(F=(0, TF), R=(-WB, TR))
for w, (x, y) in AXLE.items():
    for k in ("spin", "disc" + w, "cal" + w):
        for m, (V, T, N, uv) in WH[k].merged().items():
            for s in (1, -1):
                c = np.array([x, s * y, ZW])
                addocc(V * [1, s, 1] + c, T, None if k == "cal" + w else c)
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


@nb.njit(parallel=True, cache=True)
def _ambient(Q, N, OV, OT, D, U, W, rad, size, high, scale, mid, bias, teams):
    # for every direction a depth picture of the car, seen from there: which points are on it, and which behind something?
    num, den = np.zeros((teams, len(Q))), np.zeros((teams, len(Q)))
    for k in nb.prange(teams):
        zb = np.empty((high, size))
        px, py, pz = np.empty(len(OV)), np.empty(len(OV)), np.empty(len(OV))
        for i in range(k, len(D), teams):
            d, u, w = D[i], U[i], W[i]
            for q in range(len(OV)):
                x, y, z = OV[q, 0] - mid[0], OV[q, 1] - mid[1], OV[q, 2] - mid[2]
                px[q] = (x * u[0] + y * u[1] + z * u[2]) * scale + size / 2
                py[q] = (x * w[0] + y * w[1] + z * w[2]) * scale + high / 2
                pz[q] = 10 - (x * d[0] + y * d[1] + z * d[2])
            zb[:] = 1e9
            for t in range(len(OT)):
                a, b, c = OT[t]
                x0, y0, x1, y1, x2, y2 = px[a], py[a], px[b], py[b], px[c], py[c]
                ar = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
                if abs(ar) < 1e-12:
                    continue
                for y in range(max(int(np.floor(min(y0, y1, y2) - 0.5)), 0), min(int(np.ceil(max(y0, y1, y2) + 0.5)), high - 1) + 1):
                    for x in range(max(int(np.floor(min(x0, x1, x2) - 0.5)), 0), min(int(np.ceil(max(x0, x1, x2) + 0.5)), size - 1) + 1):
                        w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / ar
                        w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / ar
                        w2 = 1 - w0 - w1
                        if w0 >= -1e-9 and w1 >= -1e-9 and w2 >= -1e-9:
                            z = 1 / (w0 / pz[a] + w1 / pz[b] + w2 / pz[c])
                            if z < zb[y, x]:
                                zb[y, x] = z
            for q in range(len(Q)):
                light = (N[q, 0] * d[0] + N[q, 1] * d[1] + N[q, 2] * d[2]) * rad[i]
                if light <= 0:
                    continue
                den[k, q] += light
                x, y, z = Q[q, 0] - mid[0], Q[q, 1] - mid[1], Q[q, 2] - mid[2]
                fx, fy = (x * u[0] + y * u[1] + z * u[2]) * scale + size / 2, (x * w[0] + y * w[1] + z * w[2]) * scale + high / 2
                near = 10 - (x * d[0] + y * d[1] + z * d[2]) - bias
                ix, iy = int(np.floor(fx)), int(np.floor(fy))
                if ix < 1 or iy < 1 or ix >= size - 2 or iy >= high - 2:
                    num[k, q] += light
                    continue
                fx, fy = fx - ix, fy - iy
                v = 0.0
                if zb[iy, ix] > near:
                    v += (1 - fx) * (1 - fy)
                if zb[iy, ix + 1] > near:
                    v += fx * (1 - fy)
                if zb[iy + 1, ix] > near:
                    v += (1 - fx) * fy
                if zb[iy + 1, ix + 1] > near:
                    v += fx * fy
                num[k, q] += light * v
    return num, den


def ambient(Q, N, nd=160, size=1150, OV=OV):
    "share of the light from all directions that gets to the points Q of surfaces with the normals N"
    i = np.arange(nd)
    z = 1 - 2 * (i + 0.5) / nd
    a = 2 * np.pi * i / ((1 + 5**0.5) / 2)
    D = np.stack([np.sqrt(1 - z * z) * np.cos(a), np.sqrt(1 - z * z) * np.sin(a), z], 1)
    U = unit(np.where(np.abs(z)[:, None] < 0.95, np.cross(D, [0, 0, 1.0]), np.cross(D, [1.0, 0, 0])))
    rad = np.where(z > 0, 1.0, 0.30)  # sky above, light from the ground below
    f = lambda A: np.ascontiguousarray(A, float)
    num, den = _ambient(f(Q), f(N), f(OV), np.ascontiguousarray(OT, np.int64), D, U, np.cross(D, U), rad, size, int(size * 0.72), size / 5.0, np.array([-1.36, 0, 0.6]), 0.0065, nb.get_num_threads())
    return num.sum(0) / np.maximum(den.sum(0), 1e-9)


def ambients(L, nd, OV=OV):
    "the same for a list of (points, normals)"
    a = ambient(np.concatenate([q for q, _ in L]), np.concatenate([n for _, n in L]), nd, OV=OV)
    return np.split(a, np.cumsum([len(q) for q, _ in L])[:-1])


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


def picture(name, im):
    if EMBED:
        return g.texture(im)
    f = "%s-%s.png" % (os.path.splitext(OUT)[0], name)
    im.save(f, optimize=True)
    print("   picture", os.path.basename(f), im.size, os.path.getsize(f) // 1024, "KB")


# Materials without a picture: colour, metal, roughness, light of its own. They are drawn in one go, as the material "Parts":
# every part points at its field in three tiny colour tables. The other texture coordinate says how much of the surroundings a
# place sees, from 0 to 1 (upside down here, because Unity counts from below): so rims are dark inside, and grilles deep.
GLOW = 2.2
PLAIN = dict(
    Trim=((0.0100, 0.0103, 0.0112), 0.0, 0.58),
    GlossBlack=((0.0022, 0.0022, 0.0026), 0.2, 0.10),
    Chrome=((0.69, 0.71, 0.745), 1.0, 0.10),
    Alu=((0.56, 0.575, 0.60), 1.0, 0.27),
    LampBody=((0.150, 0.156, 0.168), 0.80, 0.36),
    Projector=((0.055, 0.075, 0.110), 0.55, 0.04),
    LampGlow=((1, 1, 1), 0.0, 0.4, (1, 0.95, 0.86)),
    Amber=((0.62, 0.16, 0.010), 0.0, 0.18, (0.10 / GLOW, 0.022 / GLOW, 0.0)),
    MirrorGlass=((0.62, 0.66, 0.70), 1.0, 0.03),
    Interior=((0.0200, 0.0200, 0.0215), 0.0, 0.78),
    Lining=((0.11, 0.108, 0.10), 0.0, 0.9),
    Under=((0.0026, 0.0026, 0.0028), 0.0, 0.92),
    Rim=((0.584, 0.604, 0.644), 1.0, 0.26),
    Disc=((0.205, 0.216, 0.235), 0.85, 0.42),
    Caliper=((0.50, 0.016, 0.012), 0.15, 0.32),
)
FIELD = 4  # pixels: a field is larger than one, so that neighbours never mix
SHINE = dict(Trim=0.15, Interior=0.5, Lining=0.5, Under=0.5)  # grained plastic, film and cloth: share of a plain surface's shine


def table(colour):
    a = np.array([colour(SHINE.get(m, 1), *q, *[(0, 0, 0)][len(q) - 3 :]) for m, q in PLAIN.items()], float)
    a = np.concatenate([a, np.zeros((16 - len(a), 3))])
    return g.texture(Image.fromarray((a * 255 + 0.5).astype(np.uint8).repeat(FIELD, 0)[None]))


def join(parts, seen):
    "all plain materials of a mesh become its part 'Parts'; seen: material -> how much of the surroundings its corners see"
    out, L, n = {}, [], 0
    for m, (V, T, N, uv) in parts.items():
        if m in PLAIN:
            u = np.full(len(V), (list(PLAIN).index(m) + 0.5) / 16)
            L.append((V, T + n, N, np.stack([u, 1 - np.round(seen[m] * 255) / 255], 1)))
            n += len(V)
        else:
            assert m in g.mat, "no material " + m
            out[m] = (V, T, N, uv)
    if L:
        out["Parts"] = tuple(np.concatenate(q) for q in zip(*L))
    return {m: out[m] for m in g.mat if m in out}


a_, e_ = X.tail(TS0, TS1, TZ0, TZ1, tailO)
mt("Paint", (0.0137, 0.147, 0.107), 0.55, 0.30, tex=picture("Paint", Image.fromarray(S8)))
mt(
    "Parts",
    metal=1.0,
    rough=1.0,
    tex=table(lambda sh, c, me, ro, em: X.srgb(np.array(c, float))),
    surface=table(lambda sh, c, me, ro, em: (sh, ro, me)),
    emit=(1, 1, 1),
    etex=table(lambda sh, c, me, ro, em: X.srgb(np.array(em, float))),
    strength=GLOW,
)
mt("TailLight", (1, 1, 1), 0.0, 0.10, tex=picture("TailLight", a_), emit=(1, 1, 1), etex=picture("TailLight-glow", e_), strength=0.7)
mt("Plate", (1, 1, 1), 0.0, 0.6, tex=picture("Plate", X.plate()))
mt("Tire", (1, 1, 1), 0.0, 0.84, tex=picture("Tire", X.tyre(0.40)))
mt("Glass", (0.010, 0.013, 0.016), 0.0, 0.03, alpha=0.72)
mt("LampGlass", (0.80, 0.86, 0.92), 0.0, 0.02, alpha=0.14)
K2 = Kit()
for m, L_ in K.P.items():
    if m != "Paint":
        K2.P[m] = L_
K2.P["Paint"] = newP + edge
off = np.array([0, 0, CGF])
mg = K2.merged()
bodyparts = {m: (to_gl(pose(V)) + off, T, to_gl(N), uv) for m, (V, T, N, uv) in mg.items()}
plain = [m for m in mg if m in PLAIN]
seen = dict(zip(plain, ambients([(pose(mg[m][0]), mg[m][2]) for m in plain], 64 if FAST else 160)))
root = g.node(ID)
g.node("Body", root, g.mesh("Body", join(bodyparts, seen)))
print("soft shading of the parts %.1fs" % (time.time() - t0))


def wheel(kit, s, seen):
    return join(
        {
            m: (
                to_gl(V * [1, s, 1]),
                T if s > 0 else T[:, ::-1],
                to_gl(N * [1, s, 1]),
                uv if uv is None or s > 0 else uv * [-1, 1],
            )
            for m, (V, T, N, uv) in kit.merged().items()
        },
        seen,
    )


def both(a, b):
    k = Kit()
    for q in (a, b):
        for m, l in q.P.items():
            k.P.setdefault(m, []).extend(l)
    return k


SPIN = {w: both(WH["spin"], WH["disc" + w]) for w in AXLE}


def wheels_seen(turns=6):
    "how much of the surroundings the wheels see, on average while they turn; and the brake calipers"
    L = [(w, kit is SPIN[w], m, V, N) for w in AXLE for kit in (SPIN[w], WH["cal" + w]) for m, (V, T, N, uv) in kit.merged().items() if m in PLAIN]
    out = {(w, spin): {} for w, spin, *_ in L}
    for i in range(turns):
        c, s = np.cos(2 * np.pi * i / turns), np.sin(2 * np.pi * i / turns)
        R = np.array([[c, 0, -s], [0, 1, 0], [s, 0, c]])
        around = np.concatenate([V if at is None else (V - at) @ R + at for (V, T), at in zip(occ, centre)])
        Q = [((V @ R if spin else V) + [*AXLE[w], ZW], N @ R if spin else N) for w, spin, m, V, N in L]
        for (w, spin, m, V, N), a in zip(L, ambients(Q, 24 if FAST else 64, around)):
            out[w, spin][m] = out[w, spin].get(m, 0) + a / turns
    return out


seen = wheels_seen()
print("and of the wheels %.1fs" % (time.time() - t0))
for nm, s, x, y in (("WheelFL", 1, 0, TF), ("WheelFR", -1, 0, TF), ("WheelRL", 1, -WB, TR), ("WheelRR", -1, -WB, TR)):
    w = nm[5]
    pv = g.node(nm, root, None, (s * y, ZW, x + CGF))
    g.node("Spin", pv, g.mesh(nm, wheel(SPIN[w], s, seen[w, True])))
    g.node("Caliper", pv, g.mesh("Caliper" + nm[5:], wheel(WH["cal" + w], s, seen[w, False])))
size = g.save(OUT)
tri = sum(len(v[1]) for v in bodyparts.values())
wt = sum(WH[k].count()[m] for k in ("spin", "discF", "calF") for m in WH[k].count())
print({m: len(v[1]) for m, v in bodyparts.items()})
print(
    "body %d triangles, wheel %d, total %d; file %.2f MB; %.1fs" % (tri, wt, tri + 4 * wt, size / 1e6, time.time() - t0)
)
V = np.concatenate([v[0] for v in bodyparts.values()])
print("body box (x left, y up, z forward)", V.min(0).round(3), V.max(0).round(3))
