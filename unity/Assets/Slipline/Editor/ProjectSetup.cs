using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if SLIPLINE_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Slipline.EditorTools
{
    /// <summary>
    /// One-click (and CI) project configuration, so the repository holds code rather than
    /// hand-edited settings files:
    ///  - portrait-only, iPhone-only, full-screen iOS player settings, linear colour;
    ///  - a mobile URP pipeline asset (MSAA 4x, no HDR, 60 m shadows);
    ///  - the Lit material template under Resources (keeps the shader in device builds);
    ///  - the vehicle tuning asset and the physics test scene, registered in Build Settings.
    /// Runs automatically the first time the project is opened, and from Slipline → Set Up Project.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string Root = "Assets/Slipline";
        public const string ScenePath = Root + "/Scenes/PhysicsTest.unity";
        public const string TuningPath = Root + "/Tuning/KestrelS.asset";
        const string GeneratedDir = Root + "/Generated";
        const string ResourcesDir = Root + "/Resources/Slipline";

        static ProjectSetup()
        {
            if (Application.isBatchMode) return; // CI calls Run() explicitly
            if (!File.Exists(ScenePath)) EditorApplication.delayCall += () => Run();
        }

        [MenuItem("Slipline/Set Up Project")]
        public static void Run()
        {
            ConfigurePlayer();
            ConfigureRenderPipeline();
            EnsureMaterialTemplate();
            var tuning = EnsureTuning();
            EnsureScene(tuning);
            AssetDatabase.SaveAssets();
            Debug.Log("Slipline: project set up (portrait, URP mobile, physics test scene).");
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Slipline";
            PlayerSettings.productName = "Slipline";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.slipline.drift");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.statusBarHidden = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneOnly;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            // WebGL preview build (served by GitHub Pages, which cannot send compressed-file headers)
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.decompressionFallback = false;
            // app icon (branding/slipline-icon-source.png, cropped square; iOS applies its own corner mask)
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Branding/AppIcon.png");
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            else Debug.LogWarning("Slipline: Branding/AppIcon.png not found; app icon not set.");
        }

        static void ConfigureRenderPipeline()
        {
#if SLIPLINE_URP
            Directory.CreateDirectory(GeneratedDir);
            string assetPath = GeneratedDir + "/URP-Mobile.asset";
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (urp == null)
            {
                var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, GeneratedDir + "/URP-Mobile-Renderer.asset");
                urp = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urp, assetPath);
            }
            urp.shadowDistance = 60f;
            urp.msaaSampleCount = 4;
            urp.supportsHDR = false;
            urp.renderScale = 1f;
            EditorUtility.SetDirty(urp);
            GraphicsSettings.defaultRenderPipeline = urp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }
#else
            Debug.LogWarning("Slipline: URP package not found; using the built-in pipeline.");
#endif
        }

        static void EnsureMaterialTemplate()
        {
            Directory.CreateDirectory(ResourcesDir);
            string path = ResourcesDir + "/LitTemplate.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            AssetDatabase.CreateAsset(new Material(shader) { name = "LitTemplate" }, path);
        }

        static Slipline.VehicleTuning EnsureTuning()
        {
            var t = AssetDatabase.LoadAssetAtPath<Slipline.VehicleTuning>(TuningPath);
            if (t != null) return t;
            Directory.CreateDirectory(Path.GetDirectoryName(TuningPath));
            t = ScriptableObject.CreateInstance<Slipline.VehicleTuning>();
            AssetDatabase.CreateAsset(t, TuningPath);
            return t;
        }

        static void EnsureScene(Slipline.VehicleTuning tuning)
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = new GameObject("PhysicsTest");
                var boot = go.AddComponent<Slipline.PhysicsTestBootstrap>();
                boot.tuning = tuning;
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
