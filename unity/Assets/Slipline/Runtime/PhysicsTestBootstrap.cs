using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Builds the physics test scene at startup: portrait setup, lighting, the test course, the
    /// car, the camera, the steering slider and the dev HUD. The scene file only needs this one
    /// component (Slipline → Set Up Project creates it), which keeps the scene diff-friendly.
    /// </summary>
    public class PhysicsTestBootstrap : MonoBehaviour
    {
        public VehicleTuning tuning;
        public Color paint = new Color(0.12f, 0.42f, 0.36f);

        void Awake()
        {
            // portrait only, full frame rate (60, or 120 on ProMotion iPhones)
            Screen.orientation = ScreenOrientation.Portrait;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Mathf.Clamp(Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value), 60, 120);

            if (tuning == null) tuning = VehicleTuning.CreateDefault();

            // light
            if (FindAnyObjectByType<Light>() == null)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.25f;
                sun.color = new Color(1f, 0.96f, 0.9f);
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.55f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.28f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.82f, 0.9f);
            RenderSettings.fogStartDistance = 160f;
            RenderSettings.fogEndDistance = 420f;

            // track and road
            var track = TestCourse.Create();
            var road = new GameObject("Road").AddComponent<RoadBuilder>();

            // car
            var carGo = new GameObject("Car");
            var car = carGo.AddComponent<VehicleController>();
            car.tuning = tuning;
            car.steering = carGo.AddComponent<SliderSteering>();
            car.Init(track, 5f, 10f);
            CarRig.Build(car, paint);
            road.Init(track, carGo.transform);

            // camera
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 600f;
            // (no ?? here: Unity objects override == null, which ?? ignores)
            var chase = cam.gameObject.GetComponent<ChaseCamera>();
            if (chase == null) chase = cam.gameObject.AddComponent<ChaseCamera>();
            chase.target = car;

            var hud = new GameObject("DevHud").AddComponent<DevHud>();
            hud.car = car; hud.chase = chase; hud.steering = car.steering;

            roadBuilder = road; this.car = car;
        }

        RoadBuilder roadBuilder;
        VehicleController car;

        void LateUpdate()
        {
            if (car != null && car.Session != null) roadBuilder.Refresh(car.Session.q.s);
        }
    }
}
