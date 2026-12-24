using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Portrait chase camera, matched to Drifto recordings (docs/drifto-reference.md): low behind the car,
    /// the car a little below the middle of the screen. In a drift it does what Drifto's does: the view turns
    /// with the car's direction of travel (not its nose, not the road ahead), about a quarter of a second
    /// behind, so the car is seen sideways at its drift angle and the smoke trails run straight down the
    /// screen. No roll. Three presets (Close / Regular / Far) change only the distance.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public enum Preset { Close, Regular, Far }

        [System.Serializable]
        public struct Framing
        {
            [Tooltip("Camera height above the car (m).")] public float height;
            [Tooltip("Horizontal distance behind the car (m).")] public float distance;
            [Tooltip("Vertical field of view (degrees). Portrait screens use the vertical FOV.")] public float fov;
            [Tooltip("Where the car sits on screen: -1 bottom edge, 0 centre, 1 top edge.")]
            [Range(-0.9f, 0.2f)] public float carScreenY;
        }

        public Preset preset = Preset.Regular;
        // Matched to two Drifto recordings (docs/drifto-reference.md): a low chase camera about 21 degrees
        // down to the car, horizon about 28% from the top, the car about 25% of the screen width and
        // 57% down the screen.
        public Framing close = new Framing { height = 4f, distance = 10f, fov = 65f, carScreenY = -0.15f };
        public Framing regular = new Framing { height = 4.7f, distance = 12.1f, fov = 65f, carScreenY = -0.15f };
        public Framing far = new Framing { height = 6.2f, distance = 15f, fov = 65f, carScreenY = -0.18f };

        [Header("Behaviour")]
        [Tooltip("0 = follow the car's travel direction, 1 = follow the road ahead.")]
        [Range(0f, 1f)] public float roadBias = 0f; // Drifto follows the car's travel, not the road ahead
        [Tooltip("How far ahead along the road the camera looks for its heading (seconds of travel).")]
        public float roadLookTime = 1.1f;
        [Tooltip("How quickly the view turns to the direction of travel (1/s). Drifto: about a quarter-second lag.")]
        public float yawSmoothing = 4f;
        public float positionSmoothing = 9f;
        [Tooltip("Degrees of roll into a drift.")]
        public float driftRoll = 0f; // Drifto's camera doesn't roll
        [Tooltip("Extra field of view at top speed.")]
        public float speedFov = 3f;
        public bool shake = true;
        public float shakeAmount = 0.06f;

        public VehicleController target;
        Camera cam;
        float yaw;     // Unity yaw (degrees)
        float roll;
        Vector3 pos;
        bool init;

        void Awake() { cam = GetComponent<Camera>(); }

        [Tooltip("Menus: frame the car with this instead of the preset (car higher on screen).")]
        public bool useCustom;
        public Framing custom = new Framing { height = 8f, distance = 12f, fov = 52f, carScreenY = 0.05f };

        Framing Current => useCustom ? custom : preset == Preset.Close ? close : preset == Preset.Far ? far : regular;

        /// <summary>Show the car higher up the screen, for menus (null: back to the gameplay preset).</summary>
        public void SetMenuFraming(float? carScreenY, float height = 8f, float distance = 12f)
        {
            useCustom = carScreenY.HasValue;
            if (useCustom) custom = new Framing { height = height, distance = distance, fov = 52f, carScreenY = carScreenY.Value };
        }

        /// <summary>Jump to the target next frame instead of easing (after a respawn or a new run).</summary>
        public void Snap() => init = false;

        public void Cycle() => preset = (Preset)(((int)preset + 1) % 3);

        /// <summary>
        /// Pitch (degrees below horizontal) that puts the car at carScreenY: the angle down to the car
        /// minus the angle that screen height is below the view centre. Everything above the car on
        /// screen is road ahead.
        /// </summary>
        public static float PitchFor(Framing f, float verticalFov)
        {
            float toCar = Mathf.Atan2(f.height, f.distance);
            float offset = Mathf.Atan(-f.carScreenY * Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad));
            return (toCar - offset) * Mathf.Rad2Deg;
        }

        void LateUpdate()
        {
            if (target == null || target.Session == null) return;
            var sim = target.Sim;
            var ses = target.Session;
            var f = Current;
            float dt = Time.deltaTime;

            // heading to look along: travel direction blended with the road ahead
            float travel = sim.speed > 2f ? Mathf.Atan2(sim.vy, sim.vx) : target.RenderTheta;
            var ahead = ses.track.PointAt(ses.q.s + 6f + sim.speed * roadLookTime);
            float road = ahead.heading;
            float blendRad = travel + Mathf.DeltaAngle(travel * Mathf.Rad2Deg, road * Mathf.Rad2Deg) * Mathf.Deg2Rad * roadBias;
            float targetYaw = 90f - blendRad * Mathf.Rad2Deg;
            if (!init) { yaw = targetYaw; }
            yaw = Mathf.LerpAngle(yaw, targetYaw, 1f - Mathf.Exp(-yawSmoothing * dt));

            var fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var carPos = target.RenderPosition;
            // behind and above the car; the pitch below puts the car at carScreenY on screen
            var want = carPos - fwd * f.distance + Vector3.up * f.height;
            pos = init ? Vector3.Lerp(pos, want, 1f - Mathf.Exp(-positionSmoothing * dt)) : want;
            init = true;

            float rollTarget = Mathf.Clamp(-sim.slipAngle * Mathf.Rad2Deg / 40f, -1f, 1f) * driftRoll;
            roll = Mathf.Lerp(roll, rollTarget, 1f - Mathf.Exp(-3f * dt));

            var p = pos;
            if (shake && sim.rearSliding > 0.3f)
            {
                float a = shakeAmount * (sim.rearSliding - 0.3f) * Mathf.Clamp01(sim.speed / 25f);
                p += new Vector3(Mathf.PerlinNoise(Time.time * 23f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 21f) - 0.5f, 0f) * a;
            }
            float fov = f.fov;
            if (cam != null)
            {
                float speedK = Mathf.Clamp01(sim.speed / Mathf.Max(1f, sim.p.topSpeed));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, f.fov + speedFov * speedK * speedK, 1f - Mathf.Exp(-2f * dt));
                fov = cam.fieldOfView;
            }
            transform.SetPositionAndRotation(p, Quaternion.Euler(PitchFor(f, fov), yaw, roll));
        }
    }
}
