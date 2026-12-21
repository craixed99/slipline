import type { Game } from '../game/Game';
import type { CarSpec } from '../cars/cars';
import { CARS } from '../cars/cars';

/**
 * Developer overlay: live FPS / physics telemetry and on-device tuning sliders.
 *
 * Open it from Settings → Developer overlay, with the URL hash #debug, or with the ` key.
 * Tuning changes apply instantly to the current car, are saved per car in localStorage,
 * and "Copy" puts the overrides on the clipboard as JSON so they can be pasted
 * into a chat or into cars.ts.
 */

type Key = keyof CarSpec & string;
interface Param { key: Key; label: string; min: number; max: number; step: number; }

const RAD = 180 / Math.PI;
const TUNE_KEY = 'slipline.tune.v1';

/** Sliders. Ranges are absolute; force-like values are given as multiples of the car's base value. */
const PARAMS: (Param | (Omit<Param, 'min' | 'max'> & { rel: [number, number] }))[] = [
  { key: 'grip', label: 'Grip (µ)', min: 0.8, max: 2.6, step: 0.02 },
  { key: 'rearGripBias', label: 'Rear grip bias', min: 0.6, max: 1.15, step: 0.01 },
  { key: 'powerOversteer', label: 'Power oversteer', min: 0, max: 1.6, step: 0.02 },
  { key: 'peakSlipRear', label: 'Rear peak slip', min: 0.04, max: 0.22, step: 0.005 },
  { key: 'slideRatioRear', label: 'Rear slide ratio', min: 0.35, max: 1, step: 0.01 },
  { key: 'maxDriftAngle', label: 'Max drift angle', min: 0.4, max: 1.4, step: 0.01 },
  { key: 'driftDamping', label: 'Drift damping', min: 0, max: 8, step: 0.1 },
  { key: 'counterAssist', label: 'Counter-steer assist', min: 0, max: 1.5, step: 0.02 },
  { key: 'antiSpin', label: 'Anti-spin', min: 0, max: 30, step: 0.5 },
  { key: 'slideScrub', label: 'Slide scrub', min: 0, max: 12, step: 0.1 },
  { key: 'maxSteer', label: 'Max steer (rad)', min: 0.3, max: 0.9, step: 0.01 },
  { key: 'rackSpeed', label: 'Steering rack speed', min: 1.5, max: 10, step: 0.1 },
  { key: 'topSpeed', label: 'Top speed (m/s)', min: 18, max: 48, step: 0.5 },
  { key: 'engineForce', label: 'Engine force', step: 0.01, rel: [0.4, 1.8] },
  { key: 'inertia', label: 'Yaw inertia', step: 0.01, rel: [0.4, 2] },
];

type Overrides = Record<string, Partial<Record<Key, number>>>;

function loadOverrides(): Overrides {
  try { return JSON.parse(localStorage.getItem(TUNE_KEY) || '{}'); } catch { return {}; }
}
function saveOverrides(o: Overrides) {
  try { localStorage.setItem(TUNE_KEY, JSON.stringify(o)); } catch { /* ignore */ }
}

export class DebugOverlay {
  private root: HTMLElement;
  private body: HTMLElement;
  private stats: HTMLElement;
  private tune: HTMLElement;
  private tab: 'stats' | 'tune' = 'stats';
  private visible = false;
  private collapsed = false;
  private frames = 0; private fpsT = 0; private fps = 0; private worst = 0; private worstShown = 0;
  private uiT = 0;
  private base = new Map<string, Record<string, number>>();
  private overrides = loadOverrides();
  private tunedFor = '';

