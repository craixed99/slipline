/**
 * Fully synthesized audio (no asset files):
 *  - engine: detuned saw + square through a resonant low-pass, with a
 *    simulated gearbox so revs climb and drop on shifts
 *  - tire screech: band-passed noise with a wobbling centre frequency,
 *    volume follows slip angle
 *  - gravel rumble on grass, rail scrape, UI blips and combo arpeggios
 * The context is created/resumed on the first user gesture (iOS requirement).
 */

const GEARS = [0, 3.2, 2.1, 1.5, 1.15, 0.92];

export class AudioEngine {
  ctx: AudioContext | null = null;
  private master!: GainNode;
  private engGain!: GainNode;
  private osc1!: OscillatorNode; private osc2!: OscillatorNode; private osc3!: OscillatorNode;
  private engFilter!: BiquadFilterNode;
  private screechGain!: GainNode; private screechFilter!: BiquadFilterNode; private screechFilter2!: BiquadFilterNode;
  private rumbleGain!: GainNode;
  private scrapeGain!: GainNode;
  private noiseBuf!: AudioBuffer;
  enabled = true;
  private gear = 1;
  private rpm = 900;
  private wob = 0;

  unlock() {
    if (!this.ctx) this.init();
    if (this.ctx && this.ctx.state !== 'running') this.ctx.resume().catch(() => {});
  }

  private init() {
    const AC: typeof AudioContext = (window as any).AudioContext || (window as any).webkitAudioContext;
    if (!AC) return;
    const ctx = new AC();
    this.ctx = ctx;
    this.master = ctx.createGain();
    this.master.gain.value = this.enabled ? 0.8 : 0;
    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -14; comp.ratio.value = 4;
    this.master.connect(comp).connect(ctx.destination);

    // noise buffer
    const len = ctx.sampleRate * 2;
    this.noiseBuf = ctx.createBuffer(1, len, ctx.sampleRate);
    const d = this.noiseBuf.getChannelData(0);
    let b = 0;
    for (let i = 0; i < len; i++) { const w = Math.random() * 2 - 1; b = 0.97 * b + 0.03 * w; d[i] = w * 0.6 + b * 2; }

    // engine
    this.engFilter = ctx.createBiquadFilter();
    this.engFilter.type = 'lowpass'; this.engFilter.Q.value = 4; this.engFilter.frequency.value = 600;
    this.engGain = ctx.createGain(); this.engGain.gain.value = 0;
    this.osc1 = ctx.createOscillator(); this.osc1.type = 'sawtooth';
    this.osc2 = ctx.createOscillator(); this.osc2.type = 'square';
    this.osc3 = ctx.createOscillator(); this.osc3.type = 'sawtooth';
    const g1 = ctx.createGain(); g1.gain.value = 0.35;
    const g2 = ctx.createGain(); g2.gain.value = 0.25;
    const g3 = ctx.createGain(); g3.gain.value = 0.2;
    this.osc1.connect(g1).connect(this.engFilter);
    this.osc2.connect(g2).connect(this.engFilter);
    this.osc3.connect(g3).connect(this.engFilter);
    this.engFilter.connect(this.engGain).connect(this.master);
    this.osc1.start(); this.osc2.start(); this.osc3.start();

    // screech
    const sn = ctx.createBufferSource(); sn.buffer = this.noiseBuf; sn.loop = true;
    this.screechFilter = ctx.createBiquadFilter(); this.screechFilter.type = 'bandpass';
    this.screechFilter.frequency.value = 1500; this.screechFilter.Q.value = 6;
    this.screechFilter2 = ctx.createBiquadFilter(); this.screechFilter2.type = 'bandpass';
    this.screechFilter2.frequency.value = 2600; this.screechFilter2.Q.value = 9;
    this.screechGain = ctx.createGain(); this.screechGain.gain.value = 0;
    sn.connect(this.screechFilter).connect(this.screechGain);
    sn.connect(this.screechFilter2).connect(this.screechGain);
    this.screechGain.connect(this.master);
    sn.start();

    // gravel rumble
    const rn = ctx.createBufferSource(); rn.buffer = this.noiseBuf; rn.loop = true; rn.playbackRate.value = 0.5;
    const rf = ctx.createBiquadFilter(); rf.type = 'lowpass'; rf.frequency.value = 380;
    this.rumbleGain = ctx.createGain(); this.rumbleGain.gain.value = 0;
    rn.connect(rf).connect(this.rumbleGain).connect(this.master); rn.start();

    // rail scrape
    const scn = ctx.createBufferSource(); scn.buffer = this.noiseBuf; scn.loop = true; scn.playbackRate.value = 1.6;
    const scf = ctx.createBiquadFilter(); scf.type = 'highpass'; scf.frequency.value = 2500;
    this.scrapeGain = ctx.createGain(); this.scrapeGain.gain.value = 0;
    scn.connect(scf).connect(this.scrapeGain).connect(this.master); scn.start();
  }

