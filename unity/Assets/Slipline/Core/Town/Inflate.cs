using System;

namespace Slipline.Core
{
    /// <summary>
    /// Unpacks raw deflate data (RFC 1951). Own code, because the system's version depends on native parts that not
    /// every platform's build has, and because this one writes straight into a reused buffer.
    /// </summary>
    public sealed class Inflate
    {
        const int Fast = 9, Longest = 15;

        /// <summary>Code table: the length is in the low 4 bits, the symbol above. Long codes are decoded bit by bit.</summary>
        sealed class Table
        {
            readonly ushort[] fast = new ushort[1 << Fast];
            readonly ushort[] count = new ushort[Longest + 1], symbol = new ushort[288];

            public Table Build(byte[] lengths, int from, int n)
            {
                Array.Clear(count, 0, count.Length);
                Array.Clear(fast, 0, fast.Length);
                for (int i = 0; i < n; i++) count[lengths[from + i]]++;
                count[0] = 0;
                var first = new int[Longest + 2]; var code = new int[Longest + 2];
                for (int l = 1; l <= Longest; l++) { first[l + 1] = first[l] + count[l]; code[l + 1] = (code[l] + count[l]) << 1; }
                for (int i = 0; i < n; i++)
                {
                    int l = lengths[from + i];
                    if (l == 0) continue;
                    symbol[first[l]++] = (ushort)i;
                    int c = code[l]++;
                    if (l > Fast) continue;
                    int r = 0;
                    for (int b = 0; b < l; b++) r |= ((c >> b) & 1) << (l - 1 - b); // codes are stored from the top bit on
                    for (; r < 1 << Fast; r += 1 << l) fast[r] = (ushort)(i << 4 | l);
                }
                return this;
            }

            public int Read(ref Bits b)
            {
                b.Fill();
                int e = fast[b.hold & ((1 << Fast) - 1)];
                if (e != 0) { b.Drop(e & 15); return e >> 4; }
                int code = 0, first = 0, index = 0;
                for (int l = 1; l <= Longest; l++)
                {
                    code |= b.Take(1);
                    int c = count[l];
                    if (code - c < first) return symbol[index + code - first];
                    index += c; first = (first + c) << 1; code <<= 1;
                }
                throw new FormatException("damaged data");
            }
        }

        struct Bits
        {
            public byte[] src; public int at, end; public uint hold; public int have;

            public void Fill()
            {
                while (have <= 24) { if (at < end) hold |= (uint)src[at] << have; at++; have += 8; }
            }
            public void Drop(int n) { hold >>= n; have -= n; }
            public int Take(int n)
            {
                if (have < n) Fill();
                int v = (int)(hold & ((1u << n) - 1)); Drop(n); return v;
            }
        }

        static readonly int[] LengthBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
        static readonly int[] LengthBits = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
        static readonly int[] DistBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
        static readonly int[] DistBits = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
        static readonly byte[] Order = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

        readonly Table literals = new Table(), distances = new Table(), lengthsOf = new Table();
        readonly byte[] lens = new byte[320];

        /// <summary>Unpacks <paramref name="size"/> bytes at <paramref name="at"/> into dst. Returns the unpacked size.</summary>
        public int Unpack(byte[] src, int at, int size, byte[] dst)
        {
            var b = new Bits { src = src, at = at, end = at + size };
            int o = 0;
            for (bool last = false; !last;)
            {
                last = b.Take(1) == 1;
                int kind = b.Take(2);
                if (kind == 0)
                {
                    b.Drop(b.have & 7);
                    int n = b.Take(16); b.Take(16);
                    while (n-- > 0) dst[o++] = (byte)b.Take(8);
                    continue;
                }
                if (kind == 1)
                {
                    for (int i = 0; i < 288; i++) lens[i] = (byte)(i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8);
                    for (int i = 0; i < 30; i++) lens[288 + i] = 5;
                    literals.Build(lens, 0, 288); distances.Build(lens, 288, 30);
                }
                else if (kind == 2)
                {
                    int nl = b.Take(5) + 257, nd = b.Take(5) + 1, nc = b.Take(4) + 4;
                    Array.Clear(lens, 0, 19);
                    for (int i = 0; i < nc; i++) lens[Order[i]] = (byte)b.Take(3);
                    lengthsOf.Build(lens, 0, 19);
                    for (int i = 0; i < nl + nd;)
                    {
                        int s = lengthsOf.Read(ref b);
                        if (s < 16) { lens[i++] = (byte)s; continue; }
                        byte v = 0; int n;
                        if (s == 16) { v = lens[i - 1]; n = 3 + b.Take(2); }
                        else n = s == 17 ? 3 + b.Take(3) : 11 + b.Take(7);
                        while (n-- > 0) lens[i++] = v;
                    }
                    literals.Build(lens, 0, nl); distances.Build(lens, nl, nd);
                }
                else throw new FormatException("damaged data");
                while (true)
                {
                    int s = literals.Read(ref b);
                    if (s < 256) { dst[o++] = (byte)s; continue; }
                    if (s == 256) break;
                    s -= 257;
                    int n = LengthBase[s] + b.Take(LengthBits[s]);
                    s = distances.Read(ref b);
                    int from = o - (DistBase[s] + b.Take(DistBits[s]));
                    if (from < 0) throw new FormatException("damaged data");
                    while (n-- > 0) dst[o++] = dst[from++];
                }
            }
            return o;
        }
    }
}
