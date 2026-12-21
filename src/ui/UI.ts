import { CARS, RIMS, RIM_FINISHES, type CarSpec } from '../cars/cars';
import type { CarLook } from '../render/car/CarModel';
import type { Game, Hud, RunResult } from '../game/Game';
import type { ScoreEvent } from '../game/Scoring';
import { save, type SaveData } from '../storage';

const $ = <T extends HTMLElement = HTMLElement>(id: string) => document.getElementById(id) as T;
const fmt = (n: number) => Math.round(n).toLocaleString('en-US');

/** DOM UI: menu, garage, settings, HUD, pause and game-over screens. */
export class UI {
  private screens = ['hud', 'menu', 'garage', 'settings', 'pause', 'over'];
  private gIndex = 0;
  private gLook: CarLook = { paint: 0, rim: 0, finish: 0 };
  private lastMult = 1;
  private hintTimer = 0;
  private dragging: { x: number; yaw: number } | null = null;

  constructor(private game: Game, private data: SaveData) {
    game.onHud = h => this.hud(h);
    game.onEvent = e => this.event(e);
    game.onGameOver = r => this.gameOver(r);

    const click = (id: string, fn: () => void) => $(id).addEventListener('click', () => { this.game.audio.unlock(); this.game.audio.click(); fn(); });
    click('btn-play', () => this.play());
    click('btn-garage', () => this.openGarage());
    click('btn-settings', () => this.openSettings());
    click('btn-pause', () => this.pause());
    click('p-resume', () => { this.show('hud'); this.game.resume(); });
    click('p-restart', () => this.play());
    click('p-menu', () => this.menu());
    click('o-restart', () => this.play());
    click('o-menu', () => this.menu());
    click('s-close', () => { this.show(this.settingsReturn); });
    click('g-back', () => this.menu());
    click('g-prev', () => this.garageCar(this.gIndex - 1));
    click('g-next', () => this.garageCar(this.gIndex + 1));
    click('g-select', () => this.selectCar());

    const bind = (id: string, key: keyof SaveData['settings'], apply: (v: boolean) => void) => {
      const el = $<HTMLInputElement>(id);
      el.checked = key === 'quality' ? data.settings.quality === 'high' : !!data.settings[key];
      el.addEventListener('change', () => {
        if (key === 'quality') data.settings.quality = el.checked ? 'high' : 'low';
        else (data.settings as any)[key] = el.checked;
        apply(el.checked); save(data);
      });
      apply(el.checked);
    };
    bind('s-sound', 'sound', v => game.audio.setEnabled(v));
    bind('s-drift', 'driftButton', v => document.body.classList.toggle('no-drift-btn', !v));
    bind('s-shake', 'shake', v => { game.shakeEnabled = v; });
    bind('s-quality', 'quality', v => game.setQuality(v ? 'high' : 'low'));
    bind('s-debug', 'debug', v => this.onDebug(v));

    // garage: drag to orbit the car
    const canvas = $('game');
    canvas.addEventListener('pointerdown', e => { if (game.state === 'garage') this.dragging = { x: e.clientX, yaw: game.garageYaw }; });
    window.addEventListener('pointermove', e => { if (this.dragging) game.garageYaw = this.dragging.yaw - (e.clientX - this.dragging.x) * 0.012; });
    window.addEventListener('pointerup', () => { this.dragging = null; });
    document.addEventListener('visibilitychange', () => { if (document.hidden && game.state === 'play') this.pause(); });
    window.addEventListener('keydown', e => {
      if (e.code === 'Escape' || e.code === 'KeyP') { if (game.state === 'play') this.pause(); else if (game.state === 'paused') { this.show('hud'); game.resume(); } }
      if (e.code === 'Enter' && (game.state === 'menu' || game.state === 'over')) this.play();
    });
  }

  /** Set by main.ts: show or hide the developer overlay. */
  onDebug: (v: boolean) => void = () => {};
  private settingsReturn = 'menu';

  show(...ids: string[]) {
    for (const s of this.screens) $(s).classList.toggle('show', ids.includes(s));
    document.body.classList.toggle('playing', ids.includes('hud'));
  }

