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
        [Tooltip("Car from CarCatalog (kestrel-s, kestrel-c, osprey-t, osprey-f, kaze-s, raijin-gt).")]
        public string carId = "kestrel-s";

        const string CarKey = "slipline.car", PaintKey = "slipline.paint";
        public int CarIndex { get; private set; }
        public int PaintIndex => car != null && car.visual != null ? car.visual.PaintIndex : 0;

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

            // track and road
            var track = TestCourse.Create();
            var road = new GameObject("Road").AddComponent<RoadBuilder>();

            // car
            var carGo = new GameObject("Car");
            var car = carGo.AddComponent<VehicleController>();
            car.tuning = tuning;
            car.steering = carGo.AddComponent<SliderSteering>();
            car.Init(track, 5f, 10f);
            CarIndex = PlayerPrefs.HasKey(CarKey) ? PlayerPrefs.GetInt(CarKey) : CarCatalog.IndexOf(carId);
            car.SetCar(CarCatalog.Get(CarIndex), PlayerPrefs.GetInt(PaintKey, 0));
            road.Init(track, carGo.transform);
            road.BuildAll(car.Session.q.s);
            TyreEffects.Create(car);

            // camera
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 700f;
            new GameObject("SceneLook").AddComponent<SceneLook>().Apply(cam);
            // (no ?? here: Unity objects override == null, which ?? ignores)
            var chase = cam.gameObject.GetComponent<ChaseCamera>();
            if (chase == null) chase = cam.gameObject.AddComponent<ChaseCamera>();
            chase.target = car;

            var hud = new GameObject("DevHud").AddComponent<DevHud>();
            hud.car = car; hud.chase = chase; hud.steering = car.steering; hud.bootstrap = this;

            roadBuilder = road; this.car = car;
        }

        /// <summary>Next car in the catalogue (dev HUD). Keeps the paint slot; remembered between runs.</summary>
        public void NextCar()
        {
            CarIndex = (CarIndex + 1) % CarCatalog.All.Length;
            car.SetCar(CarCatalog.Get(CarIndex), PaintIndex);
            PlayerPrefs.SetInt(CarKey, CarIndex);
            PlayerPrefs.Save();
        }

        public void NextPaint()
        {
            if (car.visual == null) return;
            car.visual.SetPaint(car.visual.PaintIndex + 1);
            PlayerPrefs.SetInt(PaintKey, car.visual.PaintIndex);
            PlayerPrefs.Save();
        }

        RoadBuilder roadBuilder;
        VehicleController car;

        void LateUpdate()
        {
            if (car != null && car.Session != null) roadBuilder.Refresh(car.Session.q.s);
        }
    }
}
