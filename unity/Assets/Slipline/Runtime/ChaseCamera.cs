using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Portrait chase camera. High and behind, looking down the road, with the car in the lower
    /// middle of the screen.
    ///
    /// Three presets (Close / Regular / Far) match the reference's camera options. Unlike a plain
    /// follow camera, the view direction blends the car's direction of travel with the road
    /// heading ahead, so the next corner stays in view while the car is sideways. That fixes the
    /// main camera complaint recorded in docs/drifto-reference.md.
    /// </summary>
    public class ChaseCamera : MonoBehaviour
    {
        public enum Preset { Close, Regular, Far }

        [System.Serializable]
        public struct Framing
        {
            public float height, distance, pitch, fov, lookAhead;
        }

        public Preset preset = Preset.Regular;
        public Framing close = new Framing { height = 7.5f, distance = 8.5f, pitch = 38f, fov = 54f, lookAhead = 7f };
        public Framing regular = new Framing { height = 11f, distance = 11f, pitch = 44f, fov = 52f, lookAhead = 10f };
        public Framing far = new Framing { height = 16f, distance = 14f, pitch = 50f, fov = 50f, lookAhead = 13f };

        [Header("Behaviour")]
        [Tooltip("0 = follow the car's travel direction, 1 = follow the road ahead.")]
        [Range(0f, 1f)] public float roadBias = 0.55f;
        [Tooltip("How far ahead along the road the camera looks for its heading (seconds of travel).")]
        public float roadLookTime = 1.1f;
        public float yawSmoothing = 3.2f;
        public float positionSmoothing = 9f;
        [Tooltip("Degrees of roll into a drift.")]
        public float driftRoll = 2.2f;
        [Tooltip("Extra field of view at top speed.")]
        public float speedFov = 6f;
        public bool shake = true;
        public float shakeAmount = 0.06f;

        public VehicleController target;
        Camera cam;
        float yaw;     // Unity yaw (degrees)
        float roll;
        Vector3 pos;
        bool init;

        void Awake() { cam = GetComponent<Camera>(); }

        Framing Current => preset == Preset.Close ? close : preset == Preset.Far ? far : regular;

        public void Cycle() => preset = (Preset)(((int)preset + 1) % 3);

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
            // aim point ahead of the car so the car sits in the lower part of the portrait screen
            var aim = carPos + fwd * f.lookAhead;
            var want = aim - fwd * f.distance + Vector3.up * f.height;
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
            transform.SetPositionAndRotation(p, Quaternion.Euler(f.pitch, yaw, roll));
            if (cam != null)
            {
                float speedK = Mathf.Clamp01(sim.speed / Mathf.Max(1f, sim.p.topSpeed));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, f.fov + speedFov * speedK * speedK, 1f - Mathf.Exp(-2f * dt));
            }
        }
    }
}