  currentLook(spec: CarSpec): CarLook {
    const saved = (this.data.colors as any)[spec.id];
    if (saved && typeof saved === 'object') return { ...saved };
    return { paint: 0, rim: spec.design.defaultRim, finish: 0 };
  }

  menu() {
    const spec = CARS.find(c => c.id === this.data.carId) ?? CARS[0];
    this.game.setCar(spec, this.currentLook(spec));
    this.game.enterMenu();
    $('menu-best').textContent = fmt(this.data.best);
    $('menu-car').textContent = spec.name;
    this.show('menu');
  }

  play() {
    const spec = CARS.find(c => c.id === this.data.carId) ?? CARS[0];
    if (this.game.spec.id !== spec.id) this.game.setCar(spec, this.currentLook(spec));
    else this.game.setLook(this.currentLook(spec));
    this.game.start();
    $('hud-best').textContent = fmt(this.data.best);
    $('toasts').innerHTML = '';
    $('drift').classList.remove('on');
    this.lastMult = 1;
    const hint = $('hint'); hint.classList.remove('hide');
    clearTimeout(this.hintTimer); this.hintTimer = window.setTimeout(() => hint.classList.add('hide'), this.data.totalRuns < 3 ? 4500 : 1800);
    this.show('hud');
  }

  pause() { if (this.game.state !== 'play') return; this.game.pause(); this.show('hud', 'pause'); }

  openSettings() { this.settingsReturn = this.game.state === 'menu' ? 'menu' : 'menu'; this.show('menu', 'settings'); }

  // ---------------- garage -----------------
  openGarage() {
    this.gIndex = Math.max(0, CARS.findIndex(c => c.id === this.data.carId));
    this.game.enterGarage();
    this.garageCar(this.gIndex, true);
    this.show('garage');
  }

  private garageCar(i: number, force = false) {
    const n = CARS.length;
    i = ((i % n) + n) % n;
    if (i === this.gIndex && !force) return;
    this.gIndex = i;
    const spec = CARS[i];
    this.gLook = this.currentLook(spec);
    this.game.setCar(spec, this.gLook);
    this.game.enterGarage();
    this.game.garageYaw = 0.65;
    $('g-name').textContent = spec.name;
    $('g-cat').textContent = spec.category;
    $('g-count').textContent = `${i + 1}/${n}`;
    $('g-tag').textContent = `“${spec.tagline}”`;
    const st = spec.stats;
    $('g-stats').innerHTML = ([['POWER', st.power], ['GRIP', st.grip], ['DRIFT', st.drift], ['WEIGHT', st.weight]] as [string, number][])
      .map(([k, v]) => `<span>${k}</span><div class="bar"><i style="width:${Math.round(v * 100)}%"></i></div>`).join('')
      + `<span>DRIVE</span><span class="drv">${spec.drivetrain} · ${Math.round(spec.mass)} KG</span>`;
    this.renderGarageOptions();
  }

  private renderGarageOptions() {
    const spec = CARS[this.gIndex];
    const unlocked = this.data.best >= spec.unlockScore;
    const pc = $('g-paints'); pc.innerHTML = '';
    spec.paints.forEach((p, k) => {
      const b = document.createElement('button'); b.className = 'swatch' + (k === this.gLook.paint ? ' on' : '');
      b.style.background = p.color; b.setAttribute('aria-label', p.name);
      b.onclick = () => { this.gLook.paint = k; this.game.setLook(this.gLook); this.persistLook(); this.renderGarageOptions(); };
      pc.appendChild(b);
    });
    $('g-paint-name').textContent = spec.paints[this.gLook.paint % spec.paints.length].name;
    const rc = $('g-rims'); rc.innerHTML = '';
    RIMS.forEach((r, k) => {
      const b = document.createElement('button'); b.className = 'chip' + (k === this.gLook.rim ? ' on' : ''); b.textContent = r.name;
      b.onclick = () => { this.gLook.rim = k; this.game.setLook(this.gLook); this.persistLook(); this.renderGarageOptions(); };
      rc.appendChild(b);
    });
    const fc = $('g-finish'); fc.innerHTML = '';
    RIM_FINISHES.forEach((f, k) => {
      const b = document.createElement('button'); b.className = 'swatch' + (k === this.gLook.finish ? ' on' : '');
      b.style.background = f.color; b.setAttribute('aria-label', f.name);
      b.onclick = () => { this.gLook.finish = k; this.game.setLook(this.gLook); this.persistLook(); this.renderGarageOptions(); };
      fc.appendChild(b);
    });
    $('g-rim-name').textContent = `${RIMS[this.gLook.rim].name} · ${RIM_FINISHES[this.gLook.finish].name}`;
    const sel = $<HTMLButtonElement>('g-select');
    if (!unlocked) { sel.disabled = true; sel.textContent = `LOCKED · BEST ${fmt(spec.unlockScore)}`; }
    else if (spec.id === this.data.carId) { sel.disabled = false; sel.textContent = 'SELECTED · DRIVE'; }
    else { sel.disabled = false; sel.textContent = 'SELECT'; }
  }

