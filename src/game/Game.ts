import * as THREE from 'three';
import { CarPhysics, type CarInput } from '../physics/CarPhysics';
import { CARS, carById, type CarSpec } from '../cars/cars';
import { Track, type TrackQuery } from '../world/Track';
import { TrackRenderer, RAIL_OFFSET } from '../render/TrackRenderer';
import { CarModel, type CarLook } from '../render/car/CarModel';
import { Skidmarks, Particles, SpeedLines } from '../render/Effects';
import { biomeAt, mixColor } from '../render/Theme';
import { makeSkyEnv } from '../render/SkyEnv';
import { AudioEngine } from '../audio/AudioEngine';
import { Scoring, type ScoreEvent } from './Scoring';
import { AutoPilot, wrap } from './AutoPilot';
import type { Input } from '../input/Input';

export type GameState = 'menu' | 'garage' | 'play' | 'paused' | 'crash' | 'over';

export interface Hud {
  score: number; pending: number; mult: number; multProgress: number; drifting: boolean;
  kmh: number; driftDeg: number; distance: number; close: boolean; biome: string;
}
export interface RunResult { score: number; distance: number; longestDrift: number; bestCombo: number; drifts: number; reason: string; }

const PHYS_DT = 1 / 120;
const SMOKE_ROAD = new THREE.Color('#e9ecef'), SMOKE_DIRT = new THREE.Color('#7a6248');
const SPARK_A = new THREE.Color('#ffb347'), SPARK_B = new THREE.Color('#ffc061');
const _wp = new THREE.Vector3();

export class Game {
  renderer: THREE.WebGLRenderer;
  scene = new THREE.Scene();
  camera = new THREE.PerspectiveCamera(50, 9 / 16, 0.5, 400);
  state: GameState = 'menu';
  audio = new AudioEngine();
  scoring = new Scoring();

  private track!: Track;
  private trackR!: TrackRenderer;
  private car!: CarPhysics;
  private model!: CarModel;
  spec: CarSpec = CARS[0];
  look: CarLook = { paint: 0, rim: 0, finish: 0 };
  private pilot = new AutoPilot();
  private hint = 0;
  private q!: TrackQuery;
  private acc = 0;
  private prev = { x: 0, y: 0, theta: 0 };
  private sun: THREE.DirectionalLight;
  private hemi: THREE.HemisphereLight;
  private ground: THREE.Mesh;
  private groundMat: THREE.MeshLambertMaterial;
  private skids = new Skidmarks();
  private smoke = new Particles(420);
  private sparks = new Particles(140, true);
  private speedLines = new SpeedLines();
  private envIdx = -1;
  private camYaw = Math.PI / 2;
  private camPos = new THREE.Vector3();
  private camLook = new THREE.Vector3();
  private shake = 0;
  private orbit = 0;
  private timeScale = 1;
  private crashTimer = 0;
  private crashReason = '';
  private grassTime = 0;
  private spinFlag = false;
  private scrape = 0;
  private smokeAcc = [0, 0];
  private lastHudT = 0;
  private fovBase = 50;
  shakeEnabled = true;
  garageYaw = 0.6;
  /** Dev: let the autopilot drive during a run (debug overlay). */
  debugAutoDrive = false;
  lastInput: CarInput = { steer: 0, throttle: 0, brake: 0, handbrake: 0 };
  /** Read-only access for the debug overlay. */
  get phys(): CarPhysics { return this.car; }
  get trackQuery(): TrackQuery { return this.q; }

  // callbacks for the UI layer
  onHud: (h: Hud) => void = () => {};
  onEvent: (e: ScoreEvent) => void = () => {};
  onGameOver: (r: RunResult) => void = () => {};

