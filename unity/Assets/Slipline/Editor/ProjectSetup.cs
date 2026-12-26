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
    ///  - a mobile URP pipeline asset (MSAA 4x, HDR, 100 m shadows);
    ///  - the materials of sky, smoke and skid marks under Resources (keeps their shaders in device builds);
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
            EnsureSkyMaterial();
            EnsureEffectMaterials();
            var tuning = EnsureTuning();
            EnsureScene(tuning);
            AssetDatabase.SaveAssets();
            CheckCars();
            CheckTown();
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
            // portrait web page (Assets/WebGLTemplates/Slipline)
            PlayerSettings.WebGL.template = "PROJECT:Slipline";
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
            urp.shadowDistance = 100f;
            urp.shadowCascadeCount = 2;
            urp.msaaSampleCount = 4;
            urp.supportsHDR = true; // flames add up to more than white
            urp.renderScale = 1f;
            // soft edges of shadows: switched off in a new asset, and there is no public setting for it
            var settings = new SerializedObject(urp);
            var soft = settings.FindProperty("m_SoftShadowsSupported");
            if (soft == null) throw new System.InvalidOperationException("Slipline: the render pipeline has no setting for soft shadows.");
            soft.boolValue = true;
            settings.ApplyModifiedPropertiesWithoutUndo();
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

        /// <summary>
        /// Stops the build if a car of the garage lacks its model or a part the game moves or paints, or if a picture file next
        /// to the model (id-Material.png, see MaterialLibrary.FromGltf) belongs to none of its materials. Large textures inside
        /// a model get smaller copies (mipmaps): without them thin panel gaps would flicker while the car is small on screen.
        /// </summary>
        static void CheckCars()
        {
            foreach (var car in CarCatalog.All)
            {
                string path = ResourcesDir + "/Cars/" + car.id + ".glb";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) throw new System.InvalidOperationException($"Slipline: no car model at {path}.");
                var parts = new System.Collections.Generic.HashSet<string>();
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) parts.Add(t.name);
                foreach (var part in new[] { "Body", "WheelFL", "WheelFR", "WheelRL", "WheelRR" })
                    if (!parts.Contains(part)) throw new System.InvalidOperationException($"Slipline: {car.id} has no part named {part}.");

                var materials = new System.Collections.Generic.HashSet<string>();
                foreach (var r in model.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null) materials.Add(m.name);
                foreach (var file in Directory.GetFiles(ResourcesDir + "/Cars", car.id + "-*.png"))
                {
                    string material = Path.GetFileNameWithoutExtension(file).Substring(car.id.Length + 1).Replace("-glow", "");
                    if (!materials.Contains(material)) throw new System.InvalidOperationException($"Slipline: {car.id} has no material named {material} ({string.Join(", ", materials)}).");
                    GameTextures.Check(file.Replace('\\', '/'));
                }

                if (LacksMipmaps(path))
                {
                    var importer = AssetImporter.GetAtPath(path);
                    var settings = new SerializedObject(importer);
                    var mipmaps = settings.FindProperty("importSettings.generateMipMaps");
                    if (mipmaps == null) { Debug.LogWarning($"Slipline: cannot switch on mipmaps for {car.id}."); continue; }
                    mipmaps.boolValue = true;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    importer.SaveAndReimport();
                    Debug.Log($"Slipline: mipmaps for {car.id}: {(LacksMipmaps(path) ? "still missing" : "switched on")}.");
                }
            }
        }

        /// <summary>Stops the build if a file of the town is missing, was imported wrongly, or a shader has an error.</summary>
        static void CheckTown()
        {
            string dir = GameTextures.Town;
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>(dir + "town.bytes");
            if (data == null || data.bytes.Length < 1000000) throw new System.InvalidOperationException("Slipline: no town in " + dir + "town.bytes");
            var town = new Slipline.Core.TownFile(data.bytes);
            foreach (var name in Slipline.Core.TownFile.Materials)
            {
                if (name == "barrier") continue; // painted with the atlas
                GameTextures.Check(dir + name + ".png");
            }
            foreach (var name in new[] { "Town/Town", "Town/TownBarrier", "Town/TownLeaf", "Town/Horizon", "Test/Ground", "Studio/StudioWall", "Studio/StudioFloor", "Car/Car" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(ResourcesDir + "/" + name + ".shader");
                if (shader == null) throw new System.InvalidOperationException("Slipline: no shader " + name);
                bool broken = false;
                foreach (var m in ShaderUtil.GetShaderMessages(shader))
                {
                    Debug.LogWarning($"Slipline: {name}: {m.severity}: {m.message} ({m.file}:{m.line})");
                    broken |= m.severity.ToString() == "Error";
                }
                if (broken) throw new System.InvalidOperationException("Slipline: the shader " + name + " does not work.");
            }
            Debug.Log($"Slipline: town of {town.tiles.Length} tiles, lap of {town.length} m.");
            town.Close();
        }

        static bool LacksMipmaps(string modelPath)
        {
            bool lacks = false;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
                if (asset is Texture2D t)
                {
                    Debug.Log($"Slipline: {Path.GetFileName(modelPath)} texture {t.width}x{t.height} {t.format}, {t.mipmapCount} mip level(s)");
                    if (t.width >= 512 && t.mipmapCount == 1) lacks = true;
                }
            return lacks;
        }

        /// <summary>Procedural sky (built-in shader, works in URP). Saved under Resources so it ships.</summary>
        static void EnsureSkyMaterial()
        {
            Directory.CreateDirectory(ResourcesDir);
            string path = ResourcesDir + "/Sky.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Skybox/Procedural");
                if (shader == null) { Debug.LogWarning("Slipline: Skybox/Procedural shader not found."); return; }
                mat = new Material(shader) { name = "Sky" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetFloat("_SunDisk", 2f);          // high quality sun disk
            mat.SetFloat("_SunSize", 0.035f);
            mat.SetFloat("_SunSizeConvergence", 6f);
            mat.SetFloat("_AtmosphereThickness", 0.85f);
            mat.SetColor("_SkyTint", new Color(0.46f, 0.55f, 0.68f));
            mat.SetColor("_GroundColor", new Color(0.42f, 0.45f, 0.4f));
            mat.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(mat);
        }

        /// <summary>
        /// Transparent, unlit, vertex-coloured materials for tyre smoke and skid marks. Made here (not at
        /// runtime) so the shader variant with these keywords is included in device builds.
        /// </summary>
        static void EnsureEffectMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) { Debug.LogWarning("Slipline: URP Particles/Unlit shader not found."); return; }
            MakeTransparent(ResourcesDir + "/Smoke.mat", shader, new Color(0.92f, 0.92f, 0.94f, 1f));
            MakeTransparent(ResourcesDir + "/Skid.mat", shader, new Color(0.04f, 0.04f, 0.045f, 1f));
        }

        static void MakeTransparent(string path, Shader shader, Color color)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f);   // transparent
            mat.SetFloat("_Blend", 0f);     // alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_ColorMode", 0f); // multiply by vertex colour
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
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
                var go = new GameObject("Game");
                var boot = go.AddComponent<Slipline.GameManager>();
                boot.tuning = tuning;
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
