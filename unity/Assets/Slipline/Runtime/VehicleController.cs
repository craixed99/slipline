using Slipline.Core;
using UnityEngine;

namespace Slipline
{
    /// <summary>
    /// Drives one car: runs the engine-free <see cref="DriftVehicleSim"/> at a fixed 120 Hz through
    /// <see cref="DriveSession"/> (independent of the frame rate), interpolates it for rendering, and
    /// animates the visuals: body roll and pitch from the simulated accelerations, steered front
    /// wheels and rolling tyres.
    ///
    /// Coordinates: the simulation's ground plane (x, y) maps to Unity (x, z). Its heading θ is
    /// counter-clockwise from +x, which is Unity yaw ψ = 90° − θ.
    /// </summary>
    public class VehicleController : MonoBehaviour
    {
        public VehicleTuning tuning;
        public SliderSteering steering;

        [Header("Visual rig (filled in by CarRig)")]
        public Transform body;
        public Transform[] frontWheels = new Transform[0];
        public Transform[] rearWheels = new Transform[0];

        [Header("Suspension feel")]
        [Tooltip("Body roll per g of lateral acceleration (degrees).")]
        public float rollPerG = 3.2f;
        [Tooltip("Body pitch per g of longitudinal acceleration (degrees).")]
        public float pitchPerG = 2.0f;
        public float suspensionFrequency = 2.2f;
        public float suspensionDamping = 0.55f;

        [Header("Test scene")]
        [Tooltip("Respawn on the road when the car leaves it (physics test scene).")]
        public bool respawnWhenOffRoad = true;
        public bool botDriving;

        public DriveSession Session { get; private set; }
        public DriftVehicleSim Sim { get; private set; }
        public float LastSteer { get; private set; }
        public int OffRoadCount { get; private set; }

        SteerBot bot = new SteerBot(analog: true);
        float wheelSpin, rearSpin;
        Vector2 rollPitch, rollPitchVel;

        public void Init(TrackPath track, float startS, float startSpeed)
        {
            if (tuning == null) tuning = VehicleTuning.CreateDefault();
            Sim = new DriftVehicleSim(tuning.parameters);
            Session = new DriveSession(Sim, track);
            Session.Respawn(startS, startSpeed);
            ApplyPose(1f);
        }

        VehicleInput ReadInput(DriveSession s)
        {
            float steer = botDriving ? bot.Update(s.car, s.track, s.q.s, DriveSession.Dt)
                                     : steering != null ? steering.Steer : 0f;
            LastSteer = steer;
            return VehicleInput.Auto(steer);
        }

        void Update()
        {
            if (Session == null) return;
            Sim.p = tuning.parameters; // live inspector edits
            Session.Advance(Time.deltaTime, ReadInput);
            if (Session.offRoad && respawnWhenOffRoad)
            {
                OffRoadCount++;
                Session.Respawn(Session.q.s, 12f);
            }
            ApplyPose(Session.Alpha);
            AnimateVisuals(Time.deltaTime);
        }

        /// <summary>World position of the car at render time (interpolated).</summary>
        public Vector3 RenderPosition { get; private set; }
        /// <summary>Heading at render time (rad, simulation convention).</summary>
        public float RenderTheta { get; private set; }

        void ApplyPose(float alpha)
        {
            var s = Session;
            float x = Mathf.Lerp(s.prevX, Sim.x, alpha);
            float y = Mathf.Lerp(s.prevY, Sim.y, alpha);
            float th = s.prevTheta + Mathf.DeltaAngle(s.prevTheta * Mathf.Rad2Deg, Sim.theta * Mathf.Rad2Deg) * Mathf.Deg2Rad * alpha;
            RenderPosition = new Vector3(x, 0f, y);
            RenderTheta = th;
            transform.SetPositionAndRotation(RenderPosition, Quaternion.Euler(0f, 90f - th * Mathf.Rad2Deg, 0f));
        }

        void AnimateVisuals(float dt)
        {
            // body roll/pitch: a damped spring toward the acceleration-driven target
            var target = new Vector2(Sim.ay / DriftVehicleSim.G * rollPerG, -Sim.ax / DriftVehicleSim.G * pitchPerG);
            float w = 2f * Mathf.PI * suspensionFrequency;
            var acc = (target - rollPitch) * (w * w) - rollPitchVel * (2f * suspensionDamping * w);
            rollPitchVel += acc * dt;
            rollPitch += rollPitchVel * dt;
            if (body != null)
                // positive ay = accelerating left, so the body leans right: in Unity a positive
                // rotation about +Z lifts the right side, hence the minus. Positive X = nose down.
                body.localRotation = Quaternion.Euler(rollPitch.y, 0f, -rollPitch.x);

            float r = Mathf.Max(0.2f, tuning.wheelRadius);
            wheelSpin = (wheelSpin + Sim.vLong / r * Mathf.Rad2Deg * dt) % 360f;
            float steerDeg = -Sim.steerAngle * Mathf.Rad2Deg; // positive sim steer = left = negative Unity yaw
            foreach (var t in frontWheels) if (t) t.localRotation = Quaternion.Euler(wheelSpin, steerDeg, 0f);
            // rear wheels spin faster than the road while sliding under power
            rearSpin = (rearSpin + Sim.vLong * (1f + Sim.rearSliding * 0.35f) / r * Mathf.Rad2Deg * dt) % 360f;
            foreach (var t in rearWheels) if (t) t.localRotation = Quaternion.Euler(rearSpin, 0f, 0f);
        }
    }
}
