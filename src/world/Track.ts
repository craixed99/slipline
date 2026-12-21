/**
 * Endless procedural road centerline.
 *
 * The road is described by curvature as a function of distance. Every corner
 * gets clothoid (linearly ramped curvature) entry/exit, so the geometry never
 * has sharp or broken transitions. The generator steers the overall heading
 * back toward "north" and rejects candidates that would cross older road.
 */

export const SPACING = 1.0; // metres between centerline samples

export interface TrackSample {
  x: number; y: number;
  heading: number;      // radians, CCW from +x
  k: number;            // curvature (1/m), + = turning left
  s: number;            // distance along track
  half: number;         // road half width
  railL: boolean; railR: boolean;
}

export interface Obstacle {
  id: number;
  s: number; lateral: number; x: number; y: number;
  radius: number; kind: 'cone' | 'barrel';
  hit: boolean;
}

export interface TrackQuery {
  index: number;   // global index of sample before the projection
  s: number;       // continuous distance
  lateral: number; // + left of centre
  heading: number;
  k: number;
  half: number;
  railL: boolean; railR: boolean;
}

interface Piece { len: number; k0: number; k1: number; }

/** small deterministic RNG so every run can be seeded */
export class Rng {
  private s: number;
  constructor(seed: number) { this.s = (seed >>> 0) || 1; }
  next(): number {
    let t = (this.s += 0x6d2b79f5);
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }
  range(a: number, b: number) { return a + (b - a) * this.next(); }
  pick<T>(arr: T[]): T { return arr[Math.floor(this.next() * arr.length)]; }
}

const NORTH = Math.PI / 2;
const DEG = Math.PI / 180;

export class Track {
  samples: TrackSample[] = [];
  base = 0;                 // global index of samples[0]
  obstacles: Obstacle[] = [];
  private rng: Rng;
  private pending: Piece[] = [];
  private grid = new Map<string, number[]>(); // global indices
  private cell = 40;
  private obstacleId = 0;
  private lastObstacleS = 120;
  /** total generated length */
  get endS(): number { return this.samples.length ? this.samples[this.samples.length - 1].s : 0; }
  get endIndex(): number { return this.base + this.samples.length - 1; }

  constructor(seed: number) {
    this.rng = new Rng(seed);
    // start: a long straight run-up heading north
    this.push({ x: 0, y: 0, heading: NORTH, k: 0, s: 0, half: 7, railL: false, railR: false });
    this.pending.push({ len: 70, k0: 0, k1: 0 });
    this.ensure(600);
  }

  get(i: number): TrackSample {
    const j = i - this.base;
    return this.samples[Math.max(0, Math.min(this.samples.length - 1, j))];
  }

  difficulty(s: number): number { return Math.min(1, s / 7000); }

  private halfWidth(s: number): number {
    const d = this.difficulty(s);
    return 7.0 - 1.2 * d;
  }

  private push(p: TrackSample) {
    this.samples.push(p);
    const gi = this.base + this.samples.length - 1;
    const key = `${Math.floor(p.x / this.cell)},${Math.floor(p.y / this.cell)}`;
    let a = this.grid.get(key);
    if (!a) { a = []; this.grid.set(key, a); }
    a.push(gi);
  }

  /** generate until the track reaches distance s */
  ensure(s: number) {
    while (this.endS < s) {
      if (!this.pending.length) this.planNext();
      const p = this.pending.shift()!;
      this.emit(p);
    }
  }

  /** drop samples far behind distance s */
  trim(s: number) {
    const keepFrom = s - 250;
    let n = 0;
    while (n < this.samples.length - 2 && this.samples[n].s < keepFrom) n++;
    if (n > 200) {
      this.samples.splice(0, n);
      this.base += n;
      // rebuild grid lazily for remaining (cheap enough, happens rarely)
      this.grid.clear();
      for (let i = 0; i < this.samples.length; i++) {
        const p = this.samples[i];
        const key = `${Math.floor(p.x / this.cell)},${Math.floor(p.y / this.cell)}`;
        let a = this.grid.get(key);
        if (!a) { a = []; this.grid.set(key, a); }
        a.push(this.base + i);
      }
      this.obstacles = this.obstacles.filter(o => o.s > keepFrom);
    }
  }

  private emit(p: Piece) {
    const n = Math.max(1, Math.round(p.len / SPACING));
    let last = this.samples[this.samples.length - 1];
    for (let i = 1; i <= n; i++) {
      const t = i / n;
      const k = p.k0 + (p.k1 - p.k0) * t;
      // midpoint integration of heading for accuracy
      const kPrev = last.k;
      const h = last.heading + (k + kPrev) * 0.5 * SPACING;
      const hm = (h + last.heading) * 0.5;
      const s = last.s + SPACING;
      const rail = Math.abs(k) > 1 / 62;
      const cur: TrackSample = {
        x: last.x + Math.cos(hm) * SPACING,
        y: last.y + Math.sin(hm) * SPACING,
        heading: h, k, s, half: this.halfWidth(s),
        railL: rail && k < 0, railR: rail && k > 0,
      };
      this.push(cur);
      last = cur;
    }
  }

