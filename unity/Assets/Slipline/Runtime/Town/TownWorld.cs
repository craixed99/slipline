using System.Collections.Generic;
using System.Runtime.InteropServices;
using Slipline.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slipline
{
    /// <summary>
    /// The town around the road: ground, houses, gardens and trees from the file made by tools/build-town. It is built
    /// once and stays for all runs. The tiles near the car are built first, the others over the next seconds, so the
    /// game starts at once.
    ///
    /// Drawing is kept cheap for phones: a tile is two objects (ground, and everything that stands on it and casts a
    /// shadow) with one material per texture, a vertex takes 20 bytes, and nothing is worked out per frame except which
    /// barriers stand across the streets: they close the ones the lap does not take this time.
    /// </summary>
    public sealed class TownWorld : MonoBehaviour
    {
        public const string Folder = "Slipline/Town/";
        const int Atlas = 3, Leaf = 5;

        [Tooltip("Time per frame spent on building tiles that are further away (s).")]
        public float buildTime = 0.004f;

        public TownRoad Road { get; private set; }
        /// <summary>Who made the map data; has to be shown in the game.</summary>
        public string Notes => file.notes;
        /// <summary>Whether every tile has been built.</summary>
        public bool Complete => waiting.Count == 0;

        TownFile file;
        readonly Material[] materials = new Material[TownFile.Materials.Length];
        readonly List<int> waiting = new List<int>();
        readonly List<Vertex> vertices = new List<Vertex>(65536);
        readonly List<int> indices = new List<int>(131072);
        readonly List<Vector3Int> pieces = new List<Vector3Int>(); // material, first index, number of indices
        TreeModel[] treeModels;
        GameObject[] gates;
        Vector2 focus; // the tiles nearest to here are built next (simulation coordinates)

        /// <summary>A vertex as the graphics card gets it. Position: shares of 65535 steps, w = how much the wind moves it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Vertex
        {
            public ushort x, y, z, sway;
            public sbyte nx, ny, nz, nw;
            public byte r, g, b, shade;
            public ushort u, v;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.UNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.UNorm16, 2),
        };

        /// <summary>A tree one metre high, standing at the origin.</summary>
        class TreeModel
        {
            public class Part { public int material; public Vector3[] at, normal; public Vertex[] looks; public ushort[] triangles; }
            public Part[] parts;
        }

        public static TownWorld Create()
        {
            var world = new GameObject("Town").AddComponent<TownWorld>();
            world.Open();
            return world;
        }

        void Open()
        {
            var asset = Resources.Load<TextAsset>(Folder + "town");
            file = new TownFile(asset.bytes);
            Resources.UnloadAsset(asset);
            Road = new TownRoad(file);
            for (int i = 0; i < materials.Length; i++)
            {
                string name = TownFile.Materials[i], shader = name == "leaf" ? "TownLeaf" : name == "barrier" ? "TownBarrier" : "Town";
                var m = materials[i] = new Material(Resources.Load<Shader>(Folder + shader)) { name = "Town " + name };
                m.SetTexture("_BaseMap", Resources.Load<Texture2D>(Folder + (name == "barrier" ? "atlas" : name)));
                m.SetFloat("_UvScale", 65535f * TownFile.UvStep(i));
                // how much the surface shines: worn asphalt and roof tiles a little, walls and grass hardly
                m.SetFloat("_Shine", name == "asphalt" ? 0.5f : name == "roof" ? 0.35f : name == "atlas" || name == "barrier" ? 0.25f : 0.08f);
            }
            ReadTrees();
            for (int i = 0; i < file.tiles.Length; i++) waiting.Add(i);
            BuildGates();
            BuildHorizon();
        }

        void Update()
        {
            if (waiting.Count == 0) return;
            float until = Time.realtimeSinceStartup + buildTime;
            do BuildNext(Nearest(out _)); while (waiting.Count > 0 && Time.realtimeSinceStartup < until);
            if (waiting.Count == 0) { file.Close(); treeModels = null; }
        }

        /// <summary>Builds everything within a distance of a place on the lap before going on.</summary>
        public void BuildAround(float s, float metres)
        {
            LookFrom(s);
            while (waiting.Count > 0)
            {
                int k = Nearest(out float d);
                if (d > metres) break;
                BuildNext(k);
            }
        }

        /// <summary>Tells which part of the town matters now, and closes the streets that the lap does not take there.</summary>
        public void LookFrom(float s)
        {
            float at = Road.InLap(s);
            var p = file.lap[Mathf.Min((int)at, file.length - 1)];
            focus = new Vector2(p.x, p.y);
            for (int i = 0; i < gates.Length; i++)
            {
                var g = file.gates[i];
                bool closed = Road.InLap(at - g.from) <= Road.InLap(g.to - g.from);
                if (gates[i].activeSelf != closed) gates[i].SetActive(closed);
            }
        }

        void BuildNext(int k)
        {
            int tile = waiting[k];
            waiting.RemoveAt(k);
            Build(tile);
        }

        /// <summary>Which of the waiting tiles is nearest to the focus, and the distance to its edge.</summary>
        int Nearest(out float distance)
        {
            int best = 0; float least = float.MaxValue;
            const float half = TownFile.TileSize * 0.5f, middle = 64f + half; // a tile's origin lies 64 m outside of it
            for (int k = 0; k < waiting.Count; k++)
            {
                var t = file.tiles[waiting[k]];
                float dx = Mathf.Max(0f, Mathf.Abs(t.x + middle - focus.x) - half), dy = Mathf.Max(0f, Mathf.Abs(t.y + middle - focus.y) - half);
                float d = dx * dx + dy * dy;
                if (d < least) { least = d; best = k; }
            }
            distance = Mathf.Sqrt(least);
            return best;
        }

        // ------------------------------------------------------------------------------------
        // Building

        void Build(int i)
        {
            var t = file.tiles[i];
            var parts = file.Unpack(t, out var trees);
            var origin = new Vector3(t.x, t.z, t.y);
            Begin();
            foreach (var p in parts) if (p.material < Atlas) Add(p);
            Finish("Ground " + i, origin, TownFile.TileStep, false);
            Begin();
            for (int m = Atlas; m < materials.Length; m++)
            {
                int first = indices.Count;
                foreach (var p in parts) if (p.material == m) AddVertices(p);
                foreach (var tree in trees) Plant(tree, t, m);
                Piece(m, first);
            }
            Finish("Houses " + i, origin, TownFile.TileStep, true);
        }

        void Begin() { vertices.Clear(); indices.Clear(); pieces.Clear(); }

        void Piece(int material, int first) { if (indices.Count > first) pieces.Add(new Vector3Int(material, first, indices.Count - first)); }

        void Add(TownPart p)
        {
            int first = indices.Count;
            AddVertices(p);
            Piece(p.material, first);
        }

        // The file counts x east, y north, z up; Unity has y up. Swapping them turns the triangles round, too.
        void AddVertices(TownPart p)
        {
            int first = vertices.Count;
            for (int i = 0; i < p.vertices; i++)
                vertices.Add(new Vertex
                {
                    x = p.x[i], y = p.z[i], z = p.y[i],
                    nx = p.nx[i], ny = p.nz[i], nz = p.ny[i],
                    r = p.r[i], g = p.g[i], b = p.b[i], shade = p.shade[i],
                    u = p.u[i], v = p.v[i],
                });
            var t = p.triangles;
            for (int i = 0; i < p.indices; i += 3) { indices.Add(first + t[i]); indices.Add(first + t[i + 2]); indices.Add(first + t[i + 1]); }
        }

        void ReadTrees()
        {
            treeModels = new TreeModel[TownFile.TreeModels];
            for (int k = 0; k < treeModels.Length; k++)
            {
                var block = file.models[k];
                var parts = file.Unpack(block, out _);
                var model = treeModels[k] = new TreeModel { parts = new TreeModel.Part[parts.Length] };
                for (int j = 0; j < parts.Length; j++)
                {
                    var p = parts[j];
                    var q = model.parts[j] = new TreeModel.Part { material = p.material, at = new Vector3[p.vertices], normal = new Vector3[p.vertices], looks = new Vertex[p.vertices], triangles = new ushort[p.indices] };
                    for (int i = 0; i < p.vertices; i++)
                    {
                        q.at[i] = new Vector3(block.x + p.x[i] * block.Step, block.z + p.z[i] * block.Step, block.y + p.y[i] * block.Step);
                        q.normal[i] = new Vector3(p.nx[i], p.nz[i], p.ny[i]);
                        q.looks[i] = new Vertex { r = p.r[i], g = p.g[i], b = p.b[i], shade = p.shade[i], u = p.u[i], v = p.v[i] };
                    }
                    for (int i = 0; i < p.indices; i += 3) { q.triangles[i] = p.triangles[i]; q.triangles[i + 1] = p.triangles[i + 2]; q.triangles[i + 2] = p.triangles[i + 1]; }
                }
            }
        }

        /// <summary>Copies a tree into the tile it stands on (one material of it).</summary>
        void Plant(in TownFile.Tree t, in TownFile.Block tile, int material)
        {
            float c = Mathf.Cos(t.turn), s = Mathf.Sin(t.turn);
            const float steps = 1f / TownFile.TileStep;
            float x = (t.x - tile.x) * steps, y = (t.z - tile.z) * steps, z = (t.y - tile.y) * steps, size = t.height * steps;
            float wind = 65535f * Mathf.Min(1f, t.height / 12f);
            foreach (var p in treeModels[t.model].parts)
            {
                if (p.material != material) continue;
                int first = vertices.Count;
                bool leaf = material == Leaf;
                for (int i = 0; i < p.at.Length; i++)
                {
                    var a = p.at[i]; var n = p.normal[i]; var v = p.looks[i];
                    v.x = Step(x + (c * a.x - s * a.z) * size); v.y = Step(y + a.y * size); v.z = Step(z + (s * a.x + c * a.z) * size);
                    v.sway = Step(a.y * a.y * wind);
                    v.nx = (sbyte)(c * n.x - s * n.z); v.ny = (sbyte)n.y; v.nz = (sbyte)(s * n.x + c * n.z);
                    if (leaf) { v.r = (byte)(v.r * t.r / 255); v.g = (byte)(v.g * t.g / 255); v.b = (byte)(v.b * t.b / 255); }
                    vertices.Add(v);
                }
                foreach (var i in p.triangles) indices.Add(first + i);
            }
        }

        static ushort Step(float v) => (ushort)Mathf.Clamp(v, 0f, 65535f);

        /// <summary>Makes an object of what has been collected. step: metres per position step.</summary>
        GameObject Finish(string name, Vector3 origin, float step, bool shadows)
        {
            if (indices.Count == 0) return null;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = origin;
            go.transform.localScale = Vector3.one * (65535f * step);

            int nv = vertices.Count, ni = indices.Count;
            bool wide = nv > 65535;
            var all = Mesh.AllocateWritableMeshData(1);
            var data = all[0];
            data.SetVertexBufferParams(nv, Layout);
            var vb = data.GetVertexData<Vertex>();
            Vector3 lo = Vector3.one, hi = Vector3.zero;
            for (int i = 0; i < nv; i++)
            {
                var v = vertices[i];
                vb[i] = v;
                var p = new Vector3(v.x, v.y, v.z) / 65535f;
                lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
            }
            data.SetIndexBufferParams(ni, wide ? IndexFormat.UInt32 : IndexFormat.UInt16);
            if (wide) { var ib = data.GetIndexData<uint>(); for (int i = 0; i < ni; i++) ib[i] = (uint)indices[i]; }
            else { var ib = data.GetIndexData<ushort>(); for (int i = 0; i < ni; i++) ib[i] = (ushort)indices[i]; }
            var bounds = new Bounds();
            bounds.SetMinMax(lo, hi);
            if (shadows) bounds.Expand(0.8f / (65535f * step)); // the wind
            data.subMeshCount = pieces.Count;
            const MeshUpdateFlags quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
            var mats = new Material[pieces.Count];
            for (int k = 0; k < pieces.Count; k++)
            {
                data.SetSubMesh(k, new SubMeshDescriptor(pieces[k].y, pieces[k].z) { bounds = bounds, firstVertex = 0, vertexCount = nv }, quick);
                mats[k] = materials[pieces[k].x];
            }
            var mesh = new Mesh { name = name };
            Mesh.ApplyAndDisposeWritableMeshData(all, mesh, quick);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true); // the graphics card has it now

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            return go;
        }

        /// <summary>Hills and towers far beyond the town. The shader moves them along with the camera.</summary>
        void BuildHorizon()
        {
            var block = file.Horizon;
            Begin();
            foreach (var p in file.Unpack(block, out _)) Add(p);
            var go = Finish("Horizon", new Vector3(block.x, block.z, block.y), block.Step, false);
            go.GetComponent<MeshFilter>().sharedMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f); // always in view
            go.GetComponent<MeshRenderer>().sharedMaterial = new Material(Resources.Load<Shader>(Folder + "Horizon")) { name = "Horizon" };
        }

        void BuildGates()
        {
            gates = new GameObject[file.gates.Length];
            for (int i = 0; i < gates.Length; i++)
            {
                var g = file.gates[i];
                var block = file.models[g.model];
                var holder = gates[i] = new GameObject("Barrier " + i);
                holder.transform.SetParent(transform, false);
                holder.transform.SetPositionAndRotation(new Vector3(g.x, g.z, g.y), Quaternion.Euler(0f, -g.yaw * Mathf.Rad2Deg, 0f));
                Begin();
                foreach (var p in file.Unpack(block, out _)) Add(p);
                var go = Finish("Barrier", Vector3.zero, block.Step, true);
                go.transform.SetParent(holder.transform, false);
                go.transform.localPosition = new Vector3(block.x, block.z, block.y);
            }
        }
    }
}
