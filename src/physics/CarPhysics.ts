/**
 * Custom 2D vehicle dynamics (bicycle model) tuned for controllable drifting.
 *
 * World is 2D (x, y), heading `theta` CCW from +x. Positive steer = left.
 * Forces are computed in the car frame and integrated in world frame, so
 * momentum is naturally preserved when the body rotates.
 *
 * Key ingredients:
 *  - Nonlinear tire curve: linear grip -> peak -> falls to a lower sliding
 *    coefficient. The falloff is what makes the rear "break loose" and stay
 *    loose (hysteresis) until the slip angle comes back down.
 *  - Friction circle on the driven rear axle: throttle eats lateral grip,
 *    so power keeps the tail out.
 *  - Longitudinal weight transfer.
 *  - Speed-sensitive steering lock and a steering rack with finite speed.
 *  - Caster / counter-steer assist: the front wheels naturally align with
 *    the front axle's direction of travel, so player input is *relative to
 *    the slide*. Release = car self-straightens, hold = holds/increases
 *    angle, opposite = counter-steer and transition.
 *  - Soft anti-spin torque beyond a max body slip angle.
 */

import type { CarSpec } from '../cars/cars';

export interface CarInput {
  steer: number;      // -1..1 (positive = left)
  throttle: number;   // 0..1
  brake: number;      // 0..1
  handbrake: number;  // 0..1
}

export const G = 9.81;

function tireCurve(alpha: number, peak: number, slide: number): number {
  // normalised lateral force (0..1) as function of |slip angle|
  const x = Math.abs(alpha) / peak;
  let f: number;
  if (x <= 1) f = Math.sin(x * Math.PI * 0.5);
  else {
    const t = Math.min(1, (x - 1) / 3.0);
    const s = t * t * (3 - 2 * t);
    f = 1 - (1 - slide) * s;
  }
  return alpha >= 0 ? f : -f;
}

export class CarPhysics {
  spec: CarSpec;
  x = 0; y = 0; theta = Math.PI / 2;
  vx = 0; vy = 0;           // world velocity
  r = 0;                    // yaw rate (rad/s)
  steerAngle = 0;           // actual front wheel angle (rad)
  steerInput = 0;           // smoothed player steer
  ax = 0; ay = 0;           // body-frame accelerations (for weight transfer / visuals)
  // outputs
  speed = 0;
  vLong = 0; vLat = 0;
  slipAngle = 0;            // body slip angle (rad), + = velocity points left of heading
  rearSlip = 0;             // rear axle slip angle
  frontSlip = 0;
  rearSliding = 0;          // 0..1 how much rear is beyond peak
  frontSliding = 0;
  surfaceGrip = 1;          // 1 asphalt, lower on grass
  surfaceDrag = 0;
  engineForce = 0;
  private prevBeta = 0;

  constructor(spec: CarSpec) { this.spec = spec; }

  reset(x: number, y: number, theta: number, speed: number) {
    this.x = x; this.y = y; this.theta = theta;
    this.vx = Math.cos(theta) * speed; this.vy = Math.sin(theta) * speed;
    this.r = 0; this.steerAngle = 0; this.steerInput = 0; this.ax = 0; this.ay = 0;
    this.slipAngle = 0; this.prevBeta = 0; this.rearSliding = 0; this.frontSliding = 0;
  }

