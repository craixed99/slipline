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
    /// on an endless road. Each chunk is two renderers: road (5 materials) and scenery (4 materials).
    ///
    /// Levels change the dressing: the city has raised pavements with granite kerbs, buildings, street
    /// lamps and trees; the downhill pass follows the road's height, falls away on both sides into a
    /// valley, with pines on the slopes and guardrails all the way. Materials are made once per level.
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
        LevelId level;
        bool city, hill, park;
        PillarField pillars;
        SceneryKit.Proto pillarProto, arrowProto, ceilingLight;
        Transform ceiling;
        public const float CeilingHeight = 7f;
        Material terrainMat;
        Material[] sceneryMats;
        SceneryKit.Proto lamp;
        static readonly Dictionary<LevelId, Material[]> matCache = new Dictionary<LevelId, Material[]>();
        readonly Dictionary<int, Chunk> chunks = new Dictionary<int, Chunk>();
        readonly Stack<Chunk> pool = new Stack<Chunk>();
        Material roadMat, kerbMat, shoulderMat, railMat, sceneryMat;
        Transform ground;
        SceneryKit.Proto[] pines, broadleaves, bushes, rocks;
        readonly SceneryKit.Batch batch = new SceneryKit.Batch(), lights = new SceneryKit.Batch();
        static Material lightMat; // car park lamps: they glow and cast no shadow

        class Chunk
        {
            public GameObject go;
            public Mesh road, scenery, lights;
        }

        public void Init(TrackPath track, Transform follow, LevelId level = LevelId.Countryside, PillarField pillars = null)
        {
            this.track = track; this.follow = follow; this.level = level; this.pillars = pillars;
            city = level == LevelId.City; hill = level == LevelId.Downhill; park = level == LevelId.CarPark;
            if (park) { kerbWidth = 0.01f; shoulderWidth = 6.5f; railOffset = 6.9f; }
            if (city) { kerbWidth = 0.35f; shoulderWidth = 4f; }
            if (hill) treeDensity = 34f;

            // materials: road, kerb, shoulder, rail, terrain, ground, then scenery (palette + 3 facades)
            if (!matCache.TryGetValue(level, out var m))
            {
                float width = track.Get(track.BaseIndex).half * 2f;
                var palette = MaterialLibrary.Lit(Color.white, 0.12f, 0f, ProceduralTextures.Palette(SceneryKit.Colors));
                var grassTex = ProceduralTextures.Grass();
                var groundMat = park ? MaterialLibrary.Lit(Color.white, 0.25f, 0f, ProceduralTextures.CarParkFloor())
                    : MaterialLibrary.Lit(Color.white, city ? 0.15f : 0.06f, 0f, city ? ProceduralTextures.CityGround() : grassTex);
                groundMat.mainTextureScale = new Vector2(1200f / GrassTile, 1200f / GrassTile);
                m = new[]
                {
                    // car park: no road at all, the aisle is the same bare concrete as the rest of the deck
                    park ? MaterialLibrary.Lit(Color.white, 0.25f, 0f, ProceduralTextures.CarParkFloor())
                         : MaterialLibrary.Lit(Color.white, 0.22f, 0f, ProceduralTextures.Road(width)),
                    city ? MaterialLibrary.Lit(Color.white, 0.2f, 0f, ProceduralTextures.CityKerb()) : MaterialLibrary.Lit(Color.white, 0.35f, 0f, ProceduralTextures.Kerb()),
                    park ? MaterialLibrary.Lit(Color.white, 0.3f, 0f, ProceduralTextures.ParkingBay())
                    : city ? MaterialLibrary.Lit(Color.white, 0.12f, 0f, ProceduralTextures.Sidewalk()) : MaterialLibrary.Lit(Color.white, 0.08f, 0f, ProceduralTextures.Shoulder()),
                    park ? MaterialLibrary.Lit(new Color(0.58f, 0.58f, 0.56f), 0.15f, 0f) // concrete barrier
                         : MaterialLibrary.Lit(new Color(0.72f, 0.74f, 0.77f), 0.62f, 0.75f),
                    MaterialLibrary.Lit(Color.white, 0.06f, 0f, grassTex),
                    groundMat,
                    palette,
                    MaterialLibrary.Lit(Color.white, 0.3f, 0f, ProceduralTextures.Facade(0)),
                    MaterialLibrary.Lit(Color.white, 0.45f, 0f, ProceduralTextures.Facade(1)),
                    MaterialLibrary.Lit(Color.white, 0.25f, 0f, ProceduralTextures.Facade(2)),
                };
                matCache[level] = m;
            }
            roadMat = m[0]; kerbMat = m[1]; shoulderMat = m[2]; railMat = m[3]; terrainMat = m[4];
            sceneryMat = m[6];
            sceneryMats = new[] { m[6], m[7], m[8], m[9] };

            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Destroy(g.GetComponent<Collider>());
            g.name = "Ground";
            ground = g.transform;
            ground.SetParent(transform, false);
            ground.localScale = new Vector3(120f, 1f, 120f); // 1.2 km square
            var gr = g.GetComponent<MeshRenderer>();
            gr.sharedMaterial = m[5];
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            pines = new[] { SceneryKit.Pine(1), SceneryKit.Pine(2), SceneryKit.Pine(3) };
            broadleaves = new[] { SceneryKit.Broadleaf(4, false), SceneryKit.Broadleaf(5, false), SceneryKit.Broadleaf(6, true) };
            bushes = new[] { SceneryKit.Bush(7), SceneryKit.Bush(8) };
            rocks = new[] { SceneryKit.Rock(9), SceneryKit.Rock(10), SceneryKit.Rock(11) };
            lamp = SceneryKit.StreetLamp();
            if (park)
            {
                pillarProto = SceneryKit.CarParkPillar(CeilingHeight);
                arrowProto = SceneryKit.FloorArrow();
                ceilingLight = SceneryKit.CeilingLight(CeilingHeight);
                // the ceiling: the floor plane turned upside down, darker
                var c = GameObject.CreatePrimitive(PrimitiveType.Plane);
                Destroy(c.GetComponent<Collider>());
                c.name = "Ceiling";
                ceiling = c.transform;
                ceiling.SetParent(transform, false);
                ceiling.localScale = new Vector3(120f, 1f, 120f);
                ceiling.rotation = Quaternion.Euler(180f, 0f, 0f);
                var cr = c.GetComponent<MeshRenderer>();
                var cm = new Material(m[5]) { color = new Color(0.55f, 0.55f, 0.58f) };
                cr.sharedMaterial = cm;
                cr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void OnDestroy()
        {
            // meshes made with new Mesh() are not freed with their GameObjects
            foreach (var ch in chunks.Values) { Destroy(ch.road); Destroy(ch.scenery); Destroy(ch.lights); }
            foreach (var ch in pool) { Destroy(ch.road); Destroy(ch.scenery); Destroy(ch.lights); }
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
                // downhill: a valley floor far below the road
                float gy = hill ? p.y - 48f : -0.02f;
                ground.position = new Vector3(Mathf.Round(p.x / GrassTile) * GrassTile, gy, Mathf.Round(p.z / GrassTile) * GrassTile);
                if (ceiling != null) ceiling.position = new Vector3(ground.position.x, CeilingHeight, ground.position.z);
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
            rr.sharedMaterials = new[] { roadMat, kerbMat, shoulderMat, railMat, terrainMat };
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; // rails cast; flat parts are cheap
            var sc = new GameObject("Scenery");
            sc.transform.SetParent(ch.go.transform, false);
            ch.scenery = new Mesh { name = "Scenery" };
            sc.AddComponent<MeshFilter>().sharedMesh = ch.scenery;
            var sr = sc.AddComponent<MeshRenderer>();
            sr.sharedMaterials = sceneryMats;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (park)
            {
                if (lightMat == null) lightMat = MaterialLibrary.Emissive(new Color(0.95f, 0.98f, 1f), 1.7f);
                var li = new GameObject("Ceiling lights");
                li.transform.SetParent(ch.go.transform, false);
                ch.lights = new Mesh { name = "Ceiling lights" };
                li.AddComponent<MeshFilter>().sharedMesh = ch.lights;
                var lr = li.AddComponent<MeshRenderer>();
                lr.sharedMaterial = lightMat;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
            }
            return ch;
        }

        Chunk BuildChunk(int index, int i0, int i1)
        {
            var ch = pool.Count > 0 ? pool.Pop() : NewChunk();
            ch.go.SetActive(true);
            BuildRoad(ch.road, i0, i1);
            BuildScenery(ch.scenery, index, i0, i1);
            if (park) { lights.Fill(ch.lights); lights.Clear(); }
            return ch;
        }

        // ------------------------------------------------------------------ road
        readonly List<Vector3> rv = new List<Vector3>();
        readonly List<Vector3> rn = new List<Vector3>();
        readonly List<Vector2> ruv = new List<Vector2>();
        readonly List<int> tRoad = new List<int>(), tKerb = new List<int>(), tShoulder = new List<int>(), tRail = new List<int>(), tTerrain = new List<int>();

        // downhill slopes: distance beyond the shoulder (m) and how far the ground has fallen there
        static readonly float[] SkirtD = { 0f, 5f, 14f, 28f, 48f, 80f };
        static readonly float[] SkirtDrop = { 0.06f, 1.4f, 5f, 12f, 25f, 58f };

        static float Drop(float d)
        {
            if (d <= 0f) return SkirtDrop[0];
            for (int j = 1; j < SkirtD.Length; j++)
                if (d <= SkirtD[j]) return Mathf.Lerp(SkirtDrop[j - 1], SkirtDrop[j], (d - SkirtD[j - 1]) / (SkirtD[j] - SkirtD[j - 1]));
            return SkirtDrop[SkirtDrop.Length - 1];
        }

        /// <summary>Ground height at a lateral distance beyond the road edge, near sample i.</summary>
        float GroundZ(int i, float beyondEdge)
        {
            float z = track.Z(i * TrackPath.Spacing);
            return hill ? z - Drop(beyondEdge - kerbWidth - shoulderWidth) : z;
        }

        // The road begins this far behind the course (m): the car starts near the first sample, and the camera
        // sees the ground behind it.
        const float LeadIn = 20f;

        /// <summary>Distance along the course of road row i; the first row is the start of the lead-in.</summary>
        static float Along(int i) => i == 0 ? -LeadIn : i * TrackPath.Spacing;

        /// <summary>Track sample of road row i, with the first row moved straight back by the lead-in.</summary>
        TrackSample Row(int i)
        {
            var sm = track.Get(i);
            if (i == 0) { sm.x -= Mathf.Cos(sm.heading) * LeadIn; sm.y -= Mathf.Sin(sm.heading) * LeadIn; }
            return sm;
        }

        void BuildRoad(Mesh mesh, int i0, int i1)
        {
            rv.Clear(); rn.Clear(); ruv.Clear();
            tRoad.Clear(); tKerb.Clear(); tShoulder.Clear(); tRail.Clear(); tTerrain.Clear();
            int n = i1 - i0 + 1;
            float kerbTop = city ? 0.15f : 0.025f, outer = city ? 0.15f : -0.01f;
            const int Cols = 8; // shoulder L, kerb outer L, kerb inner L, road L, road R, kerb inner R, kerb outer R, shoulder R
            for (int k = 0; k < n; k++)
            {
                var sm = Row(i0 + k);
                float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading); // left normal
                float h = sm.half, kw = kerbWidth, sw = shoulderWidth;
                float along = Along(i0 + k);
                float z = track.Z(Mathf.Max(0f, along));
                Vector3 P(float lat, float y) => new Vector3(sm.x + nx * lat, y + z, sm.y + ny * lat);
                float su = city ? sw / 3f : 1f; // pavement slabs keep their size
                float sv = park ? along / 5f : along / 6f;
                AddV(P(h + kw + sw, outer), new Vector2(park ? 1f : 0f, sv));
                AddV(P(h + kw, kerbTop), new Vector2(park ? 0f : su, sv));
                AddV(P(h + kw, kerbTop), new Vector2(0f, along / 5f));
                AddV(P(h, 0.012f), new Vector2(1f, along / 5f));
                float ru = park ? 2f * h / 12f : 1f, rvv = park ? along / 12f : along / 24f;
                AddV(P(h, 0.012f), new Vector2(0f, rvv));
                AddV(P(-h, 0.012f), new Vector2(ru, rvv));
                AddV(P(-h, 0.012f), new Vector2(0f, along / 5f));
                AddV(P(-h - kw, kerbTop), new Vector2(1f, along / 5f));
                // right shoulder shares the kerb's outer edge position but needs its own uv
                if (k == n - 1) continue;
                var nextK = track.Get(i0 + k + 1).k;
                bool corner = !park && (city || Mathf.Abs(sm.k) > 1f / kerbRadius || Mathf.Abs(nextK) > 1f / kerbRadius);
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
                var sm = Row(i0 + k);
                float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading);
                float along = Along(i0 + k);
                float z = track.Z(Mathf.Max(0f, along));
                Vector3 P(float lat, float y) => new Vector3(sm.x + nx * lat, y + z, sm.y + ny * lat);
                float sv = park ? along / 5f : along / 6f;
                AddV(P(-sm.half - kerbWidth, kerbTop), new Vector2(0f, sv));
                AddV(P(-sm.half - kerbWidth - shoulderWidth, outer), new Vector2(city ? shoulderWidth / 3f : 1f, sv));
                if (k < n - 1) Quad(tShoulder, baseR + k * 2, baseR + k * 2 + 1, baseR + k * 2 + 2, baseR + k * 2 + 3);
            }
            for (int i = 0; i < rv.Count; i++) rn.Add(Vector3.up);
            if (hill) BuildSlopes(i0, i1);
            BuildRails(i0, i1);

            mesh.Clear();
            mesh.SetVertices(rv);
            mesh.SetNormals(rn);
            mesh.SetUVs(0, ruv);
            mesh.subMeshCount = 5;
            mesh.SetTriangles(tRoad, 0);
            mesh.SetTriangles(tKerb, 1);
            mesh.SetTriangles(tShoulder, 2);
            mesh.SetTriangles(tRail, 3);
            mesh.SetTriangles(tTerrain, 4);
            mesh.RecalculateBounds();
        }

        void AddV(Vector3 p, Vector2 uv) { rv.Add(p); ruv.Add(uv); }

        /// <summary>
        /// Downhill: the ground falls away from the shoulders on both sides (grass, world-mapped uv),
        /// down to below the valley floor. Falling away means it never rises over another part of the road.
        /// </summary>
        void BuildSlopes(int i0, int i1)
        {
            int n = i1 - i0 + 1, cols = SkirtD.Length;
            for (int side = -1; side <= 1; side += 2)
            {
                int b = rv.Count;
                for (int k = 0; k < n; k++)
                {
                    var sm = Row(i0 + k);
                    float nx = -Mathf.Sin(sm.heading) * side, ny = Mathf.Cos(sm.heading) * side; // outward
                    float z = track.Z((i0 + k) * TrackPath.Spacing);
                    float l0 = sm.half + kerbWidth + shoulderWidth;
                    for (int j = 0; j < cols; j++)
                    {
                        float lat = l0 + SkirtD[j];
                        var p = new Vector3(sm.x + nx * lat, z - SkirtDrop[j], sm.y + ny * lat);
                        rv.Add(p);
                        ruv.Add(new Vector2(p.x / GrassTile, p.z / GrassTile));
                        int ja = Mathf.Max(0, j - 1), jb = Mathf.Min(cols - 1, j + 1);
                        float slope = (SkirtDrop[jb] - SkirtDrop[ja]) / Mathf.Max(0.1f, SkirtD[jb] - SkirtD[ja]);
                        rn.Add(new Vector3(nx * slope, 1f, ny * slope).normalized);
                    }
                }
                for (int k = 0; k < n - 1; k++)
                    for (int j = 0; j < cols - 1; j++)
                    {
                        int a = b + k * cols + j, c = a + cols;
                        UpQuad(tTerrain, a, a + 1, c, c + 1);
                    }
            }
        }

        /// <summary>Two triangles over a quad (a, b at one end; c, d at the other), wound to face up.</summary>
        void UpQuad(List<int> t, int a, int b, int c, int d)
        {
            var g = Vector3.Cross(rv[c] - rv[a], rv[b] - rv[a]);
            if (g.y >= 0f) { t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
            else { t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c); }
        }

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
                    bool want = hill || park || (!city && sm.k * -side > 1f / railRadius);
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
                var s0 = Row(i); var s1 = Row(i + 1);
                float z0 = track.Z(i * TrackPath.Spacing), z1 = track.Z((i + 1) * TrackPath.Spacing);
                float lat0 = side * (s0.half + kerbWidth + railOffset), lat1 = side * (s1.half + kerbWidth + railOffset);
                Vector3 P0(float lat, float y) => new Vector3(s0.x - Mathf.Sin(s0.heading) * lat, y + z0, s0.y + Mathf.Cos(s0.heading) * lat);
                Vector3 P1(float lat, float y) => new Vector3(s1.x - Mathf.Sin(s1.heading) * lat, y + z1, s1.y + Mathf.Cos(s1.heading) * lat);
                var outN0 = new Vector3(-Mathf.Sin(s0.heading), 0f, Mathf.Cos(s0.heading)) * side;
                // road-facing face (normal toward the road) and back face
                Panel(P0(lat0, 0.45f), P1(lat1, 0.45f), P0(lat0, 0.8f), P1(lat1, 0.8f), -outN0);
                Panel(P1(lat1, 0.45f), P0(lat0, 0.45f), P1(lat1, 0.8f), P0(lat0, 0.8f), outN0);
                // top lip
                Panel(P0(lat0, 0.8f), P1(lat1, 0.8f), P0(lat0 + side * 0.08f, 0.78f), P1(lat1 + side * 0.08f, 0.78f), Vector3.up);
                if ((i % 2) == 0) Post(P0(lat0 + side * 0.12f, hill ? -0.4f : 0f), s0.heading);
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
            if (city || park)
            {
                if (city) BuildCity(i0, i1, rng); else BuildCarPark(i0, i1);
                batch.Fill(mesh);
                return;
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int trees = Mathf.RoundToInt(treeDensity * len / 100f);
                for (int t = 0; t < trees; t++)
                {
                    float near = (float)rng.NextDouble();
                    // denser further out; a clear verge near the road
                    float lat = 9f + Mathf.Pow((float)rng.NextDouble(), 0.7f) * 55f;
                    bool pine = rng.NextDouble() < (hill ? 0.88 : 0.55);
                    var proto = pine ? pines[rng.Next(pines.Length)] : broadleaves[rng.Next(broadleaves.Length)];
                    float sc = 0.8f + (float)rng.NextDouble() * 0.5f;
                    TryPlace(proto, i0, i1, side, lat, sc, rng, 0.85f + near * 0.3f);
                }
                int bushCount = Mathf.RoundToInt(len / 100f * 14f);
                for (int t = 0; t < bushCount; t++)
                    TryPlace(bushes[rng.Next(bushes.Length)], i0, i1, side, 5.5f + (float)rng.NextDouble() * 14f, 0.7f + (float)rng.NextDouble() * 0.7f, rng, 1f);
                int rockCount = Mathf.RoundToInt(len / 100f * (hill ? 12f : 6f));
                for (int t = 0; t < rockCount; t++)
                    TryPlace(rocks[rng.Next(rocks.Length)], i0, i1, side, 5f + (float)rng.NextDouble() * 20f, (0.5f + (float)rng.NextDouble() * 1.2f) * (hill ? 1.6f : 1f), rng, 1f);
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
            var pos = new Vector3(x, GroundZ(i, lateralBeyondEdge) - (hill ? 0.3f : 0f), y);
            batch.Add(proto, pos, (float)rng.NextDouble() * 360f, new Vector3(scale, scale * heightScale, scale));
        }

        /// <summary>
        /// City blocks along both sides: a row of buildings (10–22 m wide, 3 to 14 floors) behind the
        /// pavement, street lamps with arms over the road, and trees behind the pavement between them.
        /// Every footprint is checked against all nearby road, so corners and hairpins stay open.
        /// </summary>
        void BuildCity(int i0, int i1, System.Random rng)
        {
            float edge = kerbWidth + shoulderWidth;
            for (int side = -1; side <= 1; side += 2)
            {
                int cursor = i0 + rng.Next(0, 6);
                while (cursor < i1)
                {
                    float width = 10f + (float)rng.NextDouble() * 12f, depth = 12f + (float)rng.NextDouble() * 12f;
                    float floors = 3f + Mathf.Floor(Mathf.Pow((float)rng.NextDouble(), 1.6f) * 12f);
                    float setback = 2.2f + (float)rng.NextDouble() * 2f; // room for the camera, which swings out in a drift
                    int ci = Mathf.Min(i1 - 1, cursor + (int)(width * 0.5f));
                    var sm = track.Get(ci);
                    float lat = side * (sm.half + edge + setback + depth * 0.5f);
                    float nx = -Mathf.Sin(sm.heading), ny = Mathf.Cos(sm.heading), fx = Mathf.Cos(sm.heading), fy = Mathf.Sin(sm.heading);
                    float cx = sm.x + nx * lat, cy = sm.y + ny * lat;
                    bool clear = ClearOfRoad(cx, cy, ci, shoulderWidth + depth * 0.5f);
                    for (int c = 0; c < 4 && clear; c++)
                    {
                        float ax = (c & 1) == 0 ? -0.5f : 0.5f, ay = (c & 2) == 0 ? -0.5f : 0.5f;
                        float px = cx + fx * ax * width + nx * ay * depth, py = cy + fy * ax * width + ny * ay * depth;
                        clear = ClearOfRoad(px, py, ci, shoulderWidth + 0.4f);
                    }
                    if (clear)
                        batch.Building(new Vector3(cx, 0f, cy), -sm.heading * Mathf.Rad2Deg, width, depth, floors * 3.3f + 1f, rng.Next(SceneryKit.Batch.Facades));
                    cursor += Mathf.Max(4, (int)(width + 1f + (float)rng.NextDouble() * 3f));
                }

                // lamps every 30 m, staggered between the sides; trees halfway between lamps
                for (int i = i0 + (side > 0 ? 3 : 18); i < i1; i += 30)
                {
                    var sm = track.Get(i);
                    float lat = side * (sm.half + kerbWidth + shoulderWidth - 0.45f); // at the back of the pavement
                    float x = sm.x - Mathf.Sin(sm.heading) * lat, y = sm.y + Mathf.Cos(sm.heading) * lat;
                    if (!ClearOfRoad(x, y, i, 0.2f)) continue;
                    // arm (+x) toward the road
                    float yaw = Mathf.Atan2(side * Mathf.Cos(sm.heading), side * Mathf.Sin(sm.heading)) * Mathf.Rad2Deg;
                    batch.Add(lamp, new Vector3(x, 0.15f, y), yaw, Vector3.one);
                }
                for (int i = i0 + (side > 0 ? 18 : 3); i < i1; i += 30)
                {
                    var sm = track.Get(i);
                    float lat = side * (sm.half + kerbWidth + shoulderWidth + 1.2f); // behind the pavement: crowns are at camera height
                    float x = sm.x - Mathf.Sin(sm.heading) * lat, y = sm.y + Mathf.Cos(sm.heading) * lat;
                    if (!ClearOfRoad(x, y, i, 1.6f)) continue;
                    batch.Add(broadleaves[rng.Next(broadleaves.Length)], new Vector3(x, 0f, y), (float)rng.NextDouble() * 360f, new Vector3(0.55f, 0.6f, 0.55f));
                }
            }
        }

        /// <summary>
        /// Car park: the pillars (the same ones the run checks for hits), painted arrows down the lane, and
        /// ceiling light strips over the lane and the bays.
        /// </summary>
        void BuildCarPark(int i0, int i1)
        {
            if (pillars != null)
            {
                pillars.Ensure(i1 * TrackPath.Spacing + 1f);
                foreach (var pl in pillars.All)
                {
                    if (pl.s < i0 * TrackPath.Spacing || pl.s >= i1 * TrackPath.Spacing) continue;
                    var sm = track.Get(Mathf.Clamp((int)pl.s, track.BaseIndex, track.EndIndex - 1));
                    batch.Add(pillarProto, new Vector3(pl.x, 0f, pl.y), -sm.heading * Mathf.Rad2Deg, Vector3.one);
                }
            }
            for (int i = i0; i < i1; i++)
            {
                var sm = track.Get(i);
                float yaw = -sm.heading * Mathf.Rad2Deg;
                if (i % 24 == 6) batch.Add(arrowProto, new Vector3(sm.x, 0f, sm.y), yaw, Vector3.one);
                if (i % 10 == 0)
                    for (int j = -1; j <= 1; j++)
                    {
                        float lat = j * (sm.half + 3.5f);
                        float x = sm.x - Mathf.Sin(sm.heading) * lat, y = sm.y + Mathf.Cos(sm.heading) * lat;
                        lights.Add(ceilingLight, new Vector3(x, 0f, y), yaw, Vector3.one);
                    }
            }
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
