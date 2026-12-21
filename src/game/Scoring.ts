/**
 * Drift scoring.
 *
 * While drifting, points accrue into a *pending* pot based on angle, speed,
 * consistency (steady angle beats wobbling), and proximity to the road edge.
 * When a drift ends, the pot is banked (x multiplier). The multiplier grows
 * with continuous drift time and survives short gaps between drifts (a chain).
 * Losing control (rail, cone, grass, spin) throws the pending pot away and
 * resets the chain: risk vs reward.
 */

export type ScoreEvent =
  | { type: 'start' }
  | { type: 'mult'; mult: number }
  | { type: 'bank'; amount: number; mult: number; label: string }
  | { type: 'fail'; reason: string; lost: number }
  | { type: 'close' }
  | { type: 'chainEnd' };

export interface DriftSample {
  driftDeg: number;
  speed: number;
  edgeDist: number;   // metres between car body and road edge / rail (can be negative)
  onRoad: boolean;
}

export const DRIFT_MIN_DEG = 13;
const BANK_DELAY = 0.75;     // time out of drift before banking
const CHAIN_WINDOW = 2.2;    // time out of drift before the multiplier resets
const MULT_STEP = 1.6;       // seconds of drift per multiplier step
const MAX_MULT = 10;

export class Scoring {
  total = 0;
  pending = 0;
  mult = 1;
  drifting = false;
  driftTime = 0;          // current drift duration
  chainDrift = 0;         // drift seconds accumulated toward next multiplier step
  outTime = 0;            // time since the drift ended
  closeTime = 0;          // time spent near the edge in current drift
  closeFlag = false;
  angleEma = 0;
  jitter = 0;             // EMA of |d angle/dt|
  consistency = 1;
  longestDrift = 0;
  bestCombo = 0;
  driftCount = 0;
  events: ScoreEvent[] = [];
  private lastAngle = 0;

  reset() {
    this.total = 0; this.pending = 0; this.mult = 1; this.drifting = false;
    this.driftTime = 0; this.chainDrift = 0; this.outTime = 99; this.closeTime = 0;
    this.angleEma = 0; this.jitter = 0; this.consistency = 1; this.longestDrift = 0;
    this.bestCombo = 0; this.driftCount = 0; this.events = []; this.closeFlag = false;
  }

  /** multiplier progress 0..1 toward the next step */
  get multProgress(): number { return this.mult >= MAX_MULT ? 1 : this.chainDrift / MULT_STEP; }

  update(dt: number, d: DriftSample) {
    const drifting = d.driftDeg >= DRIFT_MIN_DEG && d.speed > 8 && d.onRoad;
    const dAng = Math.abs(d.driftDeg - this.lastAngle) / Math.max(dt, 1e-4);
    this.lastAngle = d.driftDeg;

    if (drifting) {
      if (!this.drifting) {
        this.drifting = true;
        if (this.outTime > BANK_DELAY || this.pending === 0) { this.driftTime = 0; this.closeTime = 0; this.jitter = 0; this.angleEma = d.driftDeg; }
        this.events.push({ type: 'start' });
      }
      this.outTime = 0;
      this.driftTime += dt;
      this.longestDrift = Math.max(this.longestDrift, this.driftTime);

      // consistency: a held, steady angle scores more than see-sawing
      this.jitter += (Math.min(dAng, 200) - this.jitter) * Math.min(1, dt * 3);
      this.angleEma += (d.driftDeg - this.angleEma) * Math.min(1, dt * 4);
      this.consistency = Math.max(0.7, Math.min(1.25, 1.3 - this.jitter / 70));

      const angleF = Math.min(1.35, (Math.min(d.driftDeg, 70) - 8) / 32);
      const speedF = Math.max(0.3, d.speed / 24);
      let prox = 1;
      if (d.edgeDist < 1.4) {
        prox = 1 + Math.min(1, (1.4 - Math.max(0, d.edgeDist)) / 1.4);
        this.closeTime += dt;
        if (!this.closeFlag && this.closeTime > 0.2) { this.closeFlag = true; this.events.push({ type: 'close' }); }
      }
      const durationF = 1 + Math.min(1, this.driftTime / 6) * 0.5;
      this.pending += 140 * angleF * speedF * prox * this.consistency * durationF * dt;

      this.chainDrift += dt * (prox > 1 ? 1.4 : 1);
      if (this.chainDrift >= MULT_STEP && this.mult < MAX_MULT) {
        this.chainDrift -= MULT_STEP;
        this.mult++;
        this.bestCombo = Math.max(this.bestCombo, this.mult);
        this.events.push({ type: 'mult', mult: this.mult });
      }
    } else {
      this.drifting = false;
      this.outTime += dt;
      if (this.pending > 0 && this.outTime > BANK_DELAY) this.bank();
      if (this.outTime > CHAIN_WINDOW && this.mult > 1) {
        this.mult = 1; this.chainDrift = 0;
        this.events.push({ type: 'chainEnd' });
      }
      if (this.outTime > CHAIN_WINDOW) this.chainDrift = Math.max(0, this.chainDrift - dt);
    }
  }

  private bank() {
    const amount = Math.round(this.pending * this.mult);
    this.total += amount;
    this.driftCount++;
    let label = 'DRIFT';
    if (this.closeTime > 0.8) label = 'EDGE MASTER';
    else if (this.driftTime > 5) label = 'ENDLESS DRIFT';
    else if (this.driftTime > 3) label = 'LONG DRIFT';
    else if (this.consistency > 1.15 && this.driftTime > 1.5) label = 'CLEAN DRIFT';
    else if (this.angleEma > 42) label = 'DEEP ANGLE';
    else if (amount > 2000) label = 'GREAT DRIFT';
    else if (amount < 150) label = 'NICE';
    this.events.push({ type: 'bank', amount, mult: this.mult, label });
    this.pending = 0; this.closeTime = 0; this.closeFlag = false; this.driftTime = 0;
  }

  /** lose control: pending pot and chain are gone */
  fail(reason: string) {
    const lost = Math.round(this.pending * this.mult);
    if (this.pending > 0 || this.mult > 1) this.events.push({ type: 'fail', reason, lost });
    this.pending = 0; this.mult = 1; this.chainDrift = 0; this.driftTime = 0;
    this.closeTime = 0; this.closeFlag = false; this.drifting = false; this.outTime = 99;
  }

  /** end of run: an unbanked drift in progress is lost */
  finish() { this.pending = 0; }
}