  step(inp: CarInput, dt: number) {
    const s = this.spec;
    const L = s.cgToFront + s.cgToRear;
    const c = Math.cos(this.theta), sn = Math.sin(this.theta);

    // body-frame velocity
    let vl = this.vx * c + this.vy * sn;     // forward
    let vt = -this.vx * sn + this.vy * c;    // left
    const speed = Math.hypot(vl, vt);
    const vxs = Math.max(Math.abs(vl), 2.0);

    // --- steering -------------------------------------------------------
    // input smoothing: fast attack, slightly faster release (feels snappy)
    const target = inp.steer;
    const rate = (Math.abs(target) > Math.abs(this.steerInput) && Math.sign(target) === Math.sign(this.steerInput || target))
      ? s.steerAttack : s.steerRelease;
    this.steerInput += Math.max(-rate * dt, Math.min(rate * dt, target - this.steerInput));

    const speedFactor = 1 / (1 + Math.max(0, speed - 5) / s.steerSpeedRef);
    const lock = s.maxSteer * speedFactor;
    // caster alignment: angle of front axle velocity relative to heading
    const frontVelAngle = Math.atan2(vt + s.cgToFront * this.r, vxs);
    const assistGate = Math.min(1, Math.max(0, (speed - 3) / 6));
    const caster = Math.max(-s.maxCounter, Math.min(s.maxCounter, frontVelAngle)) * s.counterAssist * assistGate;
    const desired = caster + this.steerInput * lock;
    const rackRate = s.rackSpeed;
    this.steerAngle += Math.max(-rackRate * dt, Math.min(rackRate * dt, desired - this.steerAngle));
    const delta = this.steerAngle;

    // --- loads -----------------------------------------------------------
    const wt = s.cgHeight / L * s.mass * this.ax * 0.6;
    const fzF = Math.max(0.2 * s.mass * G, s.mass * G * s.cgToRear / L - wt);
    const fzR = Math.max(0.2 * s.mass * G, s.mass * G * s.cgToFront / L + wt);

    // --- slip angles -------------------------------------------------------
    const dir = vl >= -0.5 ? 1 : -1;
    const alphaF = Math.atan2(vt + s.cgToFront * this.r, vxs) - delta * dir;
    const alphaR = Math.atan2(vt - s.cgToRear * this.r, vxs);
    this.frontSlip = alphaF; this.rearSlip = alphaR;

    const mu = s.grip * this.surfaceGrip;
    const hb = inp.handbrake;
    const muR = mu * s.rearGripBias * (1 - hb * (1 - s.handbrakeGrip));

    // --- longitudinal (rear drive) -----------------------------------------
    const topRatio = Math.min(1, Math.max(0, vl / s.topSpeed));
    // power curve: strong at low speed, tapering to 0 at top speed
    let drive = inp.throttle * s.engineForce * (1 - topRatio * topRatio * 0.92) * (1 - hb * 0.7);
    if (vl > s.topSpeed) drive = 0;
    let brakeF = 0;
    if (inp.brake > 0 && Math.abs(vl) > 0.3) brakeF = -Math.sign(vl) * inp.brake * s.brakeForce;
    if (hb > 0 && Math.abs(vl) > 0.3) brakeF += -Math.sign(vl) * hb * s.handbrakeForce;
    const fd = s.frontDrive;
    let fxR = drive * (1 - fd) + brakeF;
    let fxF = drive * fd;
    const maxF = mu * fzF;
    if (Math.abs(fxF) > maxF * 0.9) fxF = Math.sign(fxF) * maxF * 0.9;
    const maxR = muR * fzR;
    if (Math.abs(fxR) > maxR) fxR = Math.sign(fxR) * maxR;
    this.engineForce = drive;

    // --- lateral forces ------------------------------------------------------
    const usageF = Math.min(0.95, Math.abs(fxF) / Math.max(1, maxF));
    let fyF = -tireCurve(alphaF, s.peakSlipFront, s.slideRatioFront) * mu * fzF * Math.sqrt(1 - usageF * usageF * 0.6);
    // friction circle on the rear: longitudinal usage reduces lateral capacity
    const usage = Math.min(0.98, Math.abs(fxR) / Math.max(1, maxR));
    const latCap = Math.sqrt(1 - usage * usage * s.powerOversteer);
    let fyR = -tireCurve(alphaR, s.peakSlipRear, s.slideRatioRear) * muR * fzR * latCap;

    this.frontSliding = Math.min(1, Math.max(0, (Math.abs(alphaF) / s.peakSlipFront - 1)));
    this.rearSliding = Math.min(1, Math.max(0, (Math.abs(alphaR) / s.peakSlipRear - 1) * 0.8));

    // --- aero/rolling ------------------------------------------------------
    const drag = s.dragCoef + this.surfaceDrag;
    let fLong = fxR + fxF * Math.cos(delta) - fyF * Math.sin(delta) - drag * vl * speed - s.rollResist * vl;
    let fLat = fyR + fxF * Math.sin(delta) + fyF * Math.cos(delta) - drag * vt * speed;
    // sliding scrubs speed: kinetic friction along velocity is already in tires;
    // add a little extra scrub so long drifts bleed energy (speed-dependent difficulty)
    // sliding scrubs speed: the deeper the slide, the more energy bleeds off.
    // This turns a drift into the player's brake (speed-dependent difficulty).
    if (speed > 2) {
      const sb = Math.abs(Math.sin(Math.atan2(vt, Math.abs(vl) + 0.01)));
      const scrub = s.slideScrub * s.mass * sb * (0.4 + 0.6 * Math.max(this.rearSliding, sb));
      fLong -= scrub * vl / speed; fLat -= scrub * vt / speed;
    }
    let torque = s.cgToFront * (fyF * Math.cos(delta) + fxF * Math.sin(delta)) - s.cgToRear * fyR;

    // --- body slip & anti-spin --------------------------------------------
    const beta = speed > 1 ? Math.atan2(vt, Math.abs(vl) + 0.01) : 0;
    this.slipAngle = speed > 1.5 ? Math.atan2(vt, vl) : 0;
    // drift stabiliser: a soft spring that starts at 70% of the max angle and
    // stiffens quadratically, so holding a direction settles into a stable
    // deep slide instead of spinning.
    const start = s.maxDriftAngle * 0.7;
    const over = (Math.abs(beta) - start) / (s.maxDriftAngle - start);
    if (over > 0 && speed > 4) {
      // beta>0 means velocity to the left -> rotate left (+) toward it
      const yawToward = Math.sign(beta);
      torque += yawToward * (over * over + over * 0.5) * s.antiSpin * s.inertia * 0.25;
      // also damp yaw that is still increasing the angle
      if (Math.sign(this.r) !== yawToward) torque -= this.r * over * 3 * s.inertia;
    }
    // drift-angle damping: resist rapid changes of body slip while sliding.
    // Acts like a driver modulating throttle, so a held slide settles
    // instead of see-sawing. Gated so normal grip driving is untouched.
    const betaRate = (beta - this.prevBeta) / dt;
    this.prevBeta = beta;
    const gate = Math.min(1, Math.max(0, (Math.abs(beta) - 0.08) / 0.15)) * Math.min(1, speed / 8);
    torque += s.driftDamping * Math.max(-3, Math.min(3, betaRate)) * gate * s.inertia;
    // yaw damping (mostly cosmetic stability)
    torque -= this.r * s.yawDamping * s.inertia;

    // --- integrate (world frame) ------------------------------------------
    const ax = fLong / s.mass, ay = fLat / s.mass;
    this.ax += (ax - this.ax) * Math.min(1, dt * 10);
    this.ay += (ay - this.ay) * Math.min(1, dt * 10);
    const wx = ax * c - ay * sn;
    const wy = ax * sn + ay * c;
    this.vx += wx * dt; this.vy += wy * dt;
    this.r += torque / s.inertia * dt;
    // low-speed: kill residual spin
    if (speed < 1.5) this.r *= 1 - Math.min(1, dt * 6);
    this.theta += this.r * dt;
    this.x += this.vx * dt; this.y += this.vy * dt;

    // outputs
    const c2 = Math.cos(this.theta), s2 = Math.sin(this.theta);
    vl = this.vx * c2 + this.vy * s2; vt = -this.vx * s2 + this.vy * c2;
    this.vLong = vl; this.vLat = vt; this.speed = Math.hypot(vl, vt);
  }

  /** absolute drift angle in degrees (0 when not moving) */
  get driftDeg(): number { return Math.abs(this.slipAngle) * 180 / Math.PI; }
}