  constructor(canvas: HTMLCanvasElement, private input: Input, quality: 'high' | 'low') {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.05;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;

    this.sun = new THREE.DirectionalLight('#ffffff', 2.4);
    this.sun.shadow.mapSize.set(1024, 1024);
    const sc = this.sun.shadow.camera;
    sc.left = -24; sc.right = 24; sc.top = 24; sc.bottom = -24; sc.near = 1; sc.far = 120;
    this.sun.shadow.bias = -0.0006; this.sun.shadow.normalBias = 0.04;
    this.scene.add(this.sun, this.sun.target);
    this.hemi = new THREE.HemisphereLight('#cfe3f0', '#6b8a4a', 1.0);
    this.scene.add(this.hemi);
    this.scene.fog = new THREE.Fog('#bfe0de', 70, 200);

    this.groundMat = new THREE.MeshLambertMaterial({ map: grassTexture() });
    const gg = new THREE.PlaneGeometry(800, 800); gg.rotateX(-Math.PI / 2);
    const uv = gg.attributes.uv as THREE.BufferAttribute;
    for (let i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * 50, uv.getY(i) * 50);
    this.ground = new THREE.Mesh(gg, this.groundMat);
    this.ground.receiveShadow = true;
    this.scene.add(this.ground);

    this.scene.add(this.skids.mesh, this.smoke.points, this.sparks.points, this.speedLines.lines);
    this.setQuality(quality);
    this.resize();
  }

  setQuality(q: 'high' | 'low') {
    const dpr = window.devicePixelRatio || 1;
    this.renderer.setPixelRatio(Math.min(dpr, q === 'high' ? 2 : 1.4));
    this.renderer.shadowMap.enabled = q === 'high';
    this.sun.castShadow = q === 'high';
    this.renderer.shadowMap.needsUpdate = true;
    if (this.trackR) this.trackR.shadows = q === 'high';
    this.resize();
  }

  resize() {
    const w = window.innerWidth, h = window.innerHeight;
    this.renderer.setSize(w, h, false);
    this.camera.aspect = w / h;
    // keep a similar horizontal field of view on taller/wider phones
    this.fovBase = THREE.MathUtils.clamp(50 * (0.5625 / Math.min(0.75, Math.max(0.4, w / h))) ** 0.55, 44, 62);
    this.camera.updateProjectionMatrix();
    const ph = h * this.renderer.getPixelRatio();
    this.smoke.setViewport(ph, this.camera.fov); this.sparks.setViewport(ph, this.camera.fov);
  }

  // ------------------------------------------------------------------------------
  setCar(spec: CarSpec, look: CarLook) {
    this.spec = spec; this.look = { ...look };
    const pose = this.car ? { x: this.car.x, y: this.car.y, theta: this.car.theta, speed: this.car.speed } : null;
    if (this.model) { this.scene.remove(this.model.root); this.model.dispose(); }
    this.model = new CarModel(spec, look);
    this.scene.add(this.model.root);
    this.car = new CarPhysics(spec);
    if (pose) this.car.reset(pose.x, pose.y, pose.theta, this.state === 'garage' ? 0 : pose.speed);
  }
  setLook(look: CarLook) {
    this.look = { ...look };
    this.model.setPaint(look.paint);
    this.model.setRim(look.rim, look.finish);
  }

  private newTrack(seed: number) {
    if (this.trackR) { this.scene.remove(this.trackR.group); this.trackR.reset(); }
    this.track = new Track(seed);
    this.trackR = new TrackRenderer(this.track);
    this.trackR.shadows = this.renderer.shadowMap.enabled;
    this.scene.add(this.trackR.group);
    const p = this.track.get(6);
    this.car.reset(p.x, p.y, p.heading, 0);
    this.hint = 6;
    this.q = this.track.query(p.x, p.y, 6);
    this.prev = { x: p.x, y: p.y, theta: p.heading };
    this.camYaw = p.heading;
    this.skids.reset(); this.smoke.reset(); this.sparks.reset();
    this.trackR.update(220, -50, 0);
    this.snapCamera();
  }

  enterMenu() {
    this.state = 'menu';
    this.timeScale = 1;
    this.input.enabled = false;
    this.newTrack(Math.floor(Math.random() * 1e9));
    this.car.reset(this.car.x, this.car.y, this.car.theta, 14);
    this.pilot = new AutoPilot(1.0, 0.07, 0.18, 0.12);
  }

