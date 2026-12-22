using System.Collections.Generic;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Low-poly, flat-shaded scenery pieces (pines, broadleaf trees, bushes, rocks) built from code.
    /// Each piece is a prototype mesh coloured through a palette texture (uv picks a texel), so a whole
    /// road chunk's scenery merges into one mesh with one material: one draw call per chunk.
    /// </summary>
    public static class SceneryKit
    {
        public enum Swatch { PineDark, PineLight, Leaf, LeafLight, LeafAutumn, Trunk, Rock, RockDark, Bush, Metal, LampHead, Roof, Concrete, Pillar, Hazard, Paint, Strip, Count }

        public static readonly Color[] Colors =
        {
            new Color(0.10f, 0.22f, 0.12f), // PineDark
            new Color(0.16f, 0.32f, 0.16f), // PineLight
            new Color(0.22f, 0.40f, 0.15f), // Leaf
            new Color(0.36f, 0.52f, 0.20f), // LeafLight
            new Color(0.62f, 0.44f, 0.16f), // LeafAutumn
            new Color(0.30f, 0.21f, 0.14f), // Trunk
            new Color(0.50f, 0.49f, 0.46f), // Rock
            new Color(0.35f, 0.34f, 0.33f), // RockDark
            new Color(0.20f, 0.34f, 0.14f), // Bush
            new Color(0.17f, 0.18f, 0.2f),  // Metal (lamp posts)
            new Color(1f, 0.93f, 0.78f),    // LampHead
            new Color(0.27f, 0.27f, 0.29f), // Roof
            new Color(0.55f, 0.54f, 0.52f), // Concrete (planters, roof edges)
            new Color(0.6f, 0.6f, 0.58f),   // Pillar (car park)
            new Color(0.95f, 0.76f, 0.1f),  // Hazard yellow
            new Color(0.9f, 0.9f, 0.88f),   // Paint (floor arrows)
            new Color(1f, 1f, 0.97f),       // Strip (ceiling lights)
        };

        public static Vector2 Uv(Swatch s) => new Vector2(((int)s + 0.5f) / (int)Swatch.Count, 0.5f);

        /// <summary>Triangle soup (flat shaded: three unique vertices per triangle).</summary>
        public class Proto
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public float radius; // footprint for spacing checks

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Swatch s)
            {
                var nn = Vector3.Cross(b - a, c - a).normalized;
                var u = Uv(s);
                v.Add(a); v.Add(b); v.Add(c);
                n.Add(nn); n.Add(nn); n.Add(nn);
                uv.Add(u); uv.Add(u); uv.Add(u);
            }
        }

        static void Cone(Proto p, Vector3 baseC, float r, float h, int sides, Swatch s, float jitter, System.Random rng)
        {
            var tip = baseC + Vector3.up * h;
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float rr = r * (1f + ((float)rng.NextDouble() - 0.5f) * jitter);
                ring[i] = baseC + new Vector3(Mathf.Cos(a) * rr, ((float)rng.NextDouble() - 0.5f) * jitter * 0.3f * r, Mathf.Sin(a) * rr);
            }
            for (int i = 0; i < sides; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % sides];
                p.Tri(a, tip, b, s);           // side (clockwise from outside in Unity)
                p.Tri(a, b, baseC, s);         // underside
            }
        }

        static void Cylinder(Proto p, Vector3 b, float r, float h, int sides, Swatch s)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = b + new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
                var p1 = b + new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
                var q0 = p0 + Vector3.up * h; var q1 = p1 + Vector3.up * h;
                p.Tri(p0, q0, p1, s);
                p.Tri(p1, q0, q1, s);
            }
        }

        /// <summary>Lumpy icosphere (subdivided once): canopies, bushes and rocks.</summary>
        static void Blob(Proto p, Vector3 c, Vector3 scale, float lump, Swatch s, System.Random rng, int subdiv = 1)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            var faces = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            for (int d = 0; d < subdiv; d++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int m)) return m;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    return cache[key] = verts.Count - 1;
                }
                var next = new List<int>();
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], cc = faces[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, cc), ca = Mid(cc, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, cc, ca, bc, ab, bc, ca });
                }
                faces = next;
            }
            var w = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                float k = 1f + ((float)rng.NextDouble() - 0.5f) * lump;
                w[i] = c + Vector3.Scale(verts[i] * k, scale);
            }
            // (a, b, c) faces here give cross(b - a, c - a) pointing outward, which is Unity's front face
            for (int i = 0; i < faces.Count; i += 3) p.Tri(w[faces[i]], w[faces[i + 1]], w[faces[i + 2]], s);
        }

        public static Proto Pine(int seed)
        {
            var rng = new System.Random(seed);
            var p = new Proto { radius = 2.2f };
            float h = 7f + (float)rng.NextDouble() * 4f;
            Cylinder(p, Vector3.zero, 0.22f, h * 0.3f, 6, Swatch.Trunk);
            int tiers = 4;
            for (int i = 0; i < tiers; i++)
            {
                float f = i / (float)tiers;
                float y = h * (0.18f + f * 0.62f);
                float r = Mathf.Lerp(2.3f, 0.8f, f);
                Cone(p, new Vector3(0, y, 0), r, h * 0.36f, 8, i % 2 == 0 ? Swatch.PineDark : Swatch.PineLight, 0.25f, rng);
            }
            return p;
        }

        public static Proto Broadleaf(int seed, bool autumn)
        {
            var rng = new System.Random(seed);
            var p = new Proto { radius = 3f };
            float h = 4.5f + (float)rng.NextDouble() * 2.5f;
            Cylinder(p, Vector3.zero, 0.25f, h * 0.65f, 6, Swatch.Trunk);
            int blobs = 3;
            for (int i = 0; i < blobs; i++)
            {
                var off = new Vector3(((float)rng.NextDouble() - 0.5f) * 2f, h * (0.75f + (float)rng.NextDouble() * 0.3f), ((float)rng.NextDouble() - 0.5f) * 2f);
                float r = 1.7f + (float)rng.NextDouble() * 0.9f;
                var sw = autumn && i == 0 ? Swatch.LeafAutumn : i % 2 == 0 ? Swatch.Leaf : Swatch.LeafLight;
                Blob(p, off, new Vector3(r, r * 0.85f, r), 0.35f, sw, rng);
            }
            return p;
        }

        public static Proto Bush(int seed)
        {
            var rng = new System.Random(seed);
            var p = new Proto { radius = 1.2f };
            Blob(p, new Vector3(0, 0.45f, 0), new Vector3(1.1f, 0.7f, 1.0f), 0.4f, Swatch.Bush, rng);
            Blob(p, new Vector3(0.6f, 0.35f, 0.3f), new Vector3(0.7f, 0.5f, 0.7f), 0.4f, Swatch.Leaf, rng, 0);
            return p;
        }

        /// <summary>City street lamp: a pole with an arm over the road (+x is toward the road).</summary>
        public static Proto StreetLamp()
        {
            var p = new Proto { radius = 0.6f };
            var rng = new System.Random(1);
            Cylinder(p, Vector3.zero, 0.16f, 0.5f, 6, Swatch.Concrete);
            Cylinder(p, Vector3.zero, 0.09f, 8f, 6, Swatch.Metal);
            Box(p, new Vector3(1.6f, 7.95f, 0f), new Vector3(3.3f, 0.1f, 0.1f), Swatch.Metal);
            Box(p, new Vector3(3.05f, 7.85f, 0f), new Vector3(0.7f, 0.14f, 0.3f), Swatch.LampHead);
            return p;
        }

        /// <summary>Car park pillar: 0.9 m square concrete column to the ceiling, yellow and black hazard band.</summary>
        public static Proto CarParkPillar(float height)
        {
            var p = new Proto { radius = 0.65f };
            float sz = Slipline.Core.PillarField.Size;
            Box(p, new Vector3(0f, 0.2f, 0f), new Vector3(sz, 0.4f, sz), Swatch.Pillar);
            Box(p, new Vector3(0f, 0.65f, 0f), new Vector3(sz + 0.02f, 0.5f, sz + 0.02f), Swatch.Hazard);
            Box(p, new Vector3(0f, 0.95f, 0f), new Vector3(sz + 0.02f, 0.1f, sz + 0.02f), Swatch.RockDark);
            Box(p, new Vector3(0f, 1f + (height - 1f) * 0.5f, 0f), new Vector3(sz, height - 1f, sz), Swatch.Pillar);
            return p;
        }

        /// <summary>Painted floor arrow pointing along +x (about 4.6 m long), lying 2 cm above the floor.</summary>
        public static Proto FloorArrow()
        {
            var p = new Proto { radius = 2.4f };
            const float y = 0.02f;
            void Up(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Vector3.Cross(b - a, c - a).y < 0f) { var t = b; b = c; c = t; }
                p.Tri(a, b, c, Swatch.Paint);
            }
            // stem
            Up(new Vector3(-2.3f, y, -0.3f), new Vector3(0.4f, y, -0.3f), new Vector3(0.4f, y, 0.3f));
            Up(new Vector3(-2.3f, y, -0.3f), new Vector3(0.4f, y, 0.3f), new Vector3(-2.3f, y, 0.3f));
            // head
            Up(new Vector3(0.4f, y, -0.95f), new Vector3(2.3f, y, 0f), new Vector3(0.4f, y, 0.95f));
            return p;
        }

        /// <summary>Ceiling light strip, across +z (2.4 m), hanging just under a ceiling at <paramref name="ceiling"/>.</summary>
        public static Proto CeilingLight(float ceiling)
        {
            var p = new Proto { radius = 1.3f };
            Box(p, new Vector3(0f, ceiling - 0.08f, 0f), new Vector3(0.35f, 0.12f, 2.4f), Swatch.Strip);
            return p;
        }

        /// <summary>Axis-aligned box centred at c with size sz.</summary>
        public static void Box(Proto p, Vector3 c, Vector3 sz, Swatch s)
        {
            var h = sz * 0.5f;
            Vector3 V(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
            void Q(Vector3 a, Vector3 b, Vector3 cc, Vector3 d) { p.Tri(a, b, cc, s); p.Tri(a, cc, d, s); }
            Q(V(-1, 1, -1), V(-1, 1, 1), V(1, 1, 1), V(1, 1, -1));     // top
            Q(V(-1, -1, -1), V(-1, 1, -1), V(1, 1, -1), V(1, -1, -1)); // -z
            Q(V(1, -1, 1), V(1, 1, 1), V(-1, 1, 1), V(-1, -1, 1));     // +z
            Q(V(-1, -1, 1), V(-1, 1, 1), V(-1, 1, -1), V(-1, -1, -1)); // -x
            Q(V(1, -1, -1), V(1, 1, -1), V(1, 1, 1), V(1, -1, 1));     // +x
        }

        public static Proto Rock(int seed)
        {
            var rng = new System.Random(seed);
            var p = new Proto { radius = 1.4f };
            Blob(p, new Vector3(0, 0.2f, 0), new Vector3(1.2f, 0.75f, 0.95f), 0.55f, rng.NextDouble() < 0.5 ? Swatch.Rock : Swatch.RockDark, rng, 0);
            return p;
        }

        /// <summary>Accumulates placed prototypes into one mesh.</summary>
        public class Batch
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();

            public void Add(Proto p, Vector3 pos, float yawDeg, Vector3 scale)
            {
                var q = Quaternion.Euler(0f, yawDeg, 0f);
                var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                for (int i = 0; i < p.v.Count; i++)
                {
                    v.Add(pos + q * Vector3.Scale(p.v[i], scale));
                    n.Add((q * Vector3.Scale(p.n[i], inv)).normalized);
                    uv.Add(p.uv[i]);
                }
            }

            // building walls: textured with a tiling facade (one submesh per facade style)
            public const int Facades = 3;
            readonly List<Vector3> fv = new List<Vector3>();
            readonly List<Vector3> fn = new List<Vector3>();
            readonly List<Vector2> fuv = new List<Vector2>();
            readonly List<int>[] ft = { new List<int>(), new List<int>(), new List<int>() };

            /// <summary>
            /// A building: walls with the facade texture (one window bay per 3.4 m, one floor per 3.3 m)
            /// and a flat roof with a parapet in the palette. yawDeg turns it about its centre.
            /// </summary>
            public void Building(Vector3 c, float yawDeg, float width, float depth, float height, int facade)
            {
                var q = Quaternion.Euler(0f, yawDeg, 0f);
                float hw = width * 0.5f, hd = depth * 0.5f;
                Vector3 P(float x, float y, float z) => c + q * new Vector3(x, y, z);
                var corners = new[] { new Vector2(-hw, -hd), new Vector2(hw, -hd), new Vector2(hw, hd), new Vector2(-hw, hd) };
                var list = ft[Mathf.Clamp(facade, 0, Facades - 1)];
                float u0 = 0f;
                for (int i = 0; i < 4; i++)
                {
                    var a = corners[i]; var b = corners[(i + 1) % 4];
                    float len = (b - a).magnitude;
                    var nrm = q * new Vector3(b.y - a.y, 0f, -(b.x - a.x)).normalized;
                    int k = fv.Count;
                    fv.Add(P(a.x, -1f, a.y)); fv.Add(P(b.x, -1f, b.y)); fv.Add(P(a.x, height, a.y)); fv.Add(P(b.x, height, b.y));
                    for (int j = 0; j < 4; j++) fn.Add(nrm);
                    float u1 = u0 + Mathf.Round(len / 3.4f);
                    float vt = Mathf.Max(1f, Mathf.Round(height / 3.3f));
                    fuv.Add(new Vector2(u0, -0.3f)); fuv.Add(new Vector2(u1, -0.3f)); fuv.Add(new Vector2(u0, vt)); fuv.Add(new Vector2(u1, vt));
                    // outward-facing winding
                    var g = Vector3.Cross(fv[k + 2] - fv[k], fv[k + 1] - fv[k]);
                    if (Vector3.Dot(g, nrm) >= 0f) { list.Add(k); list.Add(k + 2); list.Add(k + 1); list.Add(k + 1); list.Add(k + 2); list.Add(k + 3); }
                    else { list.Add(k); list.Add(k + 1); list.Add(k + 2); list.Add(k + 1); list.Add(k + 3); list.Add(k + 2); }
                    u0 = 0f;
                }
                // roof and a low parapet, from the palette
                var roof = new Proto();
                Box(roof, new Vector3(0f, height + 0.05f, 0f), new Vector3(width - 0.2f, 0.1f, depth - 0.2f), Swatch.Roof);
                Box(roof, new Vector3(0f, height + 0.35f, -hd + 0.15f), new Vector3(width, 0.7f, 0.3f), Swatch.Concrete);
                Box(roof, new Vector3(0f, height + 0.35f, hd - 0.15f), new Vector3(width, 0.7f, 0.3f), Swatch.Concrete);
                Box(roof, new Vector3(-hw + 0.15f, height + 0.35f, 0f), new Vector3(0.3f, 0.7f, depth), Swatch.Concrete);
                Box(roof, new Vector3(hw - 0.15f, height + 0.35f, 0f), new Vector3(0.3f, 0.7f, depth), Swatch.Concrete);
                Add(roof, c, yawDeg, Vector3.one);
            }

            public void Fill(Mesh mesh)
            {
                mesh.Clear();
                int total = v.Count + fv.Count;
                mesh.indexFormat = total > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                var allV = new List<Vector3>(total); allV.AddRange(v); allV.AddRange(fv);
                var allN = new List<Vector3>(total); allN.AddRange(n); allN.AddRange(fn);
                var allUv = new List<Vector2>(total); allUv.AddRange(uv); allUv.AddRange(fuv);
                mesh.SetVertices(allV);
                mesh.SetNormals(allN);
                mesh.SetUVs(0, allUv);
                mesh.subMeshCount = 1 + Facades;
                var tris = new int[v.Count];
                for (int i = 0; i < tris.Length; i++) tris[i] = i;
                mesh.SetTriangles(tris, 0);
                for (int f = 0; f < Facades; f++)
                {
                    var t = new int[ft[f].Count];
                    for (int i = 0; i < t.Length; i++) t[i] = ft[f][i] + v.Count;
                    mesh.SetTriangles(t, 1 + f);
                }
                mesh.RecalculateBounds();
            }

            public void Clear()
            {
                v.Clear(); n.Clear(); uv.Clear();
                fv.Clear(); fn.Clear(); fuv.Clear();
                foreach (var t in ft) t.Clear();
            }
        }
    }
}