  constructor(private game: Game, private build: string) {
    for (const c of CARS) {
      const b: Record<string, number> = {};
      for (const p of PARAMS) b[p.key] = c[p.key] as number;
      this.base.set(c.id, b);
    }
    for (const c of CARS) this.applyOverrides(c);

    const el = document.createElement('div');
    el.id = 'dbg';
    el.innerHTML = `
      <div class="dbg-bar">
        <button data-a="collapse" class="dbg-pill">DEV</button>
        <span class="dbg-tabs">
          <button data-a="stats" class="on">Stats</button>
          <button data-a="tune">Tune</button>
          <button data-a="bot">Bot drive</button>
        </span>
      </div>
      <div class="dbg-body">
        <pre class="dbg-stats"></pre>
        <div class="dbg-tune"></div>
      </div>`;
    document.body.appendChild(el);
    this.root = el;
    this.body = el.querySelector('.dbg-body')!;
    this.stats = el.querySelector('.dbg-stats')!;
    this.tune = el.querySelector('.dbg-tune')!;
    // keep touches on the panel from reaching the steering surface
    for (const t of ['pointerdown', 'touchstart']) el.addEventListener(t, e => e.stopPropagation());
    el.addEventListener('click', e => {
      const a = (e.target as HTMLElement).closest('button')?.dataset.a;
      if (!a) return;
      if (a === 'collapse') { this.collapsed = !this.collapsed; this.root.classList.toggle('collapsed', this.collapsed); }
      if (a === 'stats' || a === 'tune') this.setTab(a);
      if (a === 'bot') {
        game.debugAutoDrive = !game.debugAutoDrive;
        (e.target as HTMLElement).classList.toggle('on', game.debugAutoDrive);
      }
      if (a === 'reset') this.resetTune();
      if (a === 'copy') this.copyTune(e.target as HTMLElement);
    });
    this.tune.addEventListener('input', e => {
      const inp = e.target as HTMLInputElement;
      const key = inp.dataset.k as Key | undefined;
      if (!key) return;
      const v = parseFloat(inp.value);
      (this.game.spec as any)[key] = v;
      (this.overrides[this.game.spec.id] ??= {})[key] = v;
      saveOverrides(this.overrides);
      inp.parentElement!.querySelector('b')!.textContent = fmt(v);
      inp.parentElement!.classList.toggle('chg', Math.abs(v - this.base.get(this.game.spec.id)![key]) > 1e-9);
    });
    window.addEventListener('keydown', e => { if (e.code === 'Backquote') this.setVisible(!this.visible); });
    window.addEventListener('hashchange', () => { if (location.hash === '#debug') this.setVisible(true); });
  }

  setVisible(v: boolean) {
    this.visible = v;
    this.root.style.display = v ? 'block' : 'none';
    if (!v) this.game.debugAutoDrive = false;
    this.root.querySelector('[data-a=bot]')!.classList.toggle('on', this.game.debugAutoDrive);
  }
  get isVisible() { return this.visible; }

  private setTab(t: 'stats' | 'tune') {
    this.tab = t;
    this.collapsed = false; this.root.classList.remove('collapsed');
    for (const b of this.root.querySelectorAll<HTMLElement>('.dbg-tabs [data-a=stats], .dbg-tabs [data-a=tune]')) b.classList.toggle('on', b.dataset.a === t);
    this.root.classList.toggle('tuning', t === 'tune');
    if (t === 'tune') this.buildTune();
  }

  private applyOverrides(spec: CarSpec) {
    const o = this.overrides[spec.id];
    if (o) for (const [k, v] of Object.entries(o)) if (typeof v === 'number') (spec as any)[k] = v;
  }

  private buildTune() {
    const spec = this.game.spec, base = this.base.get(spec.id)!;
    this.tunedFor = spec.id;
    const rows = PARAMS.map(p => {
      const [min, max] = 'rel' in p ? [base[p.key] * p.rel[0], base[p.key] * p.rel[1]] : [p.min, p.max];
      const step = 'rel' in p ? (max - min) / 200 : p.step;
      const v = spec[p.key] as number;
      const changed = Math.abs(v - base[p.key]) > 1e-9 ? ' class="chg"' : '';
      return `<label${changed}><span>${p.label}</span><b>${fmt(v)}</b>
        <input type="range" data-k="${p.key}" min="${min}" max="${max}" step="${step}" value="${v}"></label>`;
    }).join('');
    this.tune.innerHTML = `<div class="dbg-car">${spec.name} · ${spec.drivetrain}</div>${rows}
      <div class="dbg-row"><button data-a="reset">Reset car</button><button data-a="copy">Copy JSON</button></div>`;
  }