  enterGarage() {
    this.state = 'garage';
    this.input.enabled = false;
    this.newTrack(4242);
    const p = this.track.get(30);
    this.car.reset(p.x, p.y, p.heading, 0);
    this.prev = { x: p.x, y: p.y, theta: p.heading };
  }

  start() {
    this.audio.unlock();
    this.state = 'play';
    this.timeScale = 1;
    this.newTrack(Math.floor(Math.random() * 1e9));
    this.car.reset(this.car.x, this.car.y, this.car.theta, 11);
    this.scoring.reset();
    this.grassTime = 0; this.spinFlag = false; this.crashTimer = 0; this.scrape = 0;
    this.input.reset();
    this.input.enabled = true;
  }

  pause() { if (this.state === 'play') { this.state = 'paused'; this.input.enabled = false; } }
  resume() { if (this.state === 'paused') { this.state = 'play'; this.input.reset(); this.input.enabled = true; } }

  // ------------------------------------------------------------------------------
  frame(dtReal: number) {
    const dt = Math.min(0.1, dtReal);
    const simulate = this.state === 'play' || this.state === 'menu' || this.state === 'crash' || this.state === 'garage';
    if (simulate) {
      this.acc += dt * this.timeScale;
      let steps = 0;
      while (this.acc >= PHYS_DT && steps < 14) {
        this.prev.x = this.car.x; this.prev.y = this.car.y; this.prev.theta = this.car.theta;
        this.step(PHYS_DT);
        this.acc -= PHYS_DT; steps++;
      }
      if (steps >= 14) this.acc = 0;
    }
    const alpha = simulate ? this.acc / PHYS_DT : 1;
    this.render(dt, alpha);

    if (this.state === 'crash') {
      this.crashTimer -= dt;
      this.timeScale += (0.3 - this.timeScale) * Math.min(1, dt * 6);
      if (this.crashTimer <= 0) this.finishRun();
    }
  }