  setEnabled(on: boolean) {
    this.enabled = on;
    if (this.ctx) this.master.gain.setTargetAtTime(on ? 0.8 : 0, this.ctx.currentTime, 0.05);
  }

  /** call every frame */
  update(dt: number, p: { speed: number; throttle: number; slip: number; grass: number; scrape: number; active: boolean }) {
    const ctx = this.ctx; if (!ctx) return;
    const t = ctx.currentTime;
    // gearbox: pick gear from road speed, wheelspin adds revs while sliding
    const kmh = p.speed * 3.6;
    const wheelKmh = kmh * (1 + p.slip * 0.35);
    let target = 900;
    if (p.active) {
      while (this.gear < GEARS.length - 1 && wheelKmh * GEARS[this.gear] * 38 > 7200) this.gear++;
      while (this.gear > 1 && wheelKmh * GEARS[this.gear - 1] * 38 < 5200) this.gear--;
      target = Math.max(1100, wheelKmh * GEARS[this.gear] * 38);
    }
    this.rpm += (Math.min(7600, target) - this.rpm) * Math.min(1, dt * 9);
    const f = 28 + this.rpm / 60 * 0.95;
    this.osc1.frequency.setTargetAtTime(f, t, 0.02);
    this.osc2.frequency.setTargetAtTime(f * 0.5, t, 0.02);
    this.osc3.frequency.setTargetAtTime(f * 1.007, t, 0.02);
    this.engFilter.frequency.setTargetAtTime(300 + this.rpm * 0.28 * (0.6 + p.throttle * 0.4), t, 0.03);
    this.engGain.gain.setTargetAtTime(p.active ? 0.16 + p.throttle * 0.08 : 0.07, t, 0.05);

    // screech: starts around 8 deg, saturates at ~35 deg
    this.wob += dt * (6 + Math.random() * 4);
    const sl = Math.max(0, Math.min(1, p.slip));
    const sv = p.active ? sl * sl * 0.5 * Math.min(1, p.speed / 8) * (1 - p.grass) : 0;
    this.screechGain.gain.setTargetAtTime(sv, t, 0.04);
    this.screechFilter.frequency.setTargetAtTime(1250 + sl * 500 + Math.sin(this.wob) * 120, t, 0.03);
    this.screechFilter2.frequency.setTargetAtTime(2300 + sl * 600 + Math.cos(this.wob * 1.3) * 200, t, 0.03);
    this.rumbleGain.gain.setTargetAtTime(p.active ? p.grass * Math.min(1, p.speed / 10) * 0.6 : 0, t, 0.05);
    this.scrapeGain.gain.setTargetAtTime(p.active ? p.scrape * 0.5 : 0, t, 0.02);
  }

  private tone(freq: number, dur: number, type: OscillatorType, vol: number, when = 0, slide = 0) {
    const ctx = this.ctx; if (!ctx || !this.enabled) return;
    const t = ctx.currentTime + when;
    const o = ctx.createOscillator(); o.type = type;
    o.frequency.setValueAtTime(freq, t);
    if (slide) o.frequency.exponentialRampToValueAtTime(Math.max(30, freq * slide), t + dur);
    const g = ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(vol, t + 0.01);
    g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
    o.connect(g).connect(this.master);
    o.start(t); o.stop(t + dur + 0.05);
  }

  multUp(mult: number) {
    const base = 440 * Math.pow(2, Math.min(mult, 10) / 12 * 1.5);
    this.tone(base, 0.12, 'triangle', 0.22);
    this.tone(base * 1.5, 0.16, 'sine', 0.16, 0.06);
  }
  bank(mult: number) {
    const notes = [0, 4, 7, 12];
    const root = 520 * Math.pow(2, Math.min(mult, 10) / 24);
    notes.forEach((n, i) => this.tone(root * Math.pow(2, n / 12), 0.18, 'triangle', 0.18, i * 0.055));
  }
  close() { this.tone(1800, 0.08, 'sine', 0.12); this.tone(2400, 0.1, 'sine', 0.1, 0.05); }
  fail() { this.tone(330, 0.35, 'square', 0.12, 0, 0.4); this.tone(220, 0.4, 'sawtooth', 0.08, 0.05, 0.5); }
  click() { this.tone(900, 0.05, 'sine', 0.12); }
  hit() {
    const ctx = this.ctx; if (!ctx || !this.enabled) return;
    const s = ctx.createBufferSource(); s.buffer = this.noiseBuf;
    const f = ctx.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = 900;
    const g = ctx.createGain(); const t = ctx.currentTime;
    g.gain.setValueAtTime(0.6, t); g.gain.exponentialRampToValueAtTime(0.001, t + 0.35);
    s.connect(f).connect(g).connect(this.master); s.start(t); s.stop(t + 0.4);
  }
  crash() { this.hit(); this.tone(120, 0.6, 'sawtooth', 0.15, 0, 0.3); }
}
