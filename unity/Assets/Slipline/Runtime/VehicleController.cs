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
    /// counter-clockwise from +x, which is Unity yaw ψ = 90° − θ. Its height z is Unity's y.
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
        [Tooltip("Long, clean drifts behind the menu (ShowDriver).")]
        public bool showDriving;

        [Header("Game")]
        [Tooltip("False: no steering, feet on the brake (countdown, crash).")]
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
        bool ownsTuning, parked;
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
            bumpTime = -1f;
            parked = false;
            ApplyPose(1f);
        }

        /// <summary>Takes the car off the road: it stands still where it is put, until the next <see cref="Init"/>.</summary>
        public void Park(Vector3 at, Quaternion turn)
        {
            parked = true;
            RenderPosition = at;
            transform.SetPositionAndRotation(at, turn);
            if (visual != null) visual.Animate(0f, 0f, 0f, 0f, 0f, false);
        }

        VehicleInput ReadInput(DriveSession s)
        {
            var inp = showDriving ? show.Update(s.car, s.track, s.q, DriveSession.Dt)
                    : VehicleInput.Auto(botDriving ? bot.Update(s.car, s.track, s.q.s, DriveSession.Dt)
                                       : steering != null ? steering.Steer : 0f);
            if (!controlsEnabled) inp = new VehicleInput { brake = 1f }; // waiting for the start, or stopping after a crash
            LastSteer = inp.steer;
            LastThrottle = inp.throttle;
            return inp;
        }

        void Update()
        {
            if (Session == null || parked) return;
            Sim.p = tuning.parameters; // live inspector edits
            Session.Advance(Time.deltaTime, ReadInput);
            if (Session.offRoad && respawnWhenOffRoad)
            {
                OffRoadCount++;
                Session.Respawn(Session.q.s, 12f);
                show.Reset();
                bumpTime = -1f;
            }
            ApplyPose(Session.Alpha);
            AnimateVisuals(Time.deltaTime);
        }

        /// <summary>World position of the car at render time (interpolated).</summary>
        public Vector3 RenderPosition { get; private set; }
        /// <summary>Heading at render time (rad, simulation convention).</summary>
        public float RenderTheta { get; private set; }

        // the ground under the wheels, compared with a level road at the same slope: how much higher, and tilted how
        Vector3 bump; // m, degrees along the car (+ = nose up), degrees across it (+ = left side up)
        Vector4 under; // the same for each wheel (m)
        /// <summary>How fast a wheel has gone up or down a kerb since this was last read (m/s).</summary>
        public float KerbHit { get; set; }
        float bumpTime = -1f; // < 0: jump to the ground instead of easing to it

        /// <summary>
        /// Puts the car on the ground: on the road's slope, and over kerbs with each wheel where the ground is under it.
        /// Only the kerbs are smoothed a little, as tyres and springs do; following the slope late would make it float.
        /// </summary>
        void ApplyPose(float alpha)
        {
            var s = Session;
            float x = Mathf.Lerp(s.prevX, Sim.x, alpha);
            float y = Mathf.Lerp(s.prevY, Sim.y, alpha);
            float th = s.prevTheta + Mathf.DeltaAngle(s.prevTheta * Mathf.Rad2Deg, Sim.theta * Mathf.Rad2Deg) * Mathf.Deg2Rad * alpha;
            float c = Mathf.Cos(th), sn = Mathf.Sin(th), hc = Mathf.Cos(s.q.heading), hs = Mathf.Sin(s.q.heading);
            float at = s.q.s + (x - s.prevX) * hc + (y - s.prevY) * hs, z = s.track.Z(at), grade = s.track.Grade(at);

            float front = tuning.parameters.cgToFront, rear = tuning.parameters.cgToRear, side = tuning.trackWidth * 0.5f;
            float Wheel(float along, float left)
            {
                float dx = c * along - sn * left, dy = sn * along + c * left;
                return GroundAt(x + dx, y + dy) - z - grade * (dx * hc + dy * hs);
            }
            float fl = Wheel(front, side), fr = Wheel(front, -side), rl = Wheel(-rear, side), rr = Wheel(-rear, -side);
            var now = new Vector3((fl + fr + rl + rr) * 0.25f,
                                  Mathf.Atan2((fl + fr - rl - rr) * 0.5f, front + rear) * Mathf.Rad2Deg,
                                  Mathf.Atan2((fl + rl - fr - rr) * 0.5f, 2f * side) * Mathf.Rad2Deg);
            var wheels = new Vector4(fl, fr, rl, rr);
            if (bumpTime >= 0f && Time.deltaTime > 0f)
                for (int i = 0; i < 4; i++) KerbHit = Mathf.Max(KerbHit, Mathf.Abs(wheels[i] - under[i]) / Time.deltaTime);
            under = wheels;
            bump = bumpTime < 0f ? now : Vector3.Lerp(bump, now, 1f - Mathf.Exp(-22f * Time.deltaTime));
            bumpTime = s.time;

            RenderPosition = new Vector3(x, z + bump.x, y);
            RenderTheta = th;
            // forwards and to the right on the slope of the road; the kerbs tilt the car on top of that
            var ahead = new Vector3(c, grade * (c * hc + sn * hs), sn);
            var right = new Vector3(sn, grade * (sn * hc - c * hs), -c);
            transform.SetPositionAndRotation(RenderPosition,
                Quaternion.LookRotation(ahead, Vector3.Cross(ahead, right)) * Quaternion.Euler(-bump.y, 0f, -bump.z));
        }

        /// <summary>Height of the ground at a place near the car (simulation coordinates).</summary>
        float GroundAt(float x, float y)
        {
            var s = Session; var q = s.q;
            float c = Mathf.Cos(q.heading), sn = Mathf.Sin(q.heading), dx = x - s.prevX, dy = y - s.prevY;
            return s.track.Ground(q.s + dx * c + dy * sn, q.lateral - dx * sn + dy * c);
        }

        /// <summary>Height of the ground under a world point near the car.</summary>
        public float GroundAt(Vector3 p) => Session != null ? GroundAt(p.x, p.z) : 0f;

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
