# checks a finished .glb the way an engine reads it: indices, normals, winding, texture positions, node tree
import sys, json, struct, numpy as np

b = open(sys.argv[1], "rb").read()
n = struct.unpack("<I", b[12:16])[0]
j = json.loads(b[20 : 20 + n])
d = b[28 + n :]
ok = True


def acc(i):
    a = j["accessors"][i]
    v = j["bufferViews"][a["bufferView"]]
    t = {5126: np.float32, 5123: np.uint16, 5125: np.uint32}[a["componentType"]]
    k = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
    return np.frombuffer(d, t, a["count"] * k, v["byteOffset"] + a.get("byteOffset", 0)).reshape(-1, k)


assert struct.unpack("<I", b[8:12])[0] == len(b)
tot = 0
nv = 0
for m in j["meshes"]:
    for p in m["primitives"]:
        V = acc(p["attributes"]["POSITION"])
        N = acc(p["attributes"]["NORMAL"])
        T = acc(p["indices"]).reshape(-1, 3).astype(int)
        f = V[T].astype(float)
        g = np.cross(f[:, 1] - f[:, 0], f[:, 2] - f[:, 0])
        ar = np.linalg.norm(g, axis=1) / 2
        q = (g * N[T].sum(1)).sum(1)
        bad = (q <= 0) & (ar > 1e-9)
        mat = j["materials"][p["material"]]
        uv = acc(p["attributes"]["TEXCOORD_0"]) if "TEXCOORD_0" in p["attributes"] else None
        needs = "baseColorTexture" in mat["pbrMetallicRoughness"] or mat["name"] in ("Paint", "TailLight", "Plate", "Tire")
        e = []
        if T.max() >= len(V):
            e.append("index out of range")
        if not (np.isfinite(V).all() and np.isfinite(N).all()):
            e.append("NaN")
        if (np.abs(np.linalg.norm(N, axis=1) - 1) > 0.01).any():
            e.append("normals not unit: %d" % (np.abs(np.linalg.norm(N, axis=1) - 1) > 0.01).sum())
        if needs and uv is None:
            e.append("texture without positions")
        if bad.any():
            e.append(
                "%d faces turned inwards (area %.1f of %.1f cm2)" % (bad.sum(), 1e4 * ar[bad].sum(), 1e4 * ar.sum())
            )
        if (ar <= 1e-9).any():
            e.append("%d without area" % (ar <= 1e-9).sum())
        tot += len(T)
        nv += len(V)
        ok &= not e
        print(
            "%-9s %-11s %6d triangles %6d vertices  %s" % (m["name"], mat["name"], len(T), len(V), "; ".join(e) or "ok")
        )


def show(i, k=0):
    x = j["nodes"][i]
    print("  " * k + x["name"], x.get("translation", ""))
    [show(c, k + 1) for c in x.get("children", [])]


[show(i) for i in j["scenes"][0]["nodes"]]
print("ALL OK" if ok else "SEE ABOVE", len(b) / 1e6, "MB; meshes hold", tot, "triangles,", nv, "vertices")
sys.exit(0 if ok else 1)
