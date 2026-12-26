using System;
using System.Collections.Generic;
using System.Text;

namespace Slipline.Core
{
    /// <summary>
    /// One material of a tile or model, unpacked: arrays with one entry per vertex, then the triangles. The arrays are
    /// used again for the next tile, so they can be longer than their contents.
    /// </summary>
    public sealed class TownPart
    {
        public int material, vertices, indices;
        /// <summary>Position in steps from the tile's origin (x east, y north, z up).</summary>
        public ushort[] x, y, z;
        /// <summary>Normal, ±127 = ±1.</summary>
        public sbyte[] nx, ny, nz;
        /// <summary>Texture coordinate, in the material's steps (<see cref="TownFile.UvStep"/>).</summary>
        public ushort[] u, v;
        /// <summary>Tint, and how much light from the sky reaches the place.</summary>
        public byte[] r, g, b, shade;
        public ushort[] triangles;
    }

    /// <summary>
    /// The town file written by tools/build-town (export.py describes the format): the lap to drive, metre by metre, and
    /// the world around it in tiles that are unpacked one at a time.
    /// </summary>
    public sealed class TownFile
    {
        public const int Version = 5;
        /// <summary>The materials, in the order of their numbers in the file. Barriers are painted with the atlas, too.</summary>
        public static readonly string[] Materials = { "asphalt", "paving", "grass", "atlas", "roof", "leaf", "barrier" };
        public static float UvStep(int material) => material == 3 || material == 6 ? 1f / 65535f : material == 5 ? 1f / 16384f : 1f / 640f;
        /// <summary>The first models are trees one metre high: detailed ones for beside the road, then simple ones.</summary>
        public const int TreeModels = 14;

        public struct Block
        {
            public float x, y, z, a, b;
            public int at, packed, size;
            /// <summary>Tiles: lowest and highest point. Models: metres per step and reach from their origin.</summary>
            public float Lowest => a; public float Highest => b;
            public float Step => a; public float Reach => b;
        }

        public struct Tree { public float x, y, z, height, turn; public byte model, r, g, b; }

        /// <summary>A barrier across the street the lap does not take this time. Shown from metre <c>from</c> to <c>to</c>.</summary>
        public struct Gate { public int model; public float x, y, z, yaw, from, to; }

        /// <summary>Side of a tile (m) and metres per position step in it.</summary>
        public const float TileSize = 128f, TileStep = 1f / 200f;

        public readonly int length;
        /// <summary>One lap of road, one sample per metre.</summary>
        public readonly TrackSample[] lap;
        public readonly float[] height;
        public readonly Block[] tiles, models;
        /// <summary>What can be seen beyond the town: a model of directions, not of places.</summary>
        public Block Horizon => models[models.Length - 1];
        public readonly Gate[] gates;
        public readonly string notes;
        /// <summary>Heights across the road (cm above its middle), <see cref="Across"/> of them per metre of road, right to left.</summary>
        public readonly sbyte[] profile;
        public readonly int across;
        public readonly float acrossStep;

        byte[] data;
        readonly Inflate inflate = new Inflate();
        readonly List<TownPart> pool = new List<TownPart>();
        byte[] buffer = new byte[1 << 16];
        int at;

        public TownFile(byte[] file)
        {
            data = file;
            if (Encoding.ASCII.GetString(data, 0, 4) != "TOWN") throw new FormatException("not a town file");
            at = 4;
            int version = Int();
            if (version != Version) throw new FormatException($"town file version {version}, expected {Version}");
            length = Int();
            int arrays = Int(), nTiles = Int(), nModels = Int(), nGates = Int();
            lap = new TrackSample[length];
            height = new float[length];
            for (int k = 0; k < arrays; k++)
            {
                string name = Encoding.ASCII.GetString(data, at, 16).TrimEnd('\0'); at += 16;
                for (int i = 0; i < length; i++) Set(ref lap[i], ref height[i], name, Float());
            }
            int text = Int();
            notes = Encoding.UTF8.GetString(data, at, text); at += text;
            tiles = new Block[nTiles]; models = new Block[nModels];
            for (int i = 0; i < nTiles; i++) tiles[i] = ReadBlock();
            for (int i = 0; i < nModels; i++) models[i] = ReadBlock();
            var side = ReadBlock();
            gates = new Gate[nGates];
            for (int i = 0; i < nGates; i++)
                gates[i] = new Gate { model = Int(), x = Float(), y = Float(), z = Float(), yaw = Float(), from = Float(), to = Float() };
            for (int i = 0; i < nTiles; i++) { tiles[i].at = at; at += tiles[i].packed; }
            for (int i = 0; i < nModels; i++) { models[i].at = at; at += models[i].packed; }
            side.at = at;
            across = (int)side.x; acrossStep = side.y;
            Open(side);
            profile = new sbyte[length * across];
            for (int j = 0; j < across; j++) { byte v = 0; for (int i = 0; i < length; i++) { v += buffer[at++]; profile[i * across + j] = (sbyte)v; } }
        }