  private step(dt: number) {
    const car = this.car, t = this.track;
    const q = this.q = t.query(car.x, car.y, this.hint);
    this.hint = q.index;
    t.ensure(q.s + 420); t.trim(q.s); t.resolveObstacles();

    let inp: CarInput;
    if (this.state === 'play' && this.debugAutoDrive) {
      inp = { steer: this.pilot.update(car, t, q.s, dt), throttle: 1, brake: 0, handbrake: 0 };
    } else if (this.state === 'play') {
      inp = { steer: this.input.steer, throttle: 1, brake: 0, handbrake: this.input.handbrake };
    } else if (this.state === 'menu') {
      inp = { steer: this.pilot.update(car, t, q.s, dt), throttle: car.speed > 23 ? 0.4 : 1, brake: 0, handbrake: 0 };
    } else if (this.state === 'garage') {
      inp = { steer: 0, throttle: 0, brake: 1, handbrake: 0 };
    } else {
      inp = { steer: 0, throttle: 0, brake: 0.4, handbrake: 0 };
    }

    // surface
    const absLat = Math.abs(q.lateral);
    const rel = car.theta - q.heading;
    const extent = this.spec.bodyLength / 2 * Math.abs(Math.sin(rel)) + this.spec.bodyWidth / 2 * Math.abs(Math.cos(rel));
    const onGrass = absLat > q.half + 0.35;
    car.surfaceGrip = onGrass ? 0.62 : 1;
    car.surfaceDrag = onGrass ? 1.8 : 0;
    this.lastInput = inp;
    car.step(inp, dt);

    if (this.state === 'garage') return;

    // guardrail collision (outside of tight corners)
    const side = q.lateral > 0 ? 1 : -1;
    const hasRail = side > 0 ? q.railL : q.railR;
    this.scrape *= 0.9;
    if (hasRail) {
      const railLat = q.half + RAIL_OFFSET;
      const pen = absLat + extent * 0.92 - railLat;
      if (pen > 0) {
        const nx = -Math.sin(q.heading) * side, ny = Math.cos(q.heading) * side; // outward normal
        car.x -= nx * pen; car.y -= ny * pen;
        const vn = car.vx * nx + car.vy * ny;
        if (vn > 0) {
          car.vx -= nx * vn * 1.3; car.vy -= ny * vn * 1.3;
          car.vx *= 0.985; car.vy *= 0.985;
          car.r *= 0.85;
          if (vn > 1.2) this.impact(vn, car.x + nx * extent, car.y + ny * extent);
        }
        this.scrape = Math.min(1, this.scrape + 0.15);
        if (this.state === 'play' && (vn > 2.5 || this.scrape > 0.6)) this.scoring.fail('WALL');
      }
    } else if (absLat - extent > q.half + 4.2 && this.state === 'play') {
      this.crash('OFF ROAD');
    }
    if (this.state === 'menu' && (absLat > q.half + 3 || car.speed < 3)) {
      // attract mode: put the car back on the road
      const p = t.pointAt(q.s + 2, 0);
      car.reset(p.x, p.y, p.heading, 14); this.prev = { x: p.x, y: p.y, theta: p.heading };
    }

    if (this.state !== 'play') return;

    // cones / barrels
    const c = Math.cos(car.theta), s = Math.sin(car.theta);
    for (const o of t.obstacles) {
      if (o.hit || Math.abs(o.s - q.s) > 8 || (o.x === 0 && o.y === 0)) continue;
      const dx = o.x - car.x, dy = o.y - car.y;
      const lx = dx * c + dy * s, ly = -dx * s + dy * c;
      if (Math.abs(lx) < this.spec.bodyLength / 2 + o.radius && Math.abs(ly) < this.spec.bodyWidth / 2 + o.radius) {
        o.hit = true;
        this.trackR.knock(o, car.vx, car.vy);
        car.vx *= 0.94; car.vy *= 0.94;
        this.scoring.fail(o.kind === 'cone' ? 'CONE HIT' : 'BARREL HIT');
        this.audio.hit();
        this.shake = Math.max(this.shake, 0.35);
      }
    }

    // grass and spins break the combo
    if (onGrass) { this.grassTime += dt; if (this.grassTime > 0.35) this.scoring.fail('OFF TRACK'); } else this.grassTime = 0;
    if (car.driftDeg > 100 && car.speed > 5) { if (!this.spinFlag) { this.spinFlag = true; this.scoring.fail('SPIN OUT'); } }
    else if (car.driftDeg < 40) this.spinFlag = false;
    if (car.speed < 2.5 && q.s > 60) this.crash('STALLED');

    const railLat = hasRail ? q.half + RAIL_OFFSET : q.half;
    const edgeDist = railLat - (absLat + extent);
    this.scoring.update(dt, { driftDeg: car.driftDeg, speed: car.speed, edgeDist: hasRail ? edgeDist - 0.6 : edgeDist + 0.3, onRoad: !onGrass });
    for (const e of this.scoring.events) this.handleEvent(e);
    this.scoring.events.length = 0;
  }

  private handleEvent(e: ScoreEvent) {
    if (e.type === 'mult') this.audio.multUp(e.mult);
    else if (e.type === 'bank') this.audio.bank(e.mult);
    else if (e.type === 'fail') this.audio.fail();
    else if (e.type === 'close') this.audio.close();
    this.onEvent(e);
  }

  private impact(v: number, x: number, y: number) {
    this.shake = Math.max(this.shake, Math.min(0.8, v * 0.08));
    this.audio.hit();
    for (let i = 0; i < 14; i++) {
      this.sparks.spawn(x, 0.5, -y, (Math.random() - 0.5) * 8 + this.car.vx * 0.3, 2 + Math.random() * 4, -(Math.random() - 0.5) * 8 - this.car.vy * 0.3,
        { life: 0.4 + Math.random() * 0.3, size: 0.25, grow: -0.2, alpha: 1, color: SPARK_A, drag: 1, gravity: 14 });
    }
  }

