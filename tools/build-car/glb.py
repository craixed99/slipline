# writes a .glb file: materials, textures, nodes with meshes
import json, struct, io, numpy as np


class Glb:
    def __init__(s):
        s.j = dict(
            asset=dict(version="2.0", generator="slipline car builder"),
            scene=0,
            scenes=[dict(nodes=[])],
            nodes=[],
            meshes=[],
            materials=[],
            accessors=[],
            bufferViews=[],
            buffers=[{}],
            samplers=[dict(magFilter=9729, minFilter=9987, wrapS=10497, wrapT=10497)],
            textures=[],
            images=[],
        )
        s.b = bytearray()
        s.mat = {}

    def view(s, d, target=None):
        while len(s.b) % 4:
            s.b.append(0)
        v = dict(buffer=0, byteOffset=len(s.b), byteLength=len(d))
        if target:
            v["target"] = target
        s.b += d
        s.j["bufferViews"].append(v)
        return len(s.j["bufferViews"]) - 1

    def acc(s, a, typ, target):
        a = np.ascontiguousarray(a)
        ct = {np.dtype("float32"): 5126, np.dtype("uint16"): 5123, np.dtype("uint32"): 5125}[a.dtype]
        q = dict(bufferView=s.view(a.tobytes(), target), componentType=ct, count=len(a), type=typ)
        if typ == "VEC3" and target == 34962:
            q["min"] = [float(x) for x in a.min(0)]
            q["max"] = [float(x) for x in a.max(0)]
        s.j["accessors"].append(q)
        return len(s.j["accessors"]) - 1

    def texture(s, im, fmt="PNG", **k):
        f = io.BytesIO()
        im.save(f, fmt, **(dict(optimize=True) if fmt == "PNG" else k))
        s.j["images"].append(
            dict(bufferView=s.view(f.getvalue()), mimeType="image/png" if fmt == "PNG" else "image/jpeg")
        )
        s.j["textures"].append(dict(source=len(s.j["images"]) - 1, sampler=0))
        print("   texture", im.size, fmt, len(f.getvalue()) // 1024, "KB")
        return len(s.j["textures"]) - 1

    def material(
        s,
        name,
        color=(1, 1, 1),
        metal=0.0,
        rough=0.5,
        alpha=1.0,
        tex=None,
        surface=None,
        emit=None,
        etex=None,
        strength=1.0,
        double=False,
    ):
        m = dict(
            name=name,
            pbrMetallicRoughness=dict(
                baseColorFactor=[*map(float, color), float(alpha)], metallicFactor=metal, roughnessFactor=rough
            ),
        )
        if tex is not None:
            m["pbrMetallicRoughness"]["baseColorTexture"] = dict(index=tex)
        if surface is not None:  # roughness in green, metal in blue
            m["pbrMetallicRoughness"]["metallicRoughnessTexture"] = dict(index=surface)
        if emit is not None:
            m["emissiveFactor"] = list(map(float, emit))
        if etex is not None:
            m["emissiveTexture"] = dict(index=etex)
        if strength != 1:
            m["extensions"] = dict(KHR_materials_emissive_strength=dict(emissiveStrength=strength))
            s.j["extensionsUsed"] = ["KHR_materials_emissive_strength"]
        if alpha < 1:
            m["alphaMode"] = "BLEND"
        if double:
            m["doubleSided"] = True
        s.mat[name] = len(s.j["materials"])
        s.j["materials"].append(m)

    def mesh(s, name, parts):
        "parts: material -> (V,T,N,uv or None) in glTF axes"
        pr = []
        for m, (V, T, N, uv) in parts.items():
            V = np.asarray(V, float)
            N = np.asarray(N, float)
            T = np.asarray(T)
            V = np.round(V / 2e-6) * 2e-6
            f = V[T]
            g = np.cross(f[:, 1] - f[:, 0], f[:, 2] - f[:, 0])
            k = np.linalg.norm(g, axis=1) > 2e-9
            T = T[k]
            g = g[k]  # triangles without area would leave vertices without a normal
            l = np.linalg.norm(N, axis=1)
            z = l < 0.5
            if z.any():
                q = np.zeros_like(N)
                [np.add.at(q, T[:, c], g) for c in range(3)]
                N = np.where(z[:, None], q, N)
                l = np.linalg.norm(N, axis=1)
            N = N / np.maximum(l, 1e-20)[:, None]
            w = (g * N[T].sum(1)).sum(1) < 0
            T = np.where(w[:, None], T[:, ::-1], T)
            u, T = np.unique(T, return_inverse=True)
            T = T.reshape(-1, 3)
            V, N = V[u], N[u]
            uv = None if uv is None else np.asarray(uv)[u]
            K = [np.round(V / 2e-6), np.round(N / 1e-3)] + ([np.round(uv / 1e-5)] if uv is not None else [])
            _, i, inv = np.unique(np.concatenate(K, 1).astype(np.int64), axis=0, return_index=True, return_inverse=True)
            T = inv.reshape(-1)[T]
            T = T[(T[:, 0] != T[:, 1]) & (T[:, 1] != T[:, 2]) & (T[:, 2] != T[:, 0])]
            V, N = V[i], N[i]
            uv = None if uv is None else uv[i]
            at = dict(
                POSITION=s.acc(V.astype(np.float32), "VEC3", 34962), NORMAL=s.acc(N.astype(np.float32), "VEC3", 34962)
            )
            if uv is not None:
                at["TEXCOORD_0"] = s.acc(uv.astype(np.float32), "VEC2", 34962)
            pr.append(
                dict(
                    attributes=at,
                    indices=s.acc(T.astype(np.uint16 if len(V) < 65536 else np.uint32).reshape(-1), "SCALAR", 34963),
                    material=s.mat[m],
                )
            )
        s.j["meshes"].append(dict(name=name, primitives=pr))
        return len(s.j["meshes"]) - 1

    def node(s, name, parent=None, mesh=None, pos=None):
        n = dict(name=name)
        if mesh is not None:
            n["mesh"] = mesh
        if pos is not None:
            n["translation"] = [float(x) for x in pos]
        s.j["nodes"].append(n)
        i = len(s.j["nodes"]) - 1
        if parent is None:
            s.j["scenes"][0]["nodes"].append(i)
        else:
            s.j["nodes"][parent].setdefault("children", []).append(i)
        return i

    def save(s, path):
        while len(s.b) % 4:
            s.b.append(0)
        s.j["buffers"][0]["byteLength"] = len(s.b)
        if not s.j["images"]:
            for k in ("images", "textures", "samplers"):
                s.j.pop(k)
        t = json.dumps(s.j, separators=(",", ":")).encode()
        t += b" " * (-len(t) % 4)
        open(path, "wb").write(
            struct.pack("<III", 0x46546C67, 2, 28 + len(t) + len(s.b))
            + struct.pack("<II", len(t), 0x4E4F534A)
            + t
            + struct.pack("<II", len(s.b), 0x004E4942)
            + bytes(s.b)
        )
        return 28 + len(t) + len(s.b)
