using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Portrait chase camera with the behaviour measured in Drifto recordings (docs/drifto-reference.md,
    /// "Camera"): rigidly behind the car at a fixed height, distance and tilt. The view turns with the car's
    /// nose almost at once (0.085 s behind) and the camera swings round behind it a moment later (0.13 s), so
    /// in a drift the road slides across the screen while the car itself hardly turns on it. The view widens
    /// with speed. No roll. The presets (Close / Regular / Far) scale the distance; Regular is Drifto's.
    /// Where a house or tree is in the way it swings round less (<see cref="CameraArm"/>).
    ///
    /// Menus use their own framing: turning gently with the direction of travel.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public enum Preset { Close, Regular, Far }

        public Preset preset = Preset.Regular;

        [Header("Driving (Regular = as measured)")]
        [Tooltip("Camera height above the car (m).")]
        public float height = 3.84f;
        [Tooltip("Horizontal distance behind the car (m).")]
        public float distance = 8.34f;
        [Tooltip("Tilt below the horizon (degrees).")]
        public float pitch = 20.15f;
        [Tooltip("Vertical field of view at a standstill (degrees). Portrait screens use the vertical one.")]
        public float fov = 63.2f;
        [Tooltip("Extra field of view per km/h (degrees).")]
        public float fovPerKmh = 0.173f;
        public float maxFov = 86f;
        [Tooltip("How far the view turns behind the car's nose (s).")]
        public float viewLag = 0.085f;
        [Tooltip("How far the camera's place behind the car trails the nose (s).")]
        public float orbitLag = 0.13f;
        [Tooltip("Distance of the Close and Far presets, relative to Regular.")]
        public float closeScale = 0.8f, farScale = 1.3f;
        [Tooltip("Slight shake in very deep slides (m).")]
        public float shakeAmount = 0.04f;

        /// <summary>Menu framing: the car at a chosen height on the screen.</summary>
        [System.Serializable]
        public struct Framing
        {
            public float height, distance, fov;
            [Tooltip("Where the car sits on screen: -1 bottom edge, 0 centre, 1 top edge.")]
            [Range(-0.9f, 0.9f)] public float carScreenY;
        }
        [Header("Menus")]
        public bool menuFraming;
        public Framing menu = new Framing { height = 2.9f, distance = 8.2f, fov = 60f, carScreenY = 0.1f };
        [Tooltip("How quickly the menu view turns to the direction of travel (1/s).")]
        public float menuYawRate = 3f;

        public VehicleController target;
        Camera cam;
        float viewYaw, orbitYaw; // Unity yaw (degrees)
        float shownFov;
        readonly CameraArm arm = new CameraArm();
        bool init;

        void Awake() { cam = GetComponent<Camera>(); }

        /// <summary>Show the car higher up the screen, for menus (null: back to the driving camera).</summary>
        public void SetMenuFraming(Framing? framing)
        {
            menuFraming = framing.HasValue;
            if (menuFraming) menu = framing.Value;
        }

        /// <summary>Jump to the target next frame instead of easing (after a respawn or a new run).</summary>
        public void Snap() => init = false;

        public void Cycle() => preset = (Preset)(((int)preset + 1) % 3);

        /// <summary>Tilt (degrees below horizontal) that puts the car at carScreenY.</summary>
        static float PitchFor(Framing f, float verticalFov)
        {
            float toCar = Mathf.Atan2(f.height, f.distance);
            float offset = Mathf.Atan(-f.carScreenY * Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad));
            return (toCar - offset) * Mathf.Rad2Deg;
        }

        /// <summary>Share of the way a first-order lag of <paramref name="seconds"/> covers in one frame.</summary>
        static float Ease(float dt, float seconds) => 1f - Mathf.Exp(-dt / Mathf.Max(1e-3f, seconds));

        void LateUpdate()
        {
            if (target == null || target.Session == null) return;
            var sim = target.Sim;
            float dt = Time.deltaTime;

            float nose = 90f - target.RenderTheta * Mathf.Rad2Deg;
            float h, d, wantFov, next;
            if (menuFraming)
            {
                float travel = sim.speed > 2f ? 90f - Mathf.Atan2(sim.vy, sim.vx) * Mathf.Rad2Deg : nose;
                viewYaw = init ? Mathf.LerpAngle(viewYaw, travel, Ease(dt, 1f / menuYawRate)) : travel;
                orbitYaw = next = viewYaw;
                h = menu.height; d = menu.distance; wantFov = menu.fov;
            }
            else
            {
                viewYaw = init ? Mathf.LerpAngle(viewYaw, nose, Ease(dt, viewLag)) : nose;
                orbitYaw = init ? Mathf.LerpAngle(orbitYaw, nose, Ease(dt, orbitLag)) : nose;
                next = nose;
                float scale = preset == Preset.Close ? closeScale : preset == Preset.Far ? farScale : 1f;
                h = height * scale; d = distance * scale;
                wantFov = Mathf.Min(maxFov, fov + fovPerKmh * sim.speed * 3.6f);
            }
            shownFov = init ? Mathf.Lerp(shownFov, wantFov, Ease(dt, 0.25f)) : wantFov;
            if (cam != null) cam.fieldOfView = shownFov;

            // the simulation counts angles to the left, from east; Unity to the right, from north
            var at = target.RenderPosition; var drive = target.Session;
            if (!init) arm.Reset();
            arm.Update(drive.track, drive.track.Query(at.x, at.z, drive.q.index), at.x, at.z, sim.vx, sim.vy,
                (90f - orbitYaw) * Mathf.Deg2Rad, (90f - next) * Mathf.Deg2Rad, d, dt);
            float turn = -arm.Turn * Mathf.Rad2Deg;
            init = true;

            var p = at - Quaternion.Euler(0f, orbitYaw + turn, 0f) * Vector3.forward * (d * arm.Share) + Vector3.up * (h * arm.Share);
            float deep = menuFraming ? 0f : Mathf.Clamp01((sim.DriftDeg - 38f) / 20f) * Mathf.Clamp01(sim.speed / 20f);
            if (deep > 0f)
                p += new Vector3(Mathf.PerlinNoise(Time.time * 23f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 21f) - 0.5f, 0f) * (shakeAmount * deep);
            transform.SetPositionAndRotation(p, Quaternion.Euler(menuFraming ? PitchFor(menu, shownFov) : pitch, viewYaw + turn, 0f));
        }
    }
}
