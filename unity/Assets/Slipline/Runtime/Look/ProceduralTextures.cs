using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Surface textures generated at startup (no image files to license or ship): asphalt with painted
    /// lines, kerbs, gravel shoulders, grass, the scenery colour palette and the soft smoke puff.
    /// All are made once and shared; sizes are kept small for mobile memory.
    /// </summary>
    public static class ProceduralTextures
    {
        // ---------------------------------------------------------------- noise
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 362437);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Tileable value noise: integer lattice wrapped at <paramref name="period"/> cells.</summary>
        static float Value(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Tileable fractal noise in [0,1] over a texture of size w×h (u,v in pixels).</summary>
        static float Fbm(float u, float v, int w, int h, int baseCells, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int cellsX = baseCells, cellsY = Mathf.Max(1, baseCells * h / w);
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(u / w * cellsX, v / h * cellsY, cellsX, seed + o * 17) ;
                norm += amp; amp *= 0.5f; cellsX *= 2; cellsY *= 2;
            }
            return sum / norm;
        }

        static Texture2D Make(int w, int h, bool mips, int aniso, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, mips) { wrapMode = wrap, anisoLevel = aniso, filterMode = FilterMode.Trilinear };
        }

        static Color32 C(Color c) => c;

        // ---------------------------------------------------------------- road
        static readonly float[] TyreTracks = { 0.17f, 0.33f, 0.67f, 0.83f };

        /// <summary>
        /// Asphalt for the full road width (u = 0 left edge → 1 right edge) and 24 m of length per tile:
        /// fine aggregate, darker patches and tyre tracks, solid edge lines and a dashed centre line.
        /// </summary>
        public static Texture2D Road(float roadWidth)
        {
            const int w = 256, h = 512; // 24 m per tile
            var tex = Make(w, h, true, 8);
            var px = new Color32[w * h];
            float pxPerM = w / roadWidth;
            float lineW = 0.14f * pxPerM, lineIn = 0.32f * pxPerM;
            for (int y = 0; y < h; y++)
            {
                float metres = y / (float)h * 24f;
                for (int x = 0; x < w; x++)
                {
                    float grain = Hash(x, y, 11);
                    float mid = Fbm(x, y, w, h, 8, 4, 3);
                    float big = Fbm(x, y, w, h, 2, 2, 7);
                    float u = x / (float)w;
                    // worn tyre tracks around 25% and 75% of the width (both lanes)
                    float track = 0f;
                    foreach (float c in TyreTracks)
                        track += Mathf.Exp(-Mathf.Pow((u - c) / 0.045f, 2f));
                    float g = 0.235f + (grain - 0.5f) * 0.07f + (mid - 0.5f) * 0.06f + (big - 0.5f) * 0.05f - track * 0.03f;
                    // sparse light stones
                    if (grain > 0.985f) g += 0.08f;
                    var col = new Color(g * 0.98f, g, g * 1.04f, 1f);

                    float dl = Mathf.Abs(x - lineIn), dr = Mathf.Abs(x - (w - 1 - lineIn));
                    float centre = Mathf.Abs(x - (w - 1) * 0.5f);
                    bool dash = (metres % 12f) < 4.5f;
                    float paint = 0f;
                    if (dl < lineW * 0.5f || dr < lineW * 0.5f) paint = 1f;
                    else if (dash && centre < lineW * 0.45f) paint = 1f;
                    if (paint > 0f)
                    {
                        float worn = 0.82f + 0.18f * mid - (grain > 0.93f ? 0.25f : 0f);
                        col = Color.Lerp(col, new Color(0.86f, 0.86f, 0.83f), worn);
                    }
                    px[y * w + x] = C(col);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Red/white kerb blocks (u across, v along: one red and one white block per tile).</summary>
        public static Texture2D Kerb()
        {
            const int w = 32, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool red = y < h / 2;
                    var c = red ? new Color(0.74f, 0.1f, 0.1f) : new Color(0.9f, 0.9f, 0.88f);
                    float edgeY = Mathf.Min(y % (h / 2), h / 2 - 1 - y % (h / 2));
                    float bevel = Mathf.Clamp01(edgeY / 2.5f) * 0.12f + 0.88f; // dark seam between blocks
                    float across = Mathf.Lerp(0.82f, 1.05f, Mathf.Sin(x / (float)(w - 1) * Mathf.PI)); // rounded top
                    float n = 0.96f + Hash(x, y, 5) * 0.06f;
                    px[y * w + x] = C(c * (bevel * across * n));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Gravel and packed dirt for the shoulders.</summary>
        public static Texture2D Shoulder()
        {
            const int w = 128, h = 128;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = Fbm(x, y, w, h, 6, 4, 21), s = Hash(x, y, 9);
                    Color dirt = new Color(0.43f, 0.39f, 0.32f), stone = new Color(0.56f, 0.55f, 0.52f);
                    var c = Color.Lerp(dirt, stone, Mathf.Clamp01(n * 1.3f - 0.2f)) * (0.85f + s * 0.25f);
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Grass: two greens and dry patches at several scales, tileable (12 m per tile).</summary>
        public static Texture2D Grass()
        {
            const int w = 256, h = 256;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            var dark = new Color(0.16f, 0.3f, 0.1f);
            var light = new Color(0.36f, 0.52f, 0.2f);
            var dry = new Color(0.52f, 0.5f, 0.28f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float big = Fbm(x, y, w, h, 3, 3, 31);
                    float mid = Fbm(x, y, w, h, 12, 3, 37);
                    float blade = Hash(x, y, 41);
                    var c = Color.Lerp(dark, light, Mathf.Clamp01(big * 0.9f + mid * 0.5f - 0.2f));
                    c = Color.Lerp(c, dry, Mathf.Clamp01((Fbm(x, y, w, h, 4, 3, 43) - 0.62f) * 3f) * 0.6f);
                    c *= 0.86f + blade * 0.24f;
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ---------------------------------------------------------------- city

        /// <summary>
        /// One window bay of a building facade (tiles: u per 3.4 m bay, v per 3.3 m floor): wall, a recessed
        /// window with frame, sill and a sky reflection gradient. Three styles: cream stone, grey concrete
        /// with wide glass, red brick.
        /// </summary>
        public static Texture2D Facade(int style)
        {
            const int w = 64, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            Color wall = style == 0 ? new Color(0.78f, 0.72f, 0.6f) : style == 1 ? new Color(0.56f, 0.58f, 0.6f) : new Color(0.55f, 0.26f, 0.2f);
            Color frame = style == 2 ? new Color(0.85f, 0.83f, 0.78f) : new Color(0.22f, 0.23f, 0.25f);
            float winL = style == 1 ? 0.08f : 0.22f, winR = style == 1 ? 0.92f : 0.78f, winB = 0.22f, winT = style == 1 ? 0.88f : 0.78f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                    float n = Fbm(x, y, w, h, 4, 3, 61 + style);
                    var c = wall * (0.9f + n * 0.18f);
                    if (style == 2 && (y % 8 == 0 || ((y / 8) % 2 == 0 ? x % 16 == 0 : (x + 8) % 16 == 0))) c *= 0.72f; // brick courses
                    bool inWin = u > winL && u < winR && v > winB && v < winT;
                    bool inFrame = u > winL - 0.03f && u < winR + 0.03f && v > winB - 0.03f && v < winT + 0.03f;
                    if (inFrame && !inWin) c = frame;
                    if (inWin)
                    {
                        float t = (v - winB) / (winT - winB);
                        c = Color.Lerp(new Color(0.12f, 0.16f, 0.22f), new Color(0.42f, 0.52f, 0.62f), t * 0.8f + (u - winL) * 0.25f);
                        if (Mathf.Abs(u - (winL + winR) * 0.5f) < 0.012f) c = frame; // mullion
                    }
                    if (v > winB - 0.07f && v < winB - 0.03f && u > winL - 0.05f && u < winR + 0.05f) c = wall * 1.12f; // sill
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Concrete pavement slabs (u across, v along; about 1.5 m per slab).</summary>
        public static Texture2D Sidewalk()
        {
            const int w = 64, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = Fbm(x, y, w, h, 6, 3, 71), g = Hash(x, y, 73);
                    var c = new Color(0.62f, 0.61f, 0.58f) * (0.88f + n * 0.16f + g * 0.05f);
                    if (x % 32 == 0 || y % 32 == 0) c *= 0.7f; // joints
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>
        /// Car park bays beside the lane (u across, v along; one tile = two 2.5 m bays): smooth dark
        /// concrete with tyre stains, white bay lines across, and a yellow line along the lane edge (u = 0).
        /// </summary>
        public static Texture2D ParkingBay()
        {
            const int w = 64, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = Fbm(x, y, w, h, 4, 3, 91), g = Hash(x, y, 93);
                    var c = new Color(0.25f, 0.26f, 0.28f) * (0.85f + n * 0.25f + g * 0.05f);
                    bool bayLine = (y % 32) < 2 && x > 6;
                    if (bayLine) c = new Color(0.86f, 0.86f, 0.84f) * (0.92f + g * 0.08f);
                    if (x < 3) c = new Color(0.92f, 0.74f, 0.16f) * (0.9f + g * 0.1f);
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Car park floor and ceiling: dark sealed concrete with faint slab joints.</summary>
        public static Texture2D CarParkFloor()
        {
            const int w = 64, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = Fbm(x, y, w, h, 5, 3, 97), g = Hash(x, y, 99);
                    var c = new Color(0.24f, 0.245f, 0.26f) * (0.82f + n * 0.3f + g * 0.05f);
                    if (x % 64 == 0 || y % 64 == 0) c *= 0.8f;
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Granite kerb stones (u across, v along).</summary>
        public static Texture2D CityKerb()
        {
            const int w = 16, h = 64;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = new Color(0.7f, 0.7f, 0.69f) * (0.9f + Hash(x, y, 81) * 0.12f);
                    if (y % 32 == 0) c *= 0.65f;
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Paved plaza ground between the buildings (12 m per tile).</summary>
        public static Texture2D CityGround()
        {
            const int w = 128, h = 128;
            var tex = Make(w, h, true, 4);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = Fbm(x, y, w, h, 5, 4, 91), g = Hash(x, y, 93);
                    var c = Color.Lerp(new Color(0.34f, 0.34f, 0.35f), new Color(0.46f, 0.45f, 0.43f), n) * (0.9f + g * 0.12f);
                    if (x % 16 == 0 || y % 16 == 0) c *= 0.82f;
                    c.a = 1f;
                    px[y * w + x] = C(c);
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Scenery palette: one colour per texel (point-sampled), indexed by <see cref="SceneryKit"/>.</summary>
        public static Texture2D Palette(Color[] colors)
        {
            var tex = new Texture2D(colors.Length, 1, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            tex.SetPixels(colors);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>Soft, lumpy smoke puff with alpha (white; tinted by the particle colour).</summary>
        public static Texture2D Puff()
        {
            const int s = 64;
            var tex = Make(s, s, true, 0, TextureWrapMode.Clamp);
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x + 0.5f) / s * 2f - 1f, dy = (y + 0.5f) / s * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float n = Fbm(x, y, s, s, 4, 3, 51);
                    float a = Mathf.Clamp01(1f - r * (1.05f + (n - 0.5f) * 0.6f));
                    a = a * a * (3f - 2f * a);
                    px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