        static void Set(ref TrackSample s, ref float height, string name, float v)
        {
            switch (name)
            {
                case "x": s.x = v; break;
                case "y": s.y = v; break;
                case "z": height = v; break;
                case "heading": s.heading = v; break;
                case "k": s.k = v; break;
                case "half": s.half = v; break;
                case "hardL": s.hardLeft = v; break;
                case "hardR": s.hardRight = v; break;
                case "roomL": s.roomLeft = v; break;
                case "roomR": s.roomRight = v; break;
                case "tallL": s.sightLeft = v; break;
                case "tallR": s.sightRight = v; break;
                default: throw new FormatException("unknown array " + name);
            }
        }

        Block ReadBlock() => new Block { x = Float(), y = Float(), z = Float(), a = Float(), b = Float(), packed = Int(), size = Int() };

        int Int() { int v = BitConverter.ToInt32(data, at); at += 4; return v; }
        float Float() { float v = BitConverter.ToSingle(data, at); at += 4; return v; }

        /// <summary>Lets go of the packed tiles once all of them have been unpacked.</summary>
        public void Close() { data = buffer = null; pool.Clear(); }

        /// <summary>Unpacks a block into the buffer and starts reading it.</summary>
        void Open(in Block b)
        {
            if (buffer.Length < b.size) buffer = new byte[Math.Max(b.size, buffer.Length * 2)];
            int n = inflate.Unpack(data, b.at, b.packed, buffer);
            if (n != b.size) throw new FormatException("damaged town file");
            at = 0;
        }

        /// <summary>Unpacks a tile or model: its materials (valid until the next call), and the trees standing on it.</summary>
        public TownPart[] Unpack(in Block block, out Tree[] trees)
        {
            Open(block);
            var parts = new TownPart[buffer[at++]];
            for (int k = 0; k < parts.Length; k++)
            {
                if (pool.Count == k) pool.Add(new TownPart());
                var p = parts[k] = pool[k];
                p.material = buffer[at++];
                p.vertices = BitConverter.ToInt32(buffer, at); p.indices = BitConverter.ToInt32(buffer, at + 4); at += 8;
                int n = p.vertices;
                Shorts(ref p.x, n); Shorts(ref p.y, n); Shorts(ref p.z, n);
                Signed(ref p.nx, n); Signed(ref p.ny, n); Signed(ref p.nz, n);
                Shorts(ref p.u, n); Shorts(ref p.v, n);
                Bytes(ref p.r, n); Bytes(ref p.g, n); Bytes(ref p.b, n); Bytes(ref p.shade, n);
                Shorts(ref p.triangles, p.indices);
            }
            trees = new Tree[BitConverter.ToInt32(buffer, at)]; at += 4;
            for (int i = 0; i < trees.Length; i++)
            {
                float F(int j) => BitConverter.ToSingle(buffer, at + 4 * j);
                trees[i] = new Tree { x = F(0), y = F(1), z = F(2), height = F(3), turn = F(4), model = buffer[at + 20], r = buffer[at + 21], g = buffer[at + 22], b = buffer[at + 23] };
                at += 24;
            }
            return parts;
        }

        static void Room<T>(ref T[] o, int n) { if (o == null || o.Length < n) o = new T[n + n / 2]; }

        // numbers are stored as differences to the one before: 16-bit ones zigzagged, all low bytes first
        void Shorts(ref ushort[] o, int n)
        {
            Room(ref o, n);
            int v = 0, high = at + n;
            for (int i = 0; i < n; i++) { int z = buffer[at + i] | buffer[high + i] << 8; v += (z >> 1) ^ -(z & 1); o[i] = (ushort)v; }
            at += 2 * n;
        }

        void Bytes(ref byte[] o, int n)
        {
            Room(ref o, n);
            byte v = 0;
            for (int i = 0; i < n; i++) o[i] = v += buffer[at + i];
            at += n;
        }

        void Signed(ref sbyte[] o, int n)
        {
            Room(ref o, n);
            byte v = 0;
            for (int i = 0; i < n; i++) { v += buffer[at + i]; o[i] = (sbyte)v; }
            at += n;
        }
    }
}