  private crash(reason: string) {
    if (this.state !== 'play') return;
    this.state = 'crash';
    this.crashReason = reason;
    this.crashTimer = 1.4;
    this.input.enabled = false;
    this.audio.crash();
    this.shake = 0.6;
    if (this.scoring.pending > 0) this.scoring.fail(reason);
    for (const e of this.scoring.events) this.onEvent(e);
    this.scoring.events.length = 0;
  }

  private finishRun() {
    this.state = 'over';
    this.timeScale = 1;
    this.scoring.finish();
    this.onGameOver({
      score: this.scoring.total, distance: this.q.s, longestDrift: this.scoring.longestDrift,
      bestCombo: this.scoring.bestCombo, drifts: this.scoring.driftCount, reason: this.crashReason,
    });
  }

  // ------------------------------------------------------------------------------
  private snapCamera() {
    const car = this.car;
    const d = new THREE.Vector3(Math.cos(this.camYaw), 0, -Math.sin(this.camYaw));
    this.camLook.set(car.x, 0, -car.y).addScaledVector(d, 6);
    this.camPos.copy(this.camLook).addScaledVector(d, -13).setY(21);
  }

  private updateEnvironment(s: number) {
    const b = biomeAt(s);
    const col = new THREE.Color();
    mixColor(col, b.a.fog, b.b.fog, b.t);
    (this.scene.fog as THREE.Fog).color.copy(col);
    this.scene.background = col;
    mixColor(this.groundMat.color, b.a.ground, b.b.ground, b.t);
    mixColor(this.hemi.color, b.a.ambient, b.b.ambient, b.t);
    mixColor(this.hemi.groundColor, b.a.hemiGround, b.b.hemiGround, b.t);
    mixColor(this.sun.color, b.a.sun, b.b.sun, b.t);
    this.sun.intensity = b.a.sunIntensity + (b.b.sunIntensity - b.a.sunIntensity) * b.t;
    const idx = b.t > 0.5 ? b.idx + 1 : b.idx;
    if (idx !== this.envIdx) {
      this.envIdx = idx;
      const bb = b.t > 0.5 ? b.b : b.a;
      const old = this.scene.environment;
      this.scene.environment = makeSkyEnv(this.renderer, bb.sky, bb.fog, bb.ground);
      old?.dispose();
    }
  }

