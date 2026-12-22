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
        public enum Swatch { PineDark, PineLight, Leaf, LeafLight, LeafAutumn, Trunk, Rock, RockDark, Bush, Count }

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

            public void Fill(Mesh mesh)
            {
                mesh.Clear();
                mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                var tris = new int[v.Count];
                for (int i = 0; i < tris.Length; i++) tris[i] = i;
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
            }

            public void Clear() { v.Clear(); n.Clear(); uv.Clear(); }
        }
    }
}
