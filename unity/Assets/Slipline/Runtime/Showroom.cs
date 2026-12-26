using Slipline.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slipline
{
    /// <summary>
    /// The garage: a dark photo studio at the origin of the world, shown instead of the town. The car stands still in it
    /// and is turned with a finger (<see cref="Turntable"/>); two fingers bring it closer. Lamps, wall and camera stay
    /// where they are, so the reflections wander over the paint as the car turns.
    /// </summary>
    public sealed class Showroom : MonoBehaviour
    {
        const string Folder = "Slipline/Studio/";
        /// <summary>Layer of the lamps: the paint reflects them, the camera does not see them.</summary>
        const int OnlyReflected = 2;
        static readonly int CarId = Shader.PropertyToID("_Car"), LightId = Shader.PropertyToID("_Light"), SoftId = Shader.PropertyToID("_Soft");

        /// <summary>Whether a finger has turned the car: from then on nobody has to be told how.</summary>
        public bool Touched { get; private set; }

        readonly Turntable table = new Turntable();
        readonly Finger[] fingers = new Finger[2];
        VehicleController car;
        Camera cam;
        SceneLook look;
        Material wall, floor;
        ReflectionProbe probe;
        Transform mirror;
        Mesh plate;
        int probeIn;

        struct Finger { public bool down; public int id; public Vector2 at; }

        public static Showroom Create(VehicleController car, Camera cam, SceneLook look)
        {
            var s = new GameObject("Showroom").AddComponent<Showroom>();
            s.car = car; s.cam = cam; s.look = look;
            s.Build();
            return s;
        }

        // ------------------------------------------------------------------------------------
        // The room

        void Build()
        {
            var paint = Resources.Load<Shader>(Folder + "StudioWall");
            wall = new Material(paint) { name = "Studio wall" };
            floor = new Material(Resources.Load<Shader>(Folder + "StudioFloor")) { name = "Studio floor" };
            plate = new Mesh { name = "Plate", vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            plate.RecalculateBounds();
            // the mirror image is drawn before the floor, and the floor before the car's windows
            Plate("Floor", floor, Vector3.zero, Vector3.up, 160f, 160f, 0).sortingOrder = -1;

            // what the paint reflects: a large lamp above, and long low ones behind the camera, on the left and, reddish, on the
            // right, which draw the lines of the body. All fade out towards their edges: windows would show those as hard plates.
            void Lamp(string name, Vector3 at, float width, float height, Color color, float strength, Vector2 soft)
            {
                // drawn after the wall, which counts as the sky, except for the floor, which hides the wall
                var m = new Material(paint) { name = name, renderQueue = (int)RenderQueue.Transparent + (at.y > 0f ? 1 : 0) };
                Color c = color.linear * strength;
                m.SetVector(LightId, new Vector4(c.r, c.g, c.b, 1f));
                m.SetVector(SoftId, soft);
                Plate(name, m, at, at.y > 0f ? new Vector3(0f, 0.7f, 0f) - at : Vector3.up, width, height, OnlyReflected);
            }
            Color white = new Color(1f, 0.98f, 0.96f), cool = new Color(0.95f, 0.97f, 1f), red = new Color(1f, 0.616f, 0.58f);
            Lamp("Reflected floor", Vector3.zero, 120f, 120f, new Color(0.27f, 0.24f, 0.30f), 1f, Vector2.zero);
            Lamp("Lamp above", new Vector3(0f, 5.2f, -0.6f), 3.2f, 10f, white, 3.6f, new Vector2(0.5f, 0.5f));
            Lamp("Lamp behind the camera", new Vector3(0f, 3.9f, -9f), 18f, 3f, cool, 4.2f, new Vector2(0.3f, 0.5f));
            Lamp("Lamp on the left", new Vector3(-8f, 2.6f, -1f), 10f, 2f, white, 5f, new Vector2(0.3f, 0.5f));
            Lamp("Lamp on the right", new Vector3(8f, 2.4f, 1f), 10f, 1.8f, red, 4.6f, new Vector2(0.3f, 0.5f));
            cam.cullingMask &= ~(1 << OnlyReflected);

            probe = new GameObject("Studio reflections").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(transform, false);
            probe.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 256;
            probe.hdr = true;
            probe.size = Vector3.one * 60f;
            probe.importance = 10; // before the town's
            probe.nearClipPlane = 0.1f;
            probe.farClipPlane = 100f;
            probe.cullingMask = 1 << OnlyReflected;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
        }

        MeshRenderer Plate(string name, Material material, Vector3 at, Vector3 facing, float width, float height, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-facing, facing.y > 0.99f ? Vector3.forward : Vector3.up));
            go.transform.localScale = new Vector3(width, height, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = plate;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return r;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            table.Reset();
            fingers[0].down = fingers[1].down = false;

            look.Sun.transform.rotation = Quaternion.LookRotation(new Vector3(0.5f, -0.95f, 0.55f));
            look.Sun.color = new Color(1f, 0.97f, 0.93f);
            look.Sun.intensity = 1.25f;
            RenderSettings.skybox = wall;
            // the light of the lamps and of the room on dull surfaces, from above, from the side of the viewer and from below
            RenderSettings.ambientSkyColor = new Color(0.87f, 0.83f, 0.87f).gamma;
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.40f, 0.45f).gamma;
            RenderSettings.ambientGroundColor = new Color(0.075f, 0.055f, 0.087f).gamma;
            RenderSettings.fogStartDistance = 1000f;
            RenderSettings.fogEndDistance = 2000f;
            ShowCar();
            probeIn = 2;
        }

        /// <summary>Puts away the studio. Light and camera go back to whoever comes next.</summary>
        public void Close() => gameObject.SetActive(false);

        /// <summary>Another car has been put into the garage: it needs a mirror image, too.</summary>
        public void ShowCar()
        {
            Pose();
            if (mirror != null) Destroy(mirror.gameObject);
            mirror = new GameObject("Mirror image").transform;
            mirror.SetParent(transform, false);
            mirror.SetLocalPositionAndRotation(Vector3.zero, car.transform.rotation);
            mirror.localScale = new Vector3(1f, -1f, 1f);
            if (car.visual == null) return;
            var copy = Instantiate(car.visual.gameObject, mirror, false); // with the same materials, so it changes its paint as well
            Destroy(copy.GetComponent<CarVisual>());
            foreach (var r in copy.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sortingOrder = -2;
            }
        }

        void LateUpdate()
        {
            ReadFingers();
            Pose();
            if (probeIn > 0 && --probeIn == 0) probe.RenderProbe();
        }

        // ------------------------------------------------------------------------------------
        // Turning

        void ReadFingers()
        {
            var now = TouchZones.All();
            var before = (a: fingers[0].at, b: fingers[1].at);
            for (int i = 0; i < 2; i++)
            {
                if (!fingers[i].down) continue;
                fingers[i].down = false;
                foreach (var c in now) if (c.id == fingers[i].id && c.held && !c.began) { fingers[i].down = true; fingers[i].at = c.pos; }
            }
            float dt = Time.unscaledDeltaTime;
            if (fingers[0].down && fingers[1].down)
            {
                float was = Vector2.Distance(before.a, before.b), wide = Vector2.Distance(fingers[0].at, fingers[1].at);
                Vector2 from = OnScreen((before.a + before.b) * 0.5f), to = OnScreen((fingers[0].at + fingers[1].at) * 0.5f);
                table.Pinch(wide / Mathf.Max(was, 1f), from.x, from.y, to.x, to.y);
                Touched = true;
            }
            else if (fingers[0].down || fingers[1].down)
            {
                var way = (fingers[0].down ? fingers[0].at - before.a : fingers[1].at - before.b) / Screen.width;
                table.Drag(way.x, way.y, dt);
                Touched |= way.sqrMagnitude > 0f;
            }
            else table.Rest(dt);

            // new fingers count from the next frame on
            foreach (var c in now)
            {
                if (!c.began || !c.held || TouchZones.IsBlocked(c.pos)) continue;
                int free = !fingers[0].down ? 0 : !fingers[1].down ? 1 : -1;
                if (free >= 0) fingers[free] = new Finger { down = true, id = c.id, at = c.pos };
            }
            float wheel = TouchZones.Wheel(out var mouse);
            if (wheel != 0f && !TouchZones.IsBlocked(mouse)) { var at = OnScreen(mouse); table.Pinch(1f + 0.12f * Mathf.Sign(wheel), at.x, at.y, at.x, at.y); }
        }

        static Vector2 OnScreen(Vector2 pixel) => new Vector2(pixel.x / Screen.width * 2f - 1f, pixel.y / Screen.height * 2f - 1f);

        /// <summary>Car, mirror image and camera to where the turntable says.</summary>
        void Pose()
        {
            var nose = new Vector3(Mathf.Sin(table.Turn), 0f, -Mathf.Cos(table.Turn));
            car.Park(Vector3.zero, Quaternion.LookRotation(nose));
            if (mirror != null) mirror.localRotation = car.transform.rotation;
            var e = car.Entry;
            floor.SetVector(CarId, new Vector4(nose.x, nose.z, e.length * 0.5f, e.width * 0.5f));

            float far = table.Distance(e.length, e.width, e.height, cam.aspect), up = Turntable.Up;
            var eye = new Vector3(0f, Turntable.Middle + far * Mathf.Sin(table.Pitch), -far * Mathf.Cos(table.Pitch));
            float tilt = (table.Pitch + Mathf.Atan(Turntable.MiddleAt * up)) * Mathf.Rad2Deg;
            // coming closer is done with the lens, as with a photo camera: the car keeps its proportions
            var aim = new Vector3(table.LookX * up * cam.aspect, table.LookY * up, 1f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(tilt, 0f, 0f) * Quaternion.LookRotation(aim));
            cam.fieldOfView = 2f * Mathf.Atan(up / table.Zoom) * Mathf.Rad2Deg;
            // the sharper of the two shadow pictures for the car alone
            look.SetShadowRange((far + 3f) / 0.8f, far - 3.2f);
        }
    }
}