  private render(dt: number, alpha: number) {
    const car = this.car;
    const x = this.prev.x + (car.x - this.prev.x) * alpha;
    const y = this.prev.y + (car.y - this.prev.y) * alpha;
    const th = this.prev.theta + wrap(car.theta - this.prev.theta) * alpha;
    const q = this.q;
    const onGrass = Math.abs(q.lateral) > q.half + 0.35;

    this.trackR.update(q.s + 260, q.s - 60, dt);
    this.updateEnvironment(q.s);

    this.model.update(dt, {
      x, y, theta: th, steer: car.steerAngle, vLong: car.vLong, ax: car.ax, ay: car.ay,
      braking: this.input.handbrake > 0 && this.state === 'play', rough: onGrass ? 1 : 0,
    });

    // ----- tyre FX ---------------------------------------------------------------
    const slip = Math.max(car.rearSliding * 1.2, (car.driftDeg - 9) / 28);
    const fxOn = this.state !== 'garage' && car.speed > 4;
    const intensity = fxOn ? Math.max(0, Math.min(1, slip)) : 0;
    const c = Math.cos(th), s = Math.sin(th);
    const biomeTint = onGrass ? SMOKE_DIRT : SMOKE_ROAD;
    this.model.rearWheelLocal.forEach((w, i) => {
      const wx = x + c * w.x - s * w.y, wy = y + s * w.x + c * w.y;
      const p = _wp.set(wx, 0, -wy);
      this.skids.add(i, p, th, onGrass ? intensity * 0.6 : intensity, onGrass ? 0.18 : 0.04);
      const rate = (onGrass ? 30 : 46) * intensity * Math.min(1, car.speed / 12);
      this.smokeAcc[i] += rate * dt;
      while (this.smokeAcc[i] >= 1) {
        this.smokeAcc[i] -= 1;
        this.smoke.spawn(wx + (Math.random() - 0.5) * 0.3, 0.25, -wy + (Math.random() - 0.5) * 0.3,
          car.vx * 0.18 + (Math.random() - 0.5) * 1.6, 0.4 + Math.random() * 0.8, -car.vy * 0.18 + (Math.random() - 0.5) * 1.6,
          { life: 1.3 + Math.random() * 0.8, size: 1.1 + Math.random() * 0.6, grow: 3.2, alpha: (onGrass ? 0.4 : 0.3) * (0.5 + intensity * 0.5), color: biomeTint, drag: 1.6 });
      }
    });
    this.smoke.update(dt); this.sparks.update(dt);
    if (this.scrape > 0.2 && this.state === 'play') {
      const side = q.lateral > 0 ? 1 : -1;
      const nx = -Math.sin(q.heading) * side, ny = Math.cos(q.heading) * side;
      const ex = x + nx * this.spec.bodyWidth * 0.6, ey = y + ny * this.spec.bodyWidth * 0.6;
      this.sparks.spawn(ex, 0.5, -ey, car.vx * 0.5 + (Math.random() - 0.5) * 3, 1.5 + Math.random() * 3, -car.vy * 0.5 + (Math.random() - 0.5) * 3,
        { life: 0.35, size: 0.22, grow: -0.2, alpha: 1, color: SPARK_B, drag: 1, gravity: 12 });
    }

    // ----- camera ----------------------------------------------------------------
    const velDir = car.speed > 2 ? Math.atan2(car.vy, car.vx) : th;
    const ahead = this.track.pointAt(q.s + 14 + car.speed * 0.6, 0);
    const toAhead = Math.atan2(ahead.y - y, ahead.x - x);
    const want = this.state === 'garage' ? th : velDir + wrap(toAhead - velDir) * 0.45;
    this.camYaw += wrap(want - this.camYaw) * Math.min(1, dt * 2.6);
    const dir = new THREE.Vector3(Math.cos(this.camYaw), 0, -Math.sin(this.camYaw));
    const carP = new THREE.Vector3(x, 0, -y);
    const spd = car.speed;

    if (this.state === 'menu') {
      // cinematic orbiting chase to show the car off
      this.orbit += dt * 0.12;
      const ang = this.camYaw + Math.PI + Math.sin(this.orbit) * 0.9;
      const tgtPos = carP.clone().add(new THREE.Vector3(Math.cos(ang) * 9.5, 4.2, -Math.sin(ang) * 9.5));
      this.camPos.lerp(tgtPos, Math.min(1, dt * 3));
      this.camLook.lerp(carP.clone().setY(0.8).addScaledVector(dir, 2), Math.min(1, dt * 5));
      this.camera.fov = 42;
    } else if (this.state === 'garage') {
      // portrait showroom: pull back so the whole car fits the narrow width, and
      // aim below it so the car sits in the open area above the bottom sheet
      const ang = this.garageYaw;
      const aspect = this.camera.aspect;
      const dist = THREE.MathUtils.clamp(6.2 / Math.max(0.35, aspect), 7.5, 15);
      const tgtPos = carP.clone().add(new THREE.Vector3(Math.cos(th + ang) * dist, 2.4 + dist * 0.06, -Math.sin(th + ang) * dist));
      this.camPos.lerp(tgtPos, Math.min(1, dt * 6));
      this.camLook.lerp(carP.clone().setY(0.5 - dist * 0.13 * Math.min(1, 0.75 / aspect)), Math.min(1, dt * 6));
      this.camera.fov = 38;
    } else {
      const lead = 5 + spd * 0.2;
      const tgtLook = carP.clone().addScaledVector(dir, lead);
      const height = 19 + spd * 0.12, back = 11 + spd * 0.1;
      const tgtPos = tgtLook.clone().addScaledVector(dir, -back - lead).setY(height);
      this.camLook.lerp(tgtLook, Math.min(1, dt * 7));
      this.camPos.lerp(tgtPos, Math.min(1, dt * 4.5));
      this.camera.fov = this.fovBase + Math.max(0, spd - 18) * 0.35;
    }
    this.camera.position.copy(this.camPos);
    // shake: aggressive drifts and impacts
    if (this.shakeEnabled && this.state !== 'garage') {
      const driftShake = this.state === 'play' ? Math.max(0, car.driftDeg - 30) / 40 * Math.min(1, spd / 25) * 0.05 : 0;
      const amp = this.shake + driftShake;
      if (amp > 0.001) {
        const tt = performance.now() * 0.001;
        this.camera.position.x += Math.sin(tt * 47) * amp * 0.6;
        this.camera.position.y += Math.sin(tt * 53 + 1) * amp * 0.4;
        this.camera.position.z += Math.cos(tt * 41) * amp * 0.6;
      }
    }
    this.shake *= Math.exp(-dt * 5);
    this.camera.lookAt(this.camLook);
    if (this.state === 'play' || this.state === 'crash') this.camera.rotateZ(THREE.MathUtils.clamp(car.slipAngle * 0.06, -0.06, 0.06));
    this.camera.updateProjectionMatrix();

    this.speedLines.update(dt, x, -y, Math.cos(velDir), -Math.sin(velDir), this.state === 'play' ? spd : 0);

    // sun follows the car so the shadow frustum stays tight
    this.sun.position.set(x + 18, 40, -y + 12);
    this.sun.target.position.set(x, 0, -y);
    const snap = 16;
    this.ground.position.set(Math.round(x / snap) * snap, 0, Math.round(-y / snap) * snap);

    this.audio.update(dt, {
      speed: spd, throttle: this.state === 'play' ? 1 : 0.3,
      slip: Math.max(0, Math.min(1, (car.driftDeg - 6) / 30 + car.rearSliding * 0.3)),
      grass: onGrass ? 1 : 0, scrape: this.scrape, active: this.state === 'play' || this.state === 'crash',
    });

    this.renderer.render(this.scene, this.camera);

    if (this.state === 'play') {
      const now = performance.now();
      if (now - this.lastHudT > 50) {
        this.lastHudT = now;
        const sc = this.scoring;
        this.onHud({
          score: sc.total, pending: Math.round(sc.pending * sc.mult), mult: sc.mult, multProgress: sc.multProgress,
          drifting: sc.drifting || sc.pending > 0, kmh: spd * 3.6, driftDeg: car.driftDeg, distance: q.s,
          close: sc.closeTime > 0.15 && sc.drifting, biome: biomeAt(q.s).a.name,
        });
      }
    }
  }
}

function grassTexture(): THREE.Texture {
  const c = document.createElement('canvas'); c.width = c.height = 128;
  const g = c.getContext('2d')!;
  g.fillStyle = '#ffffff'; g.fillRect(0, 0, 128, 128);
  for (let i = 0; i < 1400; i++) {
    const v = 200 + Math.random() * 55;
    g.fillStyle = `rgb(${v},${v},${v})`;
    g.fillRect(Math.random() * 128, Math.random() * 128, 1 + Math.random() * 2, 1 + Math.random() * 3);
  }
  for (let i = 0; i < 18; i++) {
    const v = 215 + Math.random() * 30;
    g.fillStyle = `rgba(${v},${v},${v},0.5)`;
    g.beginPath(); g.arc(Math.random() * 128, Math.random() * 128, 6 + Math.random() * 14, 0, 7); g.fill();
  }
  const t = new THREE.CanvasTexture(c);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.colorSpace = THREE.SRGBColorSpace;
  return t;
}

export { carById };
