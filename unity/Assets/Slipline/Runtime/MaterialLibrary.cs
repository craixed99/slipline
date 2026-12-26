using UnityEngine;
using UnityEngine.Rendering;

namespace Slipline
{
    /// <summary>
    /// Makes the car's materials, all with the car's own shader (Resources/Slipline/Car/Car.shader): metal, rubber, glass,
    /// lamps and clear-coated paint. It has no switches (keywords) of its own, so nothing can be missing from a build.
    /// </summary>
    public static class MaterialLibrary
    {
        public const string ShaderPath = "Slipline/Car/Car";
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseColor = Shader.PropertyToID("_BaseColor"),
            SurfaceMap = Shader.PropertyToID("_SurfaceMap"), Metallic = Shader.PropertyToID("_Metallic"), Smoothness = Shader.PropertyToID("_Smoothness"),
            EmissionMap = Shader.PropertyToID("_EmissionMap"), EmissionColor = Shader.PropertyToID("_EmissionColor");
        static Shader shader;

        static Material New(string name, bool glass = false)
        {
            if (shader == null) shader = Resources.Load<Shader>(ShaderPath);
            var m = new Material(shader) { name = name };
            if (glass)
            {
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        public static Material Lit(Color color, float smoothness = 0.3f, float metallic = 0f)
        {
            var m = New("Plain");
            m.SetColor(BaseColor, color);
            m.SetFloat(Smoothness, smoothness);
            m.SetFloat(Metallic, metallic);
            return m;
        }

        /// <summary>Something that gives light of its own.</summary>
        public static Material Emissive(Color color, float intensity = 2f)
        {
            var m = Lit(color * 0.2f);
            m.SetColor(EmissionColor, color * intensity);
            return m;
        }

        /// <summary>
        /// The game's version of a material that glTFast imported: base colour and texture, metallic and roughness,
        /// emission, transparency and whether both sides are drawn.
        /// </summary>
        /// <param name="pictures">
        /// How the names of the model's picture files in Resources begin. A file named after the material is its texture, one
        /// that ends in "-glow" its light. They are not inside the model because Unity compresses only files of their own.
        /// </param>
        public static Material FromGltf(Material src, string pictures)
        {
            bool glass = src.renderQueue >= 2500 || src.GetTag("RenderType", false) == "Transparent";
            bool unlit = src.shader != null && src.shader.name.ToLowerInvariant().Contains("unlit");
            var m = New(src.name, glass);
            m.SetColor(BaseColor, GetColor(src, Color.white, "baseColorFactor", "_BaseColor", "_Color"));
            SetTexture(m, BaseMap, pictures + src.name, src, "baseColorTexture", "_BaseMap", "_MainTex");
            // the plain parts, from trim to rims: colour, metal and roughness are in tables that need only one coordinate
            if (SetTexture(m, SurfaceMap, null, src, "metallicRoughnessTexture", "_MetallicGlossMap")) m.SetFloat("_SeenInUv", 1f);

            float roughness = GetFloat(src, src.HasProperty("_Smoothness") ? 1f - src.GetFloat("_Smoothness") : 0.5f, "roughnessFactor");
            m.SetFloat(Metallic, unlit ? 0f : GetFloat(src, 0f, "metallicFactor", "_Metallic"));
            m.SetFloat(Smoothness, unlit ? 0f : Mathf.Clamp01(1f - roughness));

            m.SetColor(EmissionColor, GetColor(src, Color.black, "emissiveFactor", "_EmissionColor"));
            SetTexture(m, EmissionMap, pictures + src.name + "-glow", src, "emissiveTexture", "_EmissionMap");

            if (GetFloat(src, 2f, "_CullMode", "_Cull", "_BUILTIN_CullMode") < 0.5f) m.SetFloat("_Cull", (float)CullMode.Off);
            if (glass && src.renderQueue >= 2500) m.renderQueue = src.renderQueue;
            return m;
        }

        static Color GetColor(Material m, Color fallback, params string[] props)
        {
            foreach (var p in props) if (m.HasProperty(p)) return m.GetColor(p);
            return fallback;
        }

        static float GetFloat(Material m, float fallback, params string[] props)
        {
            foreach (var p in props) if (m.HasProperty(p)) return m.GetFloat(p);
            return fallback;
        }

        static bool SetTexture(Material m, int slot, string file, Material src, params string[] props)
        {
            Texture t = file != null ? Resources.Load<Texture2D>(file) : null;
            foreach (var p in props) if (t == null && src.HasProperty(p)) t = src.GetTexture(p);
            if (t == null) return false;
            t.filterMode = FilterMode.Trilinear; // stays sharp and calm on surfaces seen at a shallow angle
            t.anisoLevel = 4;
            m.SetTexture(slot, t);
            return true;
        }
    }
}