  /** simulate a list of pieces from the current end to test for self-intersection */
  private wouldCollide(pieces: Piece[]): { bad: boolean; endHeading: number } {
    let last = this.samples[this.samples.length - 1];
    let x = last.x, y = last.y, h = last.heading, kp = last.k;
    const minGi = this.endIndex - 45;
    const clearance = 2 * 7 + 18;
    const own: number[] = []; // candidate's own samples, to stop hairpin legs touching
    for (const p of pieces) {
      const n = Math.max(1, Math.round(p.len / SPACING));
      for (let i = 1; i <= n; i++) {
        const k = p.k0 + (p.k1 - p.k0) * (i / n);
        const nh = h + (k + kp) * 0.5 * SPACING;
        const hm = (h + nh) * 0.5;
        x += Math.cos(hm) * SPACING; y += Math.sin(hm) * SPACING; h = nh; kp = k;
        if (i % 4 !== 0) continue;
        const n2 = own.length / 2;
        for (let k = 0; k < n2 - 24; k += 2) { // samples more than ~96 m earlier in the candidate
          const dx = own[k * 2] - x, dy = own[k * 2 + 1] - y;
          if (dx * dx + dy * dy < clearance * clearance) return { bad: true, endHeading: h };
        }
        own.push(x, y);
        const cx = Math.floor(x / this.cell), cy = Math.floor(y / this.cell);
        for (let gx = cx - 1; gx <= cx + 1; gx++) for (let gy = cy - 1; gy <= cy + 1; gy++) {
          const a = this.grid.get(`${gx},${gy}`);
          if (!a) continue;
          for (const gi of a) {
            if (gi > minGi) continue;
            const q = this.get(gi);
            const dx = q.x - x, dy = q.y - y;
            if (dx * dx + dy * dy < clearance * clearance) return { bad: true, endHeading: h };
          }
        }
      }
    }
    return { bad: false, endHeading: h };
  }

  private corner(angle: number, radius: number, sign: number): Piece[] {
    const k = sign / radius;
    const arc = angle * radius;              // length if no transitions
    const T = Math.min(26, Math.max(8, arc * 0.35));
    const mid = Math.max(0, arc - T);        // clothoid ramps each add T/2 worth of turn
    return [
      { len: T, k0: 0, k1: k },
      ...(mid > 0.5 ? [{ len: mid, k0: k, k1: k }] : []),
      { len: T, k0: k, k1: 0 },
    ];
  }

  private planNext() {
    const r = this.rng;
    const end = this.samples[this.samples.length - 1];
    const d = this.difficulty(end.s);
    const dev = end.heading - NORTH;

    for (let attempt = 0; attempt < 14; attempt++) {
      // choose a turn direction that tends to bring us back north
      let sign = r.next() < 0.5 ? 1 : -1;
      if (Math.abs(dev) > 35 * DEG && r.next() < 0.85) sign = dev > 0 ? -1 : 1;
      if (attempt > 8) sign = dev > 0 ? -1 : 1;
      const room = (115 * DEG) - sign * dev; // max turn before exceeding heading limit
      const roll = r.next();
      let pieces: Piece[] = [];
      const straight = r.range(12, 55) * (1 - 0.5 * d);

      if (roll < 0.30) {
        // sweeping corner
        const R = r.range(70, 110) - 20 * d;
        const ang = Math.min(room, r.range(40, 85) * DEG);
        if (ang < 20 * DEG) continue;
        pieces = this.corner(ang, R, sign);
      } else if (roll < 0.60) {
        // medium corner
        const R = r.range(36, 58) - 10 * d;
        const ang = Math.min(room, r.range(60, 110) * DEG);
        if (ang < 30 * DEG) continue;
        pieces = this.corner(ang, R, sign);
      } else if (roll < 0.82) {
        // S-curve: two opposite corners back to back
        const R1 = r.range(36, 60) - 10 * d, R2 = r.range(36, 60) - 10 * d;
        const a1 = Math.min(room, r.range(45, 85) * DEG);
        const a2 = r.range(45, 85) * DEG;
        if (a1 < 25 * DEG) continue;
        pieces = [...this.corner(a1, R1, sign), { len: r.range(4, 14), k0: 0, k1: 0 }, ...this.corner(a2, R2, -sign)];
      } else {
        // hairpin (more likely later)
        if (end.s < 600 || r.next() > 0.35 + 0.5 * d) { continue; }
        const R = r.range(22, 29) - 3 * d;
        const ang = Math.min(room, r.range(130, 170) * DEG);
        if (ang < 100 * DEG) continue;
        pieces = this.corner(ang, R, sign);
      }
      pieces.push({ len: straight, k0: 0, k1: 0 });

      const res = this.wouldCollide(pieces);
      if (res.bad) continue;
      if (Math.abs(res.endHeading - NORTH) > 125 * DEG) continue;
      this.pending.push(...pieces);
      this.planObstacles(pieces);
      return;
    }
    // fallback: gentle turn toward north then straight
    const sign = dev > 0 ? -1 : 1;
    const ang = Math.min(Math.abs(dev), 60 * DEG);
    if (ang > 5 * DEG) this.pending.push(...this.corner(ang, 120, sign));
    this.pending.push({ len: 40, k0: 0, k1: 0 });
  }

