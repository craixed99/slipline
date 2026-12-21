declare const process: { argv: string[]; exit(c: number): never };
import { CarPhysics, type CarInput } from '../src/physics/CarPhysics';
import { CARS, type CarSpec } from '../src/cars/cars';
import { Track } from '../src/world/Track';

const DT = 1 / 120;
const deg = (r: number) => r * 180 / Math.PI;
const inp = (o: Partial<CarInput> = {}): CarInput => ({ steer: 0, throttle: 1, brake: 0, handbrake: 0, ...o });

function accel(spec: CarSpec) {
  const c = new CarPhysics(spec); c.reset(0, 0, Math.PI / 2, 0);
  let t = 0, t100 = -1;
  while (t < 40) { c.step(inp(), DT); t += DT; if (t100 < 0 && c.speed > 27.78) t100 = t; }
  return { t0_100: +t100.toFixed(2), top_kmh: +(c.speed * 3.6).toFixed(1) };
}

function stepSteer(spec: CarSpec, v: number, holdS: number, after: 'release' | 'counter' | 'hold', total = 5) {
  const c = new CarPhysics(spec); c.reset(0, 0, Math.PI / 2, v);
  let t = 0, peak = 0, spin = false, recoverT = -1, dir0 = Math.atan2(c.vy, c.vx);
  const trace: string[] = [];
  while (t < total) {
    let steer = 0;
    if (t < holdS) steer = 1;
    else if (after === 'hold') steer = 1;
    else if (after === 'counter') steer = t < holdS + 0.35 ? -1 : 0;
    c.step(inp({ steer }), DT); t += DT;
    peak = Math.max(peak, c.driftDeg);
    if (c.driftDeg > 110) spin = true;
    if (t > holdS && recoverT < 0 && c.driftDeg < 5 && after !== 'hold') recoverT = t - holdS;
    if (Math.abs(t * 4 - Math.round(t * 4)) < DT * 2 && trace.length < 24) trace.push(`${t.toFixed(2)}:${c.driftDeg.toFixed(0)}°/${(c.speed * 3.6).toFixed(0)}`);
  }
  const turned = deg(Math.atan2(c.vy, c.vx) - dir0);
  return { peakDeg: +peak.toFixed(1), spin, recoverT: +recoverT.toFixed(2), endKmh: +(c.speed * 3.6).toFixed(0), turnedDeg: +turned.toFixed(0), trace: trace.join(' ') };
}