  private persistLook() {
    (this.data.colors as any)[CARS[this.gIndex].id] = { ...this.gLook };
    save(this.data);
  }

  private selectCar() {
    const spec = CARS[this.gIndex];
    if (this.data.best < spec.unlockScore) return;
    if (this.data.carId === spec.id) { this.play(); return; }
    this.data.carId = spec.id; save(this.data);
    this.renderGarageOptions();
  }

  // ---------------- HUD -----------------
  private hud(h: Hud) {
    $('hud-score').textContent = fmt(h.score);
    $('hud-speed').textContent = String(Math.round(h.kmh));
    $('hud-dist').textContent = fmt(h.distance);
    $('drift').classList.toggle('on', h.drifting);
    $('pending').textContent = fmt(h.pending);
    $('mult-txt').textContent = `x${h.mult}`;
    ($('mult-ring') as unknown as SVGCircleElement).style.strokeDashoffset = String(106.8 * (1 - h.multProgress));
    $('tag-angle').textContent = `${Math.round(h.driftDeg)}°`;
    $('tag-close').classList.toggle('on', h.close);
  }

  private toast(html: string, cls: string) {
    const box = $('toasts');
    const el = document.createElement('div'); el.className = 'toast ' + cls; el.innerHTML = html;
    box.prepend(el);
    while (box.children.length > 3) box.lastChild!.remove();
    setTimeout(() => el.remove(), 1400);
  }

  private event(e: ScoreEvent) {
    if (e.type === 'bank') this.toast(`+${fmt(e.amount)}<small>${e.label}${e.mult > 1 ? ` · x${e.mult}` : ''}</small>`, 'good');
    else if (e.type === 'fail') this.toast(`${e.reason}<small>${e.lost > 0 ? `−${fmt(e.lost)} LOST` : 'COMBO RESET'}</small>`, 'bad');
    else if (e.type === 'mult') {
      const m = $('mult'); m.classList.remove('bump'); void m.offsetWidth; m.classList.add('bump');
      this.lastMult = e.mult;
    }
  }

  private gameOver(r: RunResult) {
    const d = this.data;
    const prevBest = d.best;
    const newBest = r.score > d.best;
    if (newBest) d.best = r.score;
    d.bestDistance = Math.max(d.bestDistance, r.distance);
    d.totalRuns++;
    d.history = [r.score, ...d.history].slice(0, 20);
    save(d);
    $('o-reason').textContent = r.reason;
    $('o-score').textContent = fmt(r.score);
    $('o-best').textContent = fmt(d.best);
    $('o-newbest').classList.toggle('on', newBest && r.score > 0);
    $('o-dist').textContent = fmt(r.distance);
    $('o-long').textContent = `${r.longestDrift.toFixed(1)}s`;
    $('o-combo').textContent = `x${r.bestCombo || 1}`;
    const unlocked = CARS.filter(c => c.unlockScore > prevBest && c.unlockScore <= d.best);
    const next = CARS.find(c => c.unlockScore > d.best);
    const ul = $('o-unlock');
    if (unlocked.length) { ul.innerHTML = `UNLOCKED: ${unlocked.map(c => c.name).join(', ')}`; ul.classList.add('on'); }
    else if (next) { ul.innerHTML = `${fmt(next.unlockScore - d.best)} more to unlock ${next.name}`; ul.classList.add('on'); }
    else ul.classList.remove('on');
    this.show('hud', 'over');
    document.body.classList.remove('playing');
  }
}
