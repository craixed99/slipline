using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Streams road meshes from a <see cref="TrackPath"/> around the car: chunks of road surface
    /// with painted lines, red/white kerbs, and a grass ground plane that follows the car.
    /// Chunks behind the car are recycled, so memory stays flat on an endless road.
    /// </summary>
    public class RoadBuilder : MonoBehaviour
    {
        public const int ChunkSamples = 48;
        public float aheadDistance = 420f;
        public float behindDistance = 90f;
        public float kerbWidth = 0.7f;

        TrackPath track;
        Transform follow;
        readonly Dictionary<int, GameObject> chunks = new Dictionary<int, GameObject>();
        readonly Stack<GameObject> pool = new Stack<GameObject>();
        Material roadMat, kerbMat;
        Transform ground;

        public void Init(TrackPath track, Transform follow)
        {
            this.track = track; this.follow = follow;
            roadMat = MaterialLibrary.Lit(Color.white, 0.25f, 0f, RoadTexture());
            kerbMat = MaterialLibrary.Lit(Color.white, 0.35f, 0f, KerbTexture());
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Destroy(g.GetComponent<Collider>());
            g.name = "Grass";
            ground = g.transform;
            ground.SetParent(transform, false);
            ground.localScale = new Vector3(120f, 1f, 120f); // 1.2 km square
            g.GetComponent<MeshRenderer>().sharedMaterial = MaterialLibrary.Lit(new Color(0.33f, 0.52f, 0.25f), 0.05f);
        }

        public void Refresh(float s)
        {
            if (track == null) return;
            track.Ensure(s + aheadDistance + ChunkSamples);
            int first = Mathf.Max(track.BaseIndex / ChunkSamples, Mathf.FloorToInt((s - behindDistance) / ChunkSamples));
            int last = Mathf.FloorToInt((s + aheadDistance) / ChunkSamples);
            var remove = new List<int>();
            foreach (var kv in chunks) if (kv.Key < first || kv.Key > last) remove.Add(kv.Key);
            foreach (int k in remove) { chunks[k].SetActive(false); pool.Push(chunks[k]); chunks.Remove(k); }
            for (int c = first; c <= last; c++)
            {
                if (chunks.ContainsKey(c)) continue;
                int i0 = c * ChunkSamples, i1 = i0 + ChunkSamples;
                if (i0 < track.BaseIndex || i1 >= track.EndIndex) continue;
                chunks[c] = BuildChunk(i0, i1);
            }
            if (follow != null)
            {
                var p = follow.position;
                // snap to 10 m so the grass texture does not swim
                ground.position = new Vector3(Mathf.Round(p.x / 10f) * 10f, -0.02f, Mathf.Round(p.z / 10f) * 10f);
            }
        }

        GameObject BuildChunk(int i0, int i1)
        {
            GameObject go = pool.Count > 0 ? pool.Pop() : null;
            Mesh mesh;
            if (go == null)
            {
                go = new GameObject("RoadChunk");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh = new Mesh();
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { roadMat, kerbMat };
            }
            else mesh = go.GetComponent<MeshFilter>().sharedMesh;
            go.SetActive(true);

            int n = i1 - i0 + 1;
            // per sample: road L, road R, kerb outer L, kerb inner L (= road L), kerb inner R, kerb outer R
            var v = new Vector3[n * 6];
            var uv = new Vector2[n * 6];
            var road = new List<int>((n - 1) * 6);
            var kerb = new List<int>((n - 1) * 12);
            for (int k = 0; k < n; k++)
            {
                var sm = track.Get(i0 + k);
                float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading); // left normal
                float h = sm.half, kw = kerbWidth;
                float along = (i0 + k) * TrackPath.Spacing;
                Vector3 P(float lat, float yUp) => new Vector3(sm.x + nx * lat, yUp, sm.y + ny * lat);
                int b = k * 6;
                v[b + 0] = P(h, 0.01f); uv[b + 0] = new Vector2(0f, along / 12f);
                v[b + 1] = P(-h, 0.01f); uv[b + 1] = new Vector2(1f, along / 12f);
                v[b + 2] = P(h + kw, 0.02f); uv[b + 2] = new Vector2(0f, along / 6f);
                v[b + 3] = P(h, 0.02f); uv[b + 3] = new Vector2(1f, along / 6f);
                v[b + 4] = P(-h, 0.02f); uv[b + 4] = new Vector2(0f, along / 6f);
                v[b + 5] = P(-h - kw, 0.02f); uv[b + 5] = new Vector2(1f, along / 6f);
                if (k == n - 1) continue;
                int a = b, c = b + 6;
                Quad(road, a + 0, a + 1, c + 0, c + 1);
                Quad(kerb, a + 2, a + 3, c + 2, c + 3);
                Quad(kerb, a + 4, a + 5, c + 4, c + 5);
            }
            mesh.Clear();
            mesh.vertices = v;
            mesh.uv = uv;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(road, 0);
            mesh.SetTriangles(kerb, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return go;
        }

        /// <summary>Quad between two cross-sections; vertex a/b at the start, c/d at the end (left to right).</summary>
        static void Quad(List<int> t, int a, int b, int c, int d)
        {
            // winding so the face points up (Unity is clockwise-front when seen from above)
            t.Add(a); t.Add(c); t.Add(b);
            t.Add(b); t.Add(c); t.Add(d);
        }

        static Texture2D RoadTexture()
        {
            const int w = 64, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var rng = new System.Random(3);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    byte g = (byte)(52 + rng.Next(10));
                    var c = new Color32(g, g, (byte)(g + 3), 255);
                    bool edge = x < 2 || x >= w - 2;
                    bool centre = Mathf.Abs(x - w / 2f + 0.5f) < 1f && y < h / 2;
                    if (edge || centre) c = new Color32(225, 225, 220, 255);
                    px[y * w + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        static Texture2D KerbTexture()
        {
            var tex = new Texture2D(4, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color32[4 * 16];
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 4; x++)
                    px[y * 4 + x] = y < 8 ? new Color32(200, 35, 35, 255) : new Color32(235, 235, 235, 255);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