  private resetTune() {
    const spec = this.game.spec, base = this.base.get(spec.id)!;
    for (const p of PARAMS) (spec as any)[p.key] = base[p.key];
    delete this.overrides[spec.id];
    saveOverrides(this.overrides);
    this.buildTune();
  }

  private async copyTune(btn: HTMLElement) {
    const text = JSON.stringify({ car: this.game.spec.id, overrides: this.overrides[this.game.spec.id] ?? {} }, null, 1);
    try { await navigator.clipboard.writeText(text); btn.textContent = 'Copied'; }
    catch { this.stats.textContent = text; this.setTab('stats'); btn.textContent = 'Copy failed: shown in Stats'; }
    setTimeout(() => { btn.textContent = 'Copy JSON'; }, 1600);
  }

  /** Call once per rendered frame, after game.frame(). */
  frame(dt: number) {
    this.frames++; this.fpsT += dt; this.worst = Math.max(this.worst, dt);
    if (this.fpsT >= 0.5) {
      this.fps = this.frames / this.fpsT; this.worstShown = this.worst;
      this.frames = 0; this.fpsT = 0; this.worst = 0;
    }
    if (!this.visible || this.collapsed) return;
    if (this.tab === 'tune') { if (this.tunedFor !== this.game.spec.id) this.buildTune(); return; }
    this.uiT += dt;
    if (this.uiT < 0.2) return;
    this.uiT = 0;

    const g = this.game, c = g.phys, q = g.trackQuery, inp = g.lastInput, info = g.renderer.info;
    const drift = c.slipAngle * RAD;
    const lines = [
      `FPS ${this.fps.toFixed(0).padStart(3)}   worst ${(this.worstShown * 1000).toFixed(0)} ms`,
      `draw ${info.render.calls}  tris ${(info.render.triangles / 1000).toFixed(1)}k  dpr ${g.renderer.getPixelRatio().toFixed(2)}`,
      `state ${g.state}${g.debugAutoDrive ? ' (bot)' : ''}  car ${g.spec.id}`,
      ``,
      `speed  ${(c.speed * 3.6).toFixed(1).padStart(6)} km/h  ${c.speed.toFixed(1)} m/s`,
      `vLong  ${c.vLong.toFixed(2).padStart(6)}  vLat ${c.vLat.toFixed(2)}`,
      `drift  ${drift.toFixed(1).padStart(6)}°  score° ${c.driftDeg.toFixed(1)}`,
      `yaw    ${(c.r * RAD).toFixed(0).padStart(6)}°/s`,
      `steer  ${(c.steerAngle * RAD).toFixed(1).padStart(6)}°  in ${inp.steer.toFixed(2)}`,
      `slip F ${(c.frontSlip * RAD).toFixed(1).padStart(6)}°  R ${(c.rearSlip * RAD).toFixed(1)}°`,
      `slide  F ${c.frontSliding.toFixed(2)}  R ${c.rearSliding.toFixed(2)}`,
      `accel  lat ${(c.ay / 9.81).toFixed(2)}g  long ${(c.ax / 9.81).toFixed(2)}g`,
      `thr ${inp.throttle.toFixed(1)} brk ${inp.brake.toFixed(1)} hb ${inp.handbrake.toFixed(1)}`,
      `surface grip ${c.surfaceGrip.toFixed(2)}  drag ${c.surfaceDrag.toFixed(2)}`,
      q ? `track  s ${q.s.toFixed(0)} m  lat ${q.lateral.toFixed(2)} / ${q.half.toFixed(2)}` : '',
      ``,
      `build ${this.build}`,
    ];
    this.stats.textContent = lines.join('\n');
  }
}

function fmt(v: number) {
  const a = Math.abs(v);
  return a >= 1000 ? v.toFixed(0) : a >= 10 ? v.toFixed(1) : v.toFixed(3);
}
