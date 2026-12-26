using UnityEngine;

namespace Slipline
{
    /// <summary>The smoke puff, made at startup: nothing to license or ship.</summary>
    public static class ProceduralTextures
    {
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
