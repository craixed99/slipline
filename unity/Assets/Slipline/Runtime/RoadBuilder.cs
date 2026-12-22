using System.Collections.Generic;
using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Streams the world around the car from a <see cref="TrackPath"/>, in chunks of 48 m:
    ///  - road surface (asphalt, edge lines, dashed centre line, worn tyre tracks);
    ///  - red/white kerbs through corners, gravel shoulders on the straights;
    ///  - steel guardrails with posts on the outside of tighter corners;
    ///  - scenery: pines, broadleaf trees, bushes and rocks, merged into one mesh per chunk and kept
    ///    clear of every nearby part of the road (hairpins fold the road back on itself).
    /// A textured grass plane follows the car. Chunks behind the car are recycled, so memory stays flat
    /// on an endless road. Each chunk is two renderers: road (4 materials) and scenery (1 material).
    /// </summary>
    public class RoadBuilder : MonoBehaviour
    {
        public const int ChunkSamples = 48;
        public float aheadDistance = 420f;
        public float behindDistance = 90f;
        public float kerbWidth = 0.9f;
        public float shoulderWidth = 2.4f;
        [Tooltip("Corners tighter than this radius (m) get kerbs.")]
        public float kerbRadius = 220f;
        [Tooltip("Corners tighter than this radius (m) get a guardrail on the outside.")]
        public float railRadius = 120f;
        public float railOffset = 1.6f;
        [Tooltip("Trees per 100 m on each side.")]
        public float treeDensity = 26f;

        const float GrassTile = 12f;

        TrackPath track;
        Transform follow;
        readonly Dictionary<int, Chunk> chunks = new Dictionary<int, Chunk>();
        readonly Stack<Chunk> pool = new Stack<Chunk>();
        Material roadMat, kerbMat, shoulderMat, railMat, sceneryMat;
        Transform ground;
        SceneryKit.Proto[] pines, broadleaves, bushes, rocks;
        readonly SceneryKit.Batch batch = new SceneryKit.Batch();

        class Chunk
        {
            public GameObject go;
            public Mesh road, scenery;
        }

        public void Init(TrackPath track, Transform follow)
        {
            this.track = track; this.follow = follow;
            float width = track.Get(track.BaseIndex).half * 2f;
            roadMat = MaterialLibrary.Lit(Color.white, 0.22f, 0f, ProceduralTextures.Road(width));
            kerbMat = MaterialLibrary.Lit(Color.white, 0.35f, 0f, ProceduralTextures.Kerb());
            shoulderMat = MaterialLibrary.Lit(Color.white, 0.08f, 0f, ProceduralTextures.Shoulder());
            railMat = MaterialLibrary.Lit(new Color(0.72f, 0.74f, 0.77f), 0.62f, 0.75f);
            sceneryMat = MaterialLibrary.Lit(Color.white, 0.12f, 0f, ProceduralTextures.Palette(SceneryKit.Colors));

            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Destroy(g.GetComponent<Collider>());
            g.name = "Grass";
            ground = g.transform;
            ground.SetParent(transform, false);
            ground.localScale = new Vector3(120f, 1f, 120f); // 1.2 km square
            var grass = MaterialLibrary.Lit(Color.white, 0.06f, 0f, ProceduralTextures.Grass());
            grass.mainTextureScale = new Vector2(1200f / GrassTile, 1200f / GrassTile);
            var gr = g.GetComponent<MeshRenderer>();
            gr.sharedMaterial = grass;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            pines = new[] { SceneryKit.Pine(1), SceneryKit.Pine(2), SceneryKit.Pine(3) };
            broadleaves = new[] { SceneryKit.Broadleaf(4, false), SceneryKit.Broadleaf(5, false), SceneryKit.Broadleaf(6, true) };
            bushes = new[] { SceneryKit.Bush(7), SceneryKit.Bush(8) };
            rocks = new[] { SceneryKit.Rock(9), SceneryKit.Rock(10), SceneryKit.Rock(11) };
        }

        public void Refresh(float s)
        {
            if (track == null) return;
            // generate well past the last chunk, so scenery can avoid road that is not drawn yet
            track.Ensure(s + aheadDistance + ChunkSamples + 160f);
            int first = Mathf.Max(track.BaseIndex / ChunkSamples, Mathf.FloorToInt((s - behindDistance) / ChunkSamples));
            int last = Mathf.FloorToInt((s + aheadDistance) / ChunkSamples);
            var remove = new List<int>();
            foreach (var kv in chunks) if (kv.Key < first || kv.Key > last) remove.Add(kv.Key);
            foreach (int k in remove) { chunks[k].go.SetActive(false); pool.Push(chunks[k]); chunks.Remove(k); }
            int built = 0;
            for (int c = first; c <= last && built < 2; c++) // at most two chunks per frame: no hitches
            {
                if (chunks.ContainsKey(c)) continue;
                int i0 = c * ChunkSamples, i1 = i0 + ChunkSamples;
                if (i0 < track.BaseIndex || i1 >= track.EndIndex) continue;
                chunks[c] = BuildChunk(c, i0, i1);
                built++;
            }
            if (follow != null)
            {
                var p = follow.position;
                // snap to whole grass tiles so the texture does not swim
                ground.position = new Vector3(Mathf.Round(p.x / GrassTile) * GrassTile, -0.02f, Mathf.Round(p.z / GrassTile) * GrassTile);
            }
        }

        /// <summary>Builds every chunk in view at once (scene start).</summary>
        public void BuildAll(float s)
        {
            for (int i = 0; i < 64; i++) Refresh(s);
        }

        Chunk NewChunk()
        {
            var ch = new Chunk { go = new GameObject("RoadChunk") };
            ch.go.transform.SetParent(transform, false);
            ch.road = new Mesh { name = "Road" };
            ch.go.AddComponent<MeshFilter>().sharedMesh = ch.road;
            var rr = ch.go.AddComponent<MeshRenderer>();
            rr.sharedMaterials = new[] { roadMat, kerbMat, shoulderMat, railMat };
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; // rails cast; flat parts are cheap
            var sc = new GameObject("Scenery");
            sc.transform.SetParent(ch.go.transform, false);
            ch.scenery = new Mesh { name = "Scenery" };
            sc.AddComponent<MeshFilter>().sharedMesh = ch.scenery;
            var sr = sc.AddComponent<MeshRenderer>();
            sr.sharedMaterial = sceneryMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return ch;
        }

        Chunk BuildChunk(int index, int i0, int i1)
        {
            var ch = pool.Count > 0 ? pool.Pop() : NewChunk();
            ch.go.SetActive(true);
            BuildRoad(ch.road, i0, i1);
            BuildScenery(ch.scenery, index, i0, i1);
            return ch;
        }

        // ------------------------------------------------------------------ road
        readonly List<Vector3> rv = new List<Vector3>();
        readonly List<Vector3> rn = new List<Vector3>();
        readonly List<Vector2> ruv = new List<Vector2>();
        readonly List<int> tRoad = new List<int>(), tKerb = new List<int>(), tShoulder = new List<int>(), tRail = new List<int>();

        void BuildRoad(Mesh mesh, int i0, int i1)
        {
            rv.Clear(); rn.Clear(); ruv.Clear();
            tRoad.Clear(); tKerb.Clear(); tShoulder.Clear(); tRail.Clear();
            int n = i1 - i0 + 1;
            const int Cols = 8; // shoulder L, kerb outer L, kerb inner L, road L, road R, kerb inner R, kerb outer R, shoulder R
            for (int k = 0; k < n; k++)
            {
                var sm = track.Get(i0 + k);
                float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading); // left normal
                float h = sm.half, kw = kerbWidth, sw = shoulderWidth;
                float along = (i0 + k) * TrackPath.Spacing;
                Vector3 P(float lat, float y) => new Vector3(sm.x + nx * lat, y, sm.y + ny * lat);
                AddV(P(h + kw + sw, -0.01f), new Vector2(0f, along / 6f));
                AddV(P(h + kw, 0.025f), new Vector2(1f, along / 6f));
                AddV(P(h + kw, 0.025f), new Vector2(0f, along / 5f));
                AddV(P(h, 0.012f), new Vector2(1f, along / 5f));
                AddV(P(h, 0.012f), new Vector2(0f, along / 24f));
                AddV(P(-h, 0.012f), new Vector2(1f, along / 24f));
                AddV(P(-h, 0.012f), new Vector2(0f, along / 5f));
                AddV(P(-h - kw, 0.025f), new Vector2(1f, along / 5f));
                // right shoulder shares the kerb's outer edge position but needs its own uv
                if (k == n - 1) continue;
                var nextK = track.Get(i0 + k + 1).k;
                bool corner = Mathf.Abs(sm.k) > 1f / kerbRadius || Mathf.Abs(nextK) > 1f / kerbRadius;
                int a = k * Cols, c = a + Cols;
                Quad(tShoulder, a + 0, a + 1, c + 0, c + 1);
                Quad(corner ? tKerb : tShoulder, a + 2, a + 3, c + 2, c + 3);
                Quad(tRoad, a + 4, a + 5, c + 4, c + 5);
                Quad(corner ? tKerb : tShoulder, a + 6, a + 7, c + 6, c + 7);
            }
            // right shoulder strip (separate vertices: its uv runs the other way)
            int baseR = rv.Count;
            for (int k = 0; k < n; k++)
            {
                var sm = track.Get(i0 + k);
                float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading);
                float along = (i0 + k) * TrackPath.Spacing;
                Vector3 P(float lat, float y) => new Vector3(sm.x + nx * lat, y, sm.y + ny * lat);
                AddV(P(-sm.half - kerbWidth, 0.025f), new Vector2(0f, along / 6f));
                AddV(P(-sm.half - kerbWidth - shoulderWidth, -0.01f), new Vector2(1f, along / 6f));
                if (k < n - 1) Quad(tShoulder, baseR + k * 2, baseR + k * 2 + 1, baseR + k * 2 + 2, baseR + k * 2 + 3);
            }
            for (int i = 0; i < rv.Count; i++) rn.Add(Vector3.up);
            BuildRails(i0, i1);

            mesh.Clear();
            mesh.SetVertices(rv);
            mesh.SetNormals(rn);
            mesh.SetUVs(0, ruv);
            mesh.subMeshCount = 4;
            mesh.SetTriangles(tRoad, 0);
            mesh.SetTriangles(tKerb, 1);
            mesh.SetTriangles(tShoulder, 2);
            mesh.SetTriangles(tRail, 3);
            mesh.RecalculateBounds();
        }

        void AddV(Vector3 p, Vector2 uv) { rv.Add(p); ruv.Add(uv); }

        /// <summary>
        /// W-beam guardrail on the outside of corners: a two-sided steel band (0.45–0.8 m) on posts
        /// every 2 m. Normals are set per face so it shades like metal, not like the flat road.
        /// </summary>
        void BuildRails(int i0, int i1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int runStart = -1;
                for (int i = i0; i <= i1; i++)
                {
                    var sm = track.Get(i);
                    // outside of a left turn (k > 0) is the right side (side = -1) and vice versa
                    bool want = sm.k * -side > 1f / railRadius;
                    if (want && runStart < 0) runStart = i;
                    if ((!want || i == i1) && runStart >= 0)
                    {
                        int runEnd = want ? i : i - 1;
                        if (runEnd > runStart) RailRun(runStart, runEnd, side);
                        runStart = -1;
                    }
                }
            }
        }

        void RailRun(int a, int b, int side)
        {
            // side = +1 left, -1 right (lateral positive = left)
            for (int i = a; i < b; i++)
            {
                var s0 = track.Get(i); var s1 = track.Get(i + 1);
                float lat0 = side * (s0.half + kerbWidth + railOffset), lat1 = side * (s1.half + kerbWidth + railOffset);
                Vector3 P(TrackSample s, float lat, float y) => new Vector3(s.x - Mathf.Sin(s.heading) * lat, y, s.y + Mathf.Cos(s.heading) * lat);
                var outN0 = new Vector3(-Mathf.Sin(s0.heading), 0f, Mathf.Cos(s0.heading)) * side;
                // road-facing face (normal toward the road) and back face
                Panel(P(s0, lat0, 0.45f), P(s1, lat1, 0.45f), P(s0, lat0, 0.8f), P(s1, lat1, 0.8f), -outN0);
                Panel(P(s1, lat1, 0.45f), P(s0, lat0, 0.45f), P(s1, lat1, 0.8f), P(s0, lat0, 0.8f), outN0);
                // top lip
                Panel(P(s0, lat0, 0.8f), P(s1, lat1, 0.8f), P(s0, lat0 + side * 0.08f, 0.78f), P(s1, lat1 + side * 0.08f, 0.78f), Vector3.up);
                if ((i % 2) == 0) Post(P(s0, lat0 + side * 0.12f, 0f), s0.heading);
            }
        }

        /// <summary>Quad from a bottom edge (b0→b1) and top edge (t0→t1), facing <paramref name="normal"/>.</summary>
        void Panel(Vector3 b0, Vector3 b1, Vector3 t0, Vector3 t1, Vector3 normal)
        {
            int i = rv.Count;
            rv.Add(b0); rv.Add(b1); rv.Add(t0); rv.Add(t1);
            for (int k = 0; k < 4; k++) { rn.Add(normal); ruv.Add(Vector2.zero); }
            // pick the winding whose geometric normal agrees with the wanted normal
            var g = Vector3.Cross(t0 - b0, b1 - b0);
            if (Vector3.Dot(g, normal) >= 0f) { tRail.Add(i); tRail.Add(i + 2); tRail.Add(i + 1); tRail.Add(i + 1); tRail.Add(i + 2); tRail.Add(i + 3); }
            else { tRail.Add(i); tRail.Add(i + 1); tRail.Add(i + 2); tRail.Add(i + 1); tRail.Add(i + 3); tRail.Add(i + 2); }
        }

        void Post(Vector3 foot, float heading)
        {
            var f = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading)) * 0.06f;
            var l = new Vector3(-Mathf.Sin(heading), 0f, Mathf.Cos(heading)) * 0.06f;
            var up = Vector3.up * 0.78f;
            Vector3[] c = { foot - f - l, foot + f - l, foot + f + l, foot - f + l };
            for (int k = 0; k < 4; k++)
            {
                var p0 = c[k]; var p1 = c[(k + 1) % 4];
                var mid = (p0 + p1) * 0.5f - foot; mid.y = 0f;
                Panel(p0, p1, p0 + up, p1 + up, mid.normalized);
            }
        }

        /// <summary>Quad between two cross-sections; vertex a/b at the start, c/d at the end (left to right).</summary>
        static void Quad(List<int> t, int a, int b, int c, int d)
        {
            // winding so the face points up (Unity is clockwise-front when seen from above)
            t.Add(a); t.Add(c); t.Add(b);
            t.Add(b); t.Add(c); t.Add(d);
        }

        // ------------------------------------------------------------------ scenery
        void BuildScenery(Mesh mesh, int index, int i0, int i1)
        {
            batch.Clear();
            var rng = new System.Random(index * 7919 + 17);
            float len = (i1 - i0) * TrackPath.Spacing;
            for (int side = -1; side <= 1; side += 2)
            {
                int trees = Mathf.RoundToInt(treeDensity * len / 100f);
                for (int t = 0; t < trees; t++)
                {
                    float near = (float)rng.NextDouble();
                    // denser further out; a clear verge near the road
                    float lat = 9f + Mathf.Pow((float)rng.NextDouble(), 0.7f) * 55f;
                    bool pine = rng.NextDouble() < 0.55;
                    var proto = pine ? pines[rng.Next(pines.Length)] : broadleaves[rng.Next(broadleaves.Length)];
                    float sc = 0.8f + (float)rng.NextDouble() * 0.5f;
                    TryPlace(proto, i0, i1, side, lat, sc, rng, 0.85f + near * 0.3f);
                }
                int bushCount = Mathf.RoundToInt(len / 100f * 14f);
                for (int t = 0; t < bushCount; t++)
                    TryPlace(bushes[rng.Next(bushes.Length)], i0, i1, side, 5.5f + (float)rng.NextDouble() * 14f, 0.7f + (float)rng.NextDouble() * 0.7f, rng, 1f);
                int rockCount = Mathf.RoundToInt(len / 100f * 6f);
                for (int t = 0; t < rockCount; t++)
                    TryPlace(rocks[rng.Next(rocks.Length)], i0, i1, side, 5f + (float)rng.NextDouble() * 20f, 0.5f + (float)rng.NextDouble() * 1.2f, rng, 1f);
            }
            batch.Fill(mesh);
        }

        void TryPlace(SceneryKit.Proto proto, int i0, int i1, int side, float lateralBeyondEdge, float scale, System.Random rng, float heightScale)
        {
            int i = i0 + rng.Next(i1 - i0);
            var sm = track.Get(i);
            float lat = side * (sm.half + lateralBeyondEdge);
            float x = sm.x - Mathf.Sin(sm.heading) * lat, y = sm.y + Mathf.Cos(sm.heading) * lat;
            float clearance = proto.radius * scale + 3.5f;
            if (!ClearOfRoad(x, y, i, clearance)) return;
            var pos = new Vector3(x, 0f, y);
            batch.Add(proto, pos, (float)rng.NextDouble() * 360f, new Vector3(scale, scale * heightScale, scale));
        }

        /// <summary>True if (x, y) is at least <paramref name="clearance"/> beyond the road edge everywhere nearby.</summary>
        bool ClearOfRoad(float x, float y, int near, float clearance)
        {
            int from = Mathf.Max(track.BaseIndex, near - 400), to = Mathf.Min(track.EndIndex - 1, near + 400);
            for (int i = from; i <= to; i += 3)
            {
                var s = track.Get(i);
                float dx = x - s.x, dy = y - s.y, lim = s.half + kerbWidth + clearance;
                if (dx * dx + dy * dy < lim * lim) return false;
            }
            return true;
        }
    }
}
