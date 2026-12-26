using UnityEngine;
using UnityEngine.Rendering;
#if SLIPLINE_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Slipline
{
    /// <summary>
    /// Light and air over the town, set up from code: a clear morning with the sun in the south-east, soft
    /// shadows, a procedural sky (Resources/Slipline/Sky material), matching haze and light from the sky, a
    /// reflection probe so paint and glass reflect the street, and a post-processing stack (ACES tonemapping,
    /// bloom on the lights, colour grading, light vignette).
    ///
    /// Mobile budget: one directional light, one shadow cascade pair, the probe renders once at start,
    /// and the post effects are the cheap URP mobile set.
    /// </summary>
    public class SceneLook : MonoBehaviour
    {
        public const string SkyMaterialPath = "Slipline/Sky";

        [Header("Sun")]
        [Tooltip("38° high, in the direction 128° (from north, clockwise). North is +z.")]
        public Vector3 sunEuler = new Vector3(38f, 128f - 180f, 0f);
        public Color sunColor = new Color(1f, 0.95f, 0.86f);
        public float sunIntensity = 2.2f;

        [Header("Sky and fog")]
        public Color horizon = new Color(0.78f, 0.84f, 0.9f);
        [Tooltip("The sky straight above, as windows reflect it.")]
        public Color zenith = new Color(0.44f, 0.61f, 0.83f);
        [Tooltip("Light from above, from the sides and from below.")]
        public Color skyAmbient = new Color(0.72f, 0.80f, 0.92f);
        public Color equatorAmbient = new Color(0.66f, 0.69f, 0.72f);
        public Color groundAmbient = new Color(0.46f, 0.44f, 0.40f);
        public float fogStart = 150f, fogEnd = 620f;

        public Light Sun { get; private set; }
        Material sky;
        ReflectionProbe probe;
        int probeFrames;

        public void Apply(Camera cam)
        {
            // sun
            Sun = FindAnyObjectByType<Light>();
            if (Sun == null || Sun.type != LightType.Directional)
                Sun = new GameObject("Sun").AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.85f;
            Sun.shadowBias = 0.05f;
            Sun.shadowNormalBias = 0.4f;
            RenderSettings.sun = Sun;

            // sky
            sky = Resources.Load<Material>(SkyMaterialPath);
            if (sky != null)
            {
                if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
            }
            else if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = horizon;
            }

            // ambient: a three-colour gradient is predictable on every device (no baked lighting needed)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientIntensity = 1f;
            // the town's own shader (Shaders/Town.hlsl) takes the same colours directly
            Shader.SetGlobalVector("_TownSky", skyAmbient.linear);
            Shader.SetGlobalVector("_TownSide", equatorAmbient.linear);
            Shader.SetGlobalVector("_TownGround", groundAmbient.linear);
            Shader.SetGlobalVector("_TownZenith", zenith.linear);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = horizon;
            Day();

            // reflections: one realtime probe covering the whole world, rendered once by Reflect()
            probe = new GameObject("SkyReflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(transform, false);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128;
            probe.hdr = true;
            probe.size = new Vector3(20000f, 2000f, 20000f);
            probe.boxProjection = false;
            probe.importance = 0;
            probe.nearClipPlane = 1f;
            probe.farClipPlane = 800f;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            this.cam = cam;
            if (cam != null) SetUpPostProcessing(cam);
        }

        /// <summary>The morning over the town: at the start, and after the garage, which has its own light.</summary>
        public void Day()
        {
            Sun.color = sunColor;
            Sun.intensity = sunIntensity;
            Sun.transform.rotation = Quaternion.Euler(sunEuler);
            if (sky != null) RenderSettings.skybox = sky;
            RenderSettings.ambientSkyColor = skyAmbient;
            RenderSettings.ambientEquatorColor = equatorAmbient;
            RenderSettings.ambientGroundColor = groundAmbient;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            TownShadows();
        }

        /// <summary>Far enough for the houses down the street, sharp round the car.</summary>
        void TownShadows() => SetShadowRange(Quality == 2 ? 100f : 60f, 17f);

        /// <summary>
        /// How far shadows are drawn (m), and how far the first and sharper of the two shadow pictures reaches.
        /// </summary>
        public void SetShadowRange(float distance, float sharp)
        {
#if SLIPLINE_URP
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return;
            urp.shadowDistance = distance;
            urp.cascade2Split = Mathf.Clamp(sharp / distance, 0.02f, 0.98f);
#endif
        }

        /// <summary>Takes the picture that paint, glass and chrome reflect: from here, in a few frames.</summary>
        public void Reflect(Vector3 at)
        {
            if (probe == null) return;
            probe.transform.position = at;
            probeFrames = 3;
        }

        void LateUpdate()
        {
            if (probe != null && probeFrames > 0 && --probeFrames == 0) probe.RenderProbe();
        }

        Camera cam;
        public int Quality { get; private set; } = 2;

        /// <summary>
        /// 0 low (no shadows or post-processing, 65% resolution), 1 balanced (80%), 2 high. Phones report
        /// 3x pixel ratios, so the resolution is first capped at about 1700 px tall.
        /// </summary>
        public void SetQuality(int q)
        {
            Quality = Mathf.Clamp(q, 0, 2);
            if (Sun != null) Sun.shadows = Quality == 0 ? LightShadows.None : LightShadows.Soft;
#if SLIPLINE_URP
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                float cap = 1f;
#if !UNITY_EDITOR
                cap = Mathf.Clamp(1700f / Mathf.Max(1, Screen.height), 0.5f, 1f);
#endif
                urp.renderScale = cap * (Quality == 2 ? 1f : Quality == 1 ? 0.8f : 0.65f);
                urp.mainLightShadowmapResolution = Quality == 2 ? 4096 : 2048;
                TownShadows();
            }
            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = Quality > 0;
                data.renderShadows = Quality > 0;
            }
#endif
        }

        void SetUpPostProcessing(Camera cam)
        {
#if SLIPLINE_URP
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None; // MSAA from the pipeline asset
            data.renderShadows = true;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false);

            var grade = profile.Add<ColorAdjustments>(true);
            grade.postExposure.Override(0.35f);
            grade.contrast.Override(14f);
            grade.saturation.Override(10f);

            var wb = profile.Add<WhiteBalance>(true);
            wb.temperature.Override(6f);

            var lgg = profile.Add<LiftGammaGain>(true);
            lgg.lift.Override(new Vector4(0.98f, 1f, 1.04f, 0f));
            lgg.gain.Override(new Vector4(1.03f, 1f, 0.97f, 0f));

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.2f);
            vig.smoothness.Override(0.45f);

            var volume = new GameObject("PostProcessing").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
#endif
        }
    }
}
