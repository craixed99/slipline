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

        [Header("Visuals")]
        [Tooltip("Detailed model (CarVisual.Create). When missing, the placeholder rig below is used.")]
        public CarVisual visual;
        [Tooltip("Placeholder rig (CarRig), only used without a detailed model.")]
        public Transform body;
        public Transform[] frontWheels = new Transform[0];
        public Transform[] rearWheels = new Transform[0];

        [Header("Suspension feel")]
        [Tooltip("Body roll per g of lateral acceleration (degrees). 1.7 as measured in Drifto: about 3° in a hard drift.")]
        public float rollPerG = 1.7f;
        [Tooltip("Body pitch per g of longitudinal acceleration (degrees).")]
        public float pitchPerG = 1.5f;
        public float suspensionFrequency = 2.2f;
        public float suspensionDamping = 0.55f;

        [Header("Test scene")]
        [Tooltip("Respawn on the road when the car leaves it (physics test scene).")]
        public bool respawnWhenOffRoad = true;
        public bool botDriving;
        [Tooltip("Long, clean drifts on the menu road (ShowRoad).")]
        public bool showDriving;

        [Header("Game")]
        [Tooltip("False: no steering or throttle (countdown, crash).")]
        public bool controlsEnabled = true;

        public DriveSession Session { get; private set; }
        public DriftVehicleSim Sim { get; private set; }
        public float LastSteer { get; private set; }
        public int OffRoadCount { get; private set; }
        public float LastThrottle { get; private set; }
        /// <summary>The car from the catalogue now fitted (null for the default rig).</summary>
        public CarEntry Entry { get; private set; }

        readonly SteerBot bot = new SteerBot { style = 0.35f }; // any road: run-out after the finish, developer overlay
        readonly ShowDriver show = new ShowDriver();            // the menu
        bool ownsTuning;
        float wheelSpin, rearSpin;
        Vector2 rollPitch, rollPitchVel;

        public void Init(TrackPath track, float startS, float startSpeed)
        {
            if (tuning == null) tuning = VehicleTuning.CreateDefault();
            Sim = new DriftVehicleSim(tuning.parameters);
            Session = new DriveSession(Sim, track);
            Session.Respawn(startS, startSpeed);
            show.Reset();
            rollPitch = rollPitchVel = Vector2.zero;
            ApplyPose(1f);
        }

        /// <summary>Drives on for a moment unseen, so that a scene can open in the middle of a drift.</summary>
        public void RunAhead(float seconds)
        {
            for (int i = 0; i < seconds / DriveSession.Dt; i++) Session.StepOnce(ReadInput(Session));
            ApplyPose(1f);
        }

        VehicleInput ReadInput(DriveSession s)
        {
            float steer = showDriving ? show.Update(s.car, s.track, s.q, DriveSession.Dt)
                                     : botDriving ? bot.Update(s.car, s.track, s.q.s, DriveSession.Dt)
                                     : steering != null ? steering.Steer : 0f;
            if (!controlsEnabled) { LastSteer = 0f; LastThrottle = 0f; return default; }
            LastSteer = steer;
            var inp = VehicleInput.Auto(steer);
            LastThrottle = inp.throttle;
            return inp;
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
                show.Reset();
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
            var yaw = Quaternion.Euler(0f, 90f - th * Mathf.Rad2Deg, 0f);
            var track = s.track;
            if (track.Elevation == null)
            {
                RenderPosition = new Vector3(x, 0f, y);
                RenderTheta = th;
                transform.SetPositionAndRotation(RenderPosition, yaw);
                return;
            }
            // sloping road: sit on it, tilted to the road's grade (in the road's direction)
            float hs = s.q.heading;
            float along = (x - Sim.x) * Mathf.Cos(hs) + (y - Sim.y) * Mathf.Sin(hs); // interpolation offset
            float rs = s.q.s + along;
            float grade = track.Grade(rs);
            RenderPosition = new Vector3(x, track.Z(rs), y);
            RenderTheta = th;
            var roadDir = new Vector3(Mathf.Cos(hs), 0f, Mathf.Sin(hs));
            var normal = (Vector3.up - roadDir * grade).normalized;
            transform.SetPositionAndRotation(RenderPosition, Quaternion.FromToRotation(Vector3.up, normal) * yaw);
        }

        /// <summary>Height of the road surface under a world point near the car (0 on flat levels).</summary>
        public float GroundAt(Vector3 p)
        {
            var s = Session;
            if (s == null || s.track.Elevation == null) return 0f;
            float hs = s.q.heading;
            float along = (p.x - Sim.x) * Mathf.Cos(hs) + (p.z - Sim.y) * Mathf.Sin(hs);
            return s.track.Z(s.q.s + along);
        }

        /// <summary>Swap the car: handling from the catalogue and its detailed model (placeholder if missing).</summary>
        public void SetCar(CarEntry entry, int paint)
        {
            Entry = entry;
            if (visual != null) Destroy(visual.gameObject);
            foreach (Transform child in transform) Destroy(child.gameObject);
            body = null; frontWheels = new Transform[0]; rearWheels = new Transform[0];
            // work on a copy, so switching cars never rewrites the tuning asset (in the Editor it would persist)
            if (!ownsTuning) { tuning = Instantiate(tuning); ownsTuning = true; }
            tuning.parameters = entry.physics.WithGameTune();
            tuning.displayName = entry.displayName;
            tuning.wheelRadius = entry.wheelRadius;
            tuning.bodyLength = entry.length; tuning.bodyWidth = entry.width; tuning.bodyHeight = entry.height;
            if (Sim != null) Sim.p = tuning.parameters;
            visual = CarVisual.Create(transform, entry, paint);
            if (visual == null) CarRig.Build(this, entry.paints.Length > 0 ? entry.paints[paint % entry.paints.Length].color : Color.grey);
        }

        const float MaxRoll = 3.2f, MaxPitch = 2f; // degrees, at the most extreme

        void AnimateVisuals(float dt)
        {
            // body roll/pitch: a damped spring toward the acceleration-driven target
            var target = new Vector2(Sim.ay / DriftVehicleSim.G * rollPerG, -Sim.ax / DriftVehicleSim.G * pitchPerG);
            target.x = Mathf.Clamp(target.x, -MaxRoll, MaxRoll);
            target.y = Mathf.Clamp(target.y, -MaxPitch, MaxPitch);
            float w = 2f * Mathf.PI * suspensionFrequency;
            // fixed small steps (semi-implicit): a single big step at a low frame rate or after a
            // hitch would overshoot and grow until the body flipped over
            float left = Mathf.Min(dt, 0.25f);
            while (left > 0f)
            {
                float h = Mathf.Min(left, 1f / 240f);
                var acc = (target - rollPitch) * (w * w) - rollPitchVel * (2f * suspensionDamping * w);
                rollPitchVel += acc * h;
                rollPitch += rollPitchVel * h;
                left -= h;
            }
            rollPitch.x = Mathf.Clamp(rollPitch.x, -MaxRoll * 1.5f, MaxRoll * 1.5f);
            rollPitch.y = Mathf.Clamp(rollPitch.y, -MaxPitch * 1.5f, MaxPitch * 1.5f);
            if (body != null)
                // positive ay = accelerating left, so the body leans right: in Unity a positive
                // rotation about +Z lifts the right side, hence the minus. Positive X = nose down.
                body.localRotation = Quaternion.Euler(rollPitch.y, 0f, -rollPitch.x);

            float r = Mathf.Max(0.2f, visual != null ? visual.Entry.wheelRadius : tuning.wheelRadius);
            wheelSpin = (wheelSpin + Sim.vLong / r * Mathf.Rad2Deg * dt) % 360f;
            float steerDeg = -Sim.steerAngle * Mathf.Rad2Deg; // positive sim steer = left = negative Unity yaw
            // rear wheels spin faster than the road while sliding under power
            rearSpin = (rearSpin + Sim.vLong * (1f + Sim.rearSliding * 0.35f) / r * Mathf.Rad2Deg * dt) % 360f;
            if (visual != null)
            {
                visual.Animate(rollPitch.x, rollPitch.y, steerDeg, wheelSpin, rearSpin, Sim.ax < -3f);
                return;
            }
            foreach (var t in frontWheels) if (t) t.localRotation = Quaternion.Euler(wheelSpin, steerDeg, 0f);
            foreach (var t in rearWheels) if (t) t.localRotation = Quaternion.Euler(rearSpin, 0f, 0f);
        }
    }
}
