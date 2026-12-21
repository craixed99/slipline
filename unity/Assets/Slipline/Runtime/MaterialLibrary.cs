using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Creates materials at runtime from a template saved under Resources by the editor setup
    /// (Slipline → Set Up Project). Loading from Resources guarantees the shader is included in
    /// device builds; Shader.Find alone can return a shader that was stripped from the build.
    /// </summary>
    public static class MaterialLibrary
    {
        public const string LitTemplatePath = "Slipline/LitTemplate";
        static Material template;

        static Material Template
        {
            get
            {
                if (template != null) return template;
                template = Resources.Load<Material>(LitTemplatePath);
                if (template == null)
                {
                    var shader = Shader.Find("Universal Render Pipeline/Lit");
                    if (shader == null) shader = Shader.Find("Standard");
                    template = new Material(shader);
                    Debug.LogWarning("Slipline: Resources/Slipline/LitTemplate missing; run Slipline → Set Up Project.");
                }
                return template;
            }
        }

        public static Material Lit(Color color, float smoothness = 0.3f, float metallic = 0f, Texture tex = null)
        {
            var m = new Material(Template);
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
            var m = Lit(color * 0.2f, 0.5f);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * intensity);
            }
            return m;
        }
    }
}