  private planObstacles(pieces: Piece[]) {
    // place cone groups on straights after the first stretch, density grows with difficulty
    let s = this.endS;
    for (const p of pieces) {
      const startS = s; s += p.len;
      const d = this.difficulty(startS);
      if (startS < 350) continue;
      if (p.k0 === 0 && p.k1 === 0 && p.len > 25 && startS - this.lastObstacleS > 140 - 60 * d) {
        if (this.rng.next() < 0.35 + 0.4 * d) {
          const at = startS + p.len * this.rng.range(0.3, 0.7);
          const side = this.rng.next() < 0.5 ? -1 : 1;
          const count = 2 + Math.floor(this.rng.next() * (2 + 2 * d));
          for (let i = 0; i < count; i++) {
            this.obstacles.push({
              id: this.obstacleId++, s: at + i * 2.2, lateral: side * this.rng.range(0.5, 3.5) - side * i * 0.4,
              x: 0, y: 0, radius: 0.45, kind: this.rng.next() < 0.75 ? 'cone' : 'barrel', hit: false,
            });
          }
          this.lastObstacleS = at;
        }
      }
    }
  }

  /** resolve obstacle world positions once the road exists there */
  resolveObstacles() {
    for (const o of this.obstacles) {
      if (o.x !== 0 || o.y !== 0) continue;
      if (o.s > this.endS) continue;
      const p = this.pointAt(o.s, o.lateral);
      o.x = p.x; o.y = p.y;
    }
  }

  /** world point at distance s, lateral offset (left +) */
  pointAt(s: number, lateral: number): { x: number; y: number; heading: number } {
    const f = s / SPACING;
    const i0 = Math.floor(f);
    const a = this.get(i0), b = this.get(i0 + 1);
    const t = Math.max(0, Math.min(1, f - i0));
    const x = a.x + (b.x - a.x) * t, y = a.y + (b.y - a.y) * t;
    const h = a.heading + (b.heading - a.heading) * t;
    return { x: x - Math.sin(h) * lateral, y: y + Math.cos(h) * lateral, heading: h };
  }

  /** true if (x,y) is within `margin` metres of any road centreline sample (uses the spatial grid) */
  nearRoad(x: number, y: number, margin: number): boolean {
    const cx = Math.floor(x / this.cell), cy = Math.floor(y / this.cell);
    const r = Math.ceil(margin / this.cell);
    for (let gx = cx - r; gx <= cx + r; gx++) for (let gy = cy - r; gy <= cy + r; gy++) {
      const a = this.grid.get(`${gx},${gy}`);
      if (!a) continue;
      for (let k = 0; k < a.length; k += 2) {
        const q = this.get(a[k]);
        const m = margin + q.half;
        const dx = q.x - x, dy = q.y - y;
        if (dx * dx + dy * dy < m * m) return true;
      }
    }
    return false;
  }

  /** nearest point on centerline around a hint index */
  query(x: number, y: number, hint: number): TrackQuery {
    let best = hint, bestD = Infinity;
    const lo = Math.max(this.base, hint - 30), hi = Math.min(this.endIndex - 1, hint + 60);
    for (let i = lo; i <= hi; i++) {
      const p = this.get(i);
      const dx = p.x - x, dy = p.y - y;
      const dd = dx * dx + dy * dy;
      if (dd < bestD) { bestD = dd; best = i; }
    }
    // project onto segment (best, best+1) or (best-1, best)
    let i = best;
    const p = this.get(i), q = this.get(i + 1);
    let tx = q.x - p.x, ty = q.y - p.y;
    let t = ((x - p.x) * tx + (y - p.y) * ty) / (tx * tx + ty * ty);
    if (t < 0 && i > this.base) {
      i -= 1;
      const p2 = this.get(i);
      tx = p.x - p2.x; ty = p.y - p2.y;
      t = ((x - p2.x) * tx + (y - p2.y) * ty) / (tx * tx + ty * ty);
    }
    t = Math.max(0, Math.min(1, t));
    const a = this.get(i), b = this.get(i + 1);
    const px = a.x + (b.x - a.x) * t, py = a.y + (b.y - a.y) * t;
    const h = a.heading + (b.heading - a.heading) * t;
    const lateral = -(x - px) * Math.sin(h) + (y - py) * Math.cos(h);
    return {
      index: i, s: a.s + SPACING * t, lateral, heading: h,
      k: a.k + (b.k - a.k) * t, half: a.half + (b.half - a.half) * t,
      railL: a.railL || b.railL, railR: a.railR || b.railR,
    };
  }
}
