using UnityEngine;
using UnityEngine.Rendering;
#if SLIPLINE_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Slipline
{
    /// <summary>
    /// Lighting and atmosphere for the driving scenes, set up from code so every scene looks the same:
    /// a late-afternoon sun with soft shadows, a procedural sky (Resources/Slipline/Sky material),
    /// matching fog and ambient light, a reflection probe so paint and glass reflect the sky, and a
    /// post-processing stack (ACES tonemapping, bloom on the lights, colour grading, light vignette).
    ///
    /// Mobile budget: one directional light, one shadow cascade pair, the probe renders once at start,
    /// and the post effects are the cheap URP mobile set.
    /// </summary>
    public class SceneLook : MonoBehaviour
    {
        public const string SkyMaterialPath = "Slipline/Sky";

        [Header("Sun")]
        public Vector3 sunEuler = new Vector3(36f, -42f, 0f);
        public Color sunColor = new Color(1f, 0.93f, 0.82f);
        public float sunIntensity = 2.1f;

        [Header("Sky and fog")]
        public Color horizon = new Color(0.78f, 0.84f, 0.9f);
        public Color skyAmbient = new Color(0.55f, 0.66f, 0.82f);
        public Color equatorAmbient = new Color(0.52f, 0.54f, 0.5f);
        public Color groundAmbient = new Color(0.24f, 0.25f, 0.18f);
        public float fogStart = 140f, fogEnd = 460f;

        public Light Sun { get; private set; }
        ReflectionProbe probe;
        int probeFrames;

        public void Apply(Camera cam)
        {
            // sun
            Sun = FindAnyObjectByType<Light>();
            if (Sun == null || Sun.type != LightType.Directional)
                Sun = new GameObject("Sun").AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = sunColor;
            Sun.intensity = sunIntensity;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.85f;
            Sun.shadowBias = 0.05f;
            Sun.shadowNormalBias = 0.4f;
            Sun.transform.rotation = Quaternion.Euler(sunEuler);
            RenderSettings.sun = Sun;

            // sky
            var sky = Resources.Load<Material>(SkyMaterialPath);
            if (sky != null)
            {
                RenderSettings.skybox = sky;
                if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
            }
            else if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = horizon;
            }

            // ambient: a three-colour gradient is predictable on every device (no baked lighting needed)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyAmbient;
            RenderSettings.ambientEquatorColor = equatorAmbient;
            RenderSettings.ambientGroundColor = groundAmbient;
            RenderSettings.ambientIntensity = 1f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;

            // reflections: one realtime probe covering the whole world, rendered once the road exists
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
            probe.transform.position = new Vector3(0f, 1.5f, 0f);
            probeFrames = 3; // render after the road and scenery have been built

            this.cam = cam;
            if (cam != null) SetUpPostProcessing(cam);
        }

        struct Mood
        {
            public Vector3 sun; public Color sunColor; public float intensity;
            public Color horizon, sky, equator, groundAmb; public float fogStart, fogEnd;
        }

        Mood? countryside;

        /// <summary>
        /// Light for a level: countryside keeps the late-afternoon look; the city gets a low golden-hour sun
        /// and warm haze between the buildings; the downhill pass gets a higher, crisp alpine sun and long
        /// blue-grey distance haze over the valley.
        /// </summary>
        public void SetLevel(LevelId level)
        {
            if (countryside == null)
                countryside = new Mood { sun = sunEuler, sunColor = sunColor, intensity = sunIntensity, horizon = horizon, sky = skyAmbient, equator = equatorAmbient, groundAmb = groundAmbient, fogStart = fogStart, fogEnd = fogEnd };
            var m = countryside.Value;
            if (level == LevelId.City)
                m = new Mood
                {
                    sun = new Vector3(22f, -64f, 0f), sunColor = new Color(1f, 0.8f, 0.6f), intensity = 2f,
                    horizon = new Color(0.9f, 0.78f, 0.66f), sky = new Color(0.62f, 0.64f, 0.78f), equator = new Color(0.6f, 0.52f, 0.46f), groundAmb = new Color(0.26f, 0.24f, 0.22f),
                    fogStart = 120f, fogEnd = 430f,
                };
            else if (level == LevelId.Downhill)
                m = new Mood
                {
                    sun = new Vector3(50f, 28f, 0f), sunColor = new Color(1f, 0.97f, 0.92f), intensity = 2.25f,
                    horizon = new Color(0.74f, 0.82f, 0.92f), sky = new Color(0.5f, 0.64f, 0.86f), equator = new Color(0.5f, 0.56f, 0.56f), groundAmb = new Color(0.2f, 0.24f, 0.18f),
                    fogStart = 170f, fogEnd = 640f,
                };
            else if (level == LevelId.CarPark)
                m = new Mood
                {
                    // indoors: soft light from above (the ceiling lights), dark haze down the aisles
                    sun = new Vector3(78f, 25f, 0f), sunColor = new Color(0.88f, 0.92f, 1f), intensity = 1f,
                    horizon = new Color(0.09f, 0.095f, 0.11f), sky = new Color(0.5f, 0.52f, 0.56f), equator = new Color(0.36f, 0.37f, 0.4f), groundAmb = new Color(0.2f, 0.2f, 0.22f),
                    fogStart = 25f, fogEnd = 150f,
                };
            bool indoor = level == LevelId.CarPark;
            if (cam != null)
            {
                bool hasSky = RenderSettings.skybox != null;
                cam.clearFlags = indoor || !hasSky ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
            }
            if (probe != null)
            {
                probe.clearFlags = indoor ? ReflectionProbeClearFlags.SolidColor : ReflectionProbeClearFlags.Skybox;
                probe.backgroundColor = m.horizon;
            }
            if (Sun != null)
            {
                Sun.transform.rotation = Quaternion.Euler(m.sun);
                Sun.color = m.sunColor;
                Sun.intensity = m.intensity;
            }
            RenderSettings.ambientSkyColor = m.sky;
            RenderSettings.ambientEquatorColor = m.equator;
            RenderSettings.ambientGroundColor = m.groundAmb;
            RenderSettings.fogColor = m.horizon;
            RenderSettings.fogStartDistance = m.fogStart;
            RenderSettings.fogEndDistance = m.fogEnd;
            if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor) cam.backgroundColor = m.horizon;
            probeFrames = 3; // re-render the reflections with the new light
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
                urp.shadowDistance = Quality == 2 ? 70f : 45f;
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