/** bang-bang bot: like a touch player, steer is only -1/0/+1 */
export function botRun(spec: CarSpec, seed: number, maxT = 240, opts: { look?: number; thr?: number; kd?: number; kr?: number; sticky?: number; verbose?: boolean } = {}) {
  const track = new Track(seed);
  const c = new CarPhysics(spec);
  const p0 = track.get(5);
  c.reset(p0.x, p0.y, p0.heading, 8);
  let hint = 5, t = 0, steer = 0, driftT = 0, angSum = 0, maxLat = 0, offT = 0, maxDrift = 0;
  const log: string[] = []; let spins = 0, spinning = false, crashed = '';
  const look = opts.look ?? 0.9, thr = opts.thr ?? 0.06;
  let decide = 0; let lastVelDir = Math.atan2(c.vy, c.vx); const kd = opts.kd ?? 0.25, kr = opts.kr ?? 0.15;
  while (t < maxT) {
    const q = track.query(c.x, c.y, hint); hint = q.index;
    track.ensure(q.s + 400); track.trim(q.s);
    // human-ish reaction: decide every 50 ms
    decide -= DT;
    if (decide <= 0) {
      decide = 0.05;
      const L = 8 + c.speed * look;
      const target = track.pointAt(q.s + L, -q.lateral * 0.0);
      const velDir = Math.atan2(c.vy, c.vx);
      let err = Math.atan2(target.y - c.y, target.x - c.x) - velDir;
      while (err > Math.PI) err -= 2 * Math.PI; while (err < -Math.PI) err += 2 * Math.PI;
      let dv = velDir - lastVelDir; while (dv > Math.PI) dv -= 2 * Math.PI; while (dv < -Math.PI) dv += 2 * Math.PI;
      const pathRate = dv / 0.05; lastVelDir = velDir;
      // anticipate: body yaw momentum (r - pathRate) will keep turning the path
      const e = err - kd * pathRate - kr * (c.r - pathRate);
      if (opts.sticky) { if (steer === 0) steer = e > thr ? 1 : e < -thr ? -1 : 0; else if (e * steer < -opts.sticky) steer = 0; }
      else steer = e > thr ? 1 : e < -thr ? -1 : 0;
    }
    c.surfaceGrip = Math.abs(q.lateral) > q.half ? 0.6 : 1;
    c.surfaceDrag = Math.abs(q.lateral) > q.half ? 2 : 0;
    c.step(inp({ steer }), DT); t += DT;
    if (opts.verbose && Math.round(t*120)%12===0) log.push(`t${t.toFixed(1)} s${q.s.toFixed(0)} k${(q.k*1000).toFixed(0)} lat${q.lateral.toFixed(1)}/${q.half.toFixed(1)} st${steer} drift${(c.slipAngle*57.3).toFixed(0)} v${(c.speed*3.6).toFixed(0)}`);
    if (c.driftDeg > 12 && c.speed > 8) { driftT += DT; angSum += c.driftDeg * DT; }
    maxDrift = Math.max(maxDrift, c.driftDeg);
    maxLat = Math.max(maxLat, Math.abs(q.lateral) - q.half);
    if (c.driftDeg > 100 && !spinning) { spins++; spinning = true; } else if (c.driftDeg < 30) spinning = false;
    if (Math.abs(q.lateral) > q.half + 1.0) { offT += DT; if (Math.abs(q.lateral) > q.half + 3) { crashed = `off @s=${q.s.toFixed(0)} k=${q.k.toFixed(3)} v=${(c.speed*3.6).toFixed(0)}`; break; } }
  }
  if (opts.verbose) console.log(log.slice(-40).join('\n'));
  const q = track.query(c.x, c.y, hint);
  return {
    t: +t.toFixed(1), dist: +q.s.toFixed(0), avgKmh: +(q.s / t * 3.6).toFixed(0),
    driftPct: +(driftT / t * 100).toFixed(0), avgDriftDeg: +(angSum / Math.max(driftT, 0.01)).toFixed(1),
    maxDrift: +maxDrift.toFixed(0), spins, crashed,
  };
}

const which = process.argv[2] ?? 'all';
if (which === 'trace') { console.log(botRun(CARS[0], +process.argv[3], 180, { verbose: true })); process.exit(0); }
for (const spec of CARS) {
  if (which !== 'all' && which !== spec.id) continue;
  console.log(`\n=== ${spec.name}`);
  console.log('accel', JSON.stringify(accel(spec)));
  for (const v of [15, 25]) {
    console.log(`v=${v} hold`, JSON.stringify(stepSteer(spec, v, 3, 'hold', 3)));
    for (const tap of [0.2, 0.35]) { const r = stepSteer(spec, v, tap, 'release'); console.log(`v=${v} tap${tap} release peak=${r.peakDeg} rec=${r.recoverT} turned=${r.turnedDeg}`); }
    console.log(`v=${v} tap0.7 release`, JSON.stringify(stepSteer(spec, v, 0.7, 'release')));
    console.log(`v=${v} tap0.7 counter`, JSON.stringify(stepSteer(spec, v, 0.7, 'counter')));
  }
  for (const seed of [1, 2, 3, 4, 5]) console.log(`bot seed ${seed}`, JSON.stringify(botRun(spec, seed, 180)));
  for (const seed of [1, 2, 3, 4, 5]) console.log(`aggro seed ${seed}`, JSON.stringify(botRun(spec, seed, 180, { thr: 0.1, sticky: 0.02, look: 1.1, kd: 0.15, kr: 0.1 })));
}
