using System.Collections.Generic;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Creates materials at runtime from URP Lit templates saved under Resources by the editor setup
    /// (Slipline → Set Up Project): opaque, transparent, emissive and emissive-transparent. Each template
    /// carries its keywords, so runtime copies use shader variants that are guaranteed to be in the
    /// build; Shader.Find alone can return a shader whose variants were stripped.
    /// </summary>
    public static class MaterialLibrary
    {
        public const string LitTemplatePath = "Slipline/LitTemplate";
        static readonly Dictionary<string, Material> templates = new Dictionary<string, Material>();

        static Material Template(bool transparent = false, bool emissive = false)
        {
            string name = emissive ? (transparent ? "LitEmissiveTransparentTemplate" : "LitEmissiveTemplate")
                                   : (transparent ? "LitTransparentTemplate" : "LitTemplate");
            if (templates.TryGetValue(name, out var t) && t != null) return t;
            t = Resources.Load<Material>("Slipline/" + name);
            if (t == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                t = new Material(shader);
                Debug.LogWarning($"Slipline: Resources/Slipline/{name} missing; run Slipline → Set Up Project.");
            }
            templates[name] = t;
            return t;
        }

        public static Material Lit(Color color, float smoothness = 0.3f, float metallic = 0f, Texture tex = null)
        {
            var m = new Material(Template());
            m.color = color;
            if (tex != null) m.mainTexture = tex;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>Self-lit colour (lights, emissive markers).</summary>
        public static Material Emissive(Color color, float intensity = 2f)
        {
            var m = new Material(Template(false, true));
            m.color = color * 0.2f;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * intensity);
            return m;
        }

        /// <summary>
        /// A URP Lit copy of a material imported by glTFast: base colour and texture, metallic and
        /// roughness, emission, transparency and double-sidedness. Used for the car models, so they
        /// render with the same shader as the rest of the scene on every platform.
        /// </summary>
        public static Material FromGltf(Material src)
        {
            bool transparent = src.renderQueue >= 2500 || src.GetTag("RenderType", false) == "Transparent";
            Color emission = GetColor(src, Color.black, "emissiveFactor", "_EmissionColor");
            var emissionTex = GetTexture(src, "emissiveTexture", "_EmissionMap");
            bool emissive = emission.maxColorComponent > 0.001f;
            bool unlit = src.shader != null && src.shader.name.ToLowerInvariant().Contains("unlit");

            var m = new Material(Template(transparent, emissive)) { name = src.name };
            var baseColor = GetColor(src, Color.white, "baseColorFactor", "_BaseColor", "_Color");
            var baseTex = GetTexture(src, "baseColorTexture", "_BaseMap", "_MainTex");
            if (unlit)
            {
                // only the shadow blob is unlit: keep its look by making it non-reflective
                m.SetFloat("_Smoothness", 0f);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_SpecularHighlights", 0f);
                m.SetFloat("_EnvironmentReflections", 0f);
            }
            else
            {
                float metallic = GetFloat(src, 0f, "metallicFactor", "_Metallic");
                float roughness = GetFloat(src, 0.5f, "roughnessFactor");
                if (!src.HasProperty("roughnessFactor") && src.HasProperty("_Smoothness")) roughness = 1f - src.GetFloat("_Smoothness");
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", Mathf.Clamp01(1f - roughness));
            }
            m.SetColor("_BaseColor", baseColor);
            if (baseTex != null) m.SetTexture("_BaseMap", baseTex);
            if (emissive)
            {
                m.SetColor("_EmissionColor", emission);
                if (emissionTex != null) m.SetTexture("_EmissionMap", emissionTex);
            }
            // glTF double-sided → no culling
            if (GetFloat(src, 2f, "_CullMode", "_Cull", "_BUILTIN_CullMode") < 0.5f) m.SetFloat("_Cull", 0f);
            if (transparent) m.renderQueue = src.renderQueue >= 2500 ? src.renderQueue : 3000;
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

        static Texture GetTexture(Material m, params string[] props)
        {
            foreach (var p in props)
            {
                var t = m.HasProperty(p) ? m.GetTexture(p) : null;
                if (t == null) continue;
                t.filterMode = FilterMode.Trilinear; // stays sharp and calm on surfaces seen at a shallow angle
                t.anisoLevel = 4;
                return t;
            }
            return null;
        }
    }
}
