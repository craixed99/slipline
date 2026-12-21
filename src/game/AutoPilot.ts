import type { CarPhysics } from '../physics/CarPhysics';
import type { Track } from '../world/Track';

/**
 * Touch-style driver (steer only -1/0/+1). Used for the menu attract mode and
 * the automated physics tests. It anticipates using the path's rate of turn
 * and body yaw momentum, roughly like a practised human.
 */
export class AutoPilot {
  steer = 0;
  private timer = 0;
  private lastVelDir = 0;
  constructor(public look = 1.05, public thr = 0.08, public kd = 0.18, public kr = 0.12) {}

  update(car: CarPhysics, track: Track, s: number, dt: number): number {
    this.timer -= dt;
    if (this.timer > 0) return this.steer;
    this.timer = 0.05;
    const L = 8 + car.speed * this.look;
    const target = track.pointAt(s + L, 0);
    const velDir = Math.atan2(car.vy, car.vx);
    let err = Math.atan2(target.y - car.y, target.x - car.x) - velDir;
    err = wrap(err);
    const pathRate = wrap(velDir - this.lastVelDir) / 0.05;
    this.lastVelDir = velDir;
    const e = err - this.kd * pathRate - this.kr * (car.r - pathRate);
    if (this.steer === 0) this.steer = e > this.thr ? 1 : e < -this.thr ? -1 : 0;
    else if (e * this.steer < -0.02) this.steer = 0;
    return this.steer;
  }
}

export function wrap(a: number) {
  while (a > Math.PI) a -= 2 * Math.PI;
  while (a < -Math.PI) a += 2 * Math.PI;
  return a;
}
