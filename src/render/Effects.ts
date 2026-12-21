import * as THREE from 'three';

/** Tyre marks: two ribbons written into a fixed ring buffer (no allocations at runtime). */
export class Skidmarks {
  mesh: THREE.Mesh;
  private max = 2400;
  private pos: Float32Array; private col: Float32Array;
  private head = 0;
  private last: (THREE.Vector3 | null)[] = [null, null];
  private lastSide: (THREE.Vector3 | null)[] = [null, null];
  private geo: THREE.BufferGeometry;

  constructor() {
    const n = this.max * 4;
    this.pos = new Float32Array(n * 3); this.col = new Float32Array(n * 4);
    const idx = new Uint32Array(this.max * 6);
    for (let q = 0; q < this.max; q++) { const o = q * 4; idx.set([o, o + 1, o + 2, o, o + 2, o + 3], q * 6); }
    this.geo = new THREE.BufferGeometry();
    this.geo.setAttribute('position', new THREE.BufferAttribute(this.pos, 3).setUsage(THREE.DynamicDrawUsage));
    this.geo.setAttribute('color', new THREE.BufferAttribute(this.col, 4).setUsage(THREE.DynamicDrawUsage));
    this.geo.setIndex(new THREE.BufferAttribute(idx, 1));
    const mat = new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 });
    this.mesh = new THREE.Mesh(this.geo, mat);
    this.mesh.frustumCulled = false; this.mesh.renderOrder = 1;
  }

  reset() { this.pos.fill(0); this.col.fill(0); this.head = 0; this.last = [null, null]; this.geo.attributes.position.needsUpdate = true; this.geo.attributes.color.needsUpdate = true; }

  /** wheel world position (three coords), car heading, intensity 0..1 */
  add(i: number, p: THREE.Vector3, heading: number, intensity: number, tint = 0.05) {
    if (intensity <= 0.02) { this.last[i] = null; return; }
    const prev = this.last[i];
    const w = 0.13;
    // side vector perpendicular to heading in the ground plane (three: forward = (cos, 0, -sin))
    const sx = Math.sin(heading) * w, sz = Math.cos(heading) * w;
    if (!prev) { this.last[i] = p.clone(); this.lastSide[i] = new THREE.Vector3(sx, 0, sz); return; }
    if (prev.distanceToSquared(p) < 0.09) return;
    const ps = this.lastSide[i]!;
    const q = this.head; this.head = (this.head + 1) % this.max;
    const y = 0.03;
    const o = q * 12, P = this.pos;
    P[o] = prev.x - ps.x; P[o + 1] = y; P[o + 2] = prev.z - ps.z;
    P[o + 3] = prev.x + ps.x; P[o + 4] = y; P[o + 5] = prev.z + ps.z;
    P[o + 6] = p.x + sx; P[o + 7] = y; P[o + 8] = p.z + sz;
    P[o + 9] = p.x - sx; P[o + 10] = y; P[o + 11] = p.z - sz;
    const a = Math.min(0.62, intensity * 0.62);
    for (let k = 0; k < 4; k++) { const c = q * 16 + k * 4; this.col[c] = tint; this.col[c + 1] = tint; this.col[c + 2] = tint * 1.05; this.col[c + 3] = a; }
    const pa = this.geo.attributes.position as THREE.BufferAttribute, ca = this.geo.attributes.color as THREE.BufferAttribute;
    pa.addUpdateRange(q * 12, 12); ca.addUpdateRange(q * 16, 16);
    pa.needsUpdate = true; ca.needsUpdate = true;
    prev.copy(p); ps.set(sx, 0, sz);
  }
}

const particleVS = `
attribute float size; attribute float alpha; attribute vec3 tint;
varying float vA; varying vec3 vC;
uniform float uScale;
void main(){
  vA = alpha; vC = tint;
  vec4 mv = modelViewMatrix * vec4(position, 1.0);
  gl_PointSize = size * uScale / -mv.z;
  gl_Position = projectionMatrix * mv;
}`;
const smokeFS = `
varying float vA; varying vec3 vC;
void main(){
  vec2 d = gl_PointCoord - 0.5;
  float r = dot(d, d) * 4.0;
  if (r > 1.0) discard;
  float a = (1.0 - r) * (1.0 - r) * vA;
  gl_FragColor = vec4(vC, a);
}`;

/** Generic CPU-simulated point particles with soft round sprites. */
export class Particles {
  points: THREE.Points;
  private n: number;
  private p: Float32Array; private v: Float32Array; private life: Float32Array; private maxLife: Float32Array;
  private size: Float32Array; private grow: Float32Array; private alpha: Float32Array; private a0: Float32Array;
  private tint: Float32Array; private drag: Float32Array; private grav: Float32Array;
  private next = 0;
  private uniforms = { uScale: { value: 300 } };

  constructor(n: number, additive = false) {
    this.n = n;
    this.p = new Float32Array(n * 3); this.v = new Float32Array(n * 3);
    this.life = new Float32Array(n); this.maxLife = new Float32Array(n).fill(1);
    this.size = new Float32Array(n); this.grow = new Float32Array(n); this.alpha = new Float32Array(n); this.a0 = new Float32Array(n);
    this.tint = new Float32Array(n * 3); this.drag = new Float32Array(n); this.grav = new Float32Array(n);
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(this.p, 3).setUsage(THREE.DynamicDrawUsage));
    g.setAttribute('size', new THREE.BufferAttribute(this.size, 1).setUsage(THREE.DynamicDrawUsage));
    g.setAttribute('alpha', new THREE.BufferAttribute(this.alpha, 1).setUsage(THREE.DynamicDrawUsage));
    g.setAttribute('tint', new THREE.BufferAttribute(this.tint, 3).setUsage(THREE.DynamicDrawUsage));
    const m = new THREE.ShaderMaterial({
      uniforms: this.uniforms, vertexShader: particleVS, fragmentShader: smokeFS,
      transparent: true, depthWrite: false, blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending,
    });
    this.points = new THREE.Points(g, m);
    this.points.frustumCulled = false;
  }

  setViewport(h: number, fovDeg: number) { this.uniforms.uScale.value = h / (2 * Math.tan(fovDeg * Math.PI / 360)); }

  reset() { this.life.fill(0); this.alpha.fill(0); }

  spawn(x: number, y: number, z: number, vx: number, vy: number, vz: number, o: { life: number; size: number; grow: number; alpha: number; color: THREE.Color; drag?: number; gravity?: number }) {
    const i = this.next; this.next = (this.next + 1) % this.n;
    const j = i * 3;
    this.p[j] = x; this.p[j + 1] = y; this.p[j + 2] = z; this.v[j] = vx; this.v[j + 1] = vy; this.v[j + 2] = vz;
    this.life[i] = o.life; this.maxLife[i] = o.life; this.size[i] = o.size; this.grow[i] = o.grow;
    this.a0[i] = o.alpha; this.alpha[i] = o.alpha; this.tint[j] = o.color.r; this.tint[j + 1] = o.color.g; this.tint[j + 2] = o.color.b;
    this.drag[i] = o.drag ?? 1.5; this.grav[i] = o.gravity ?? 0;
  }

  update(dt: number) {
    for (let i = 0; i < this.n; i++) {
      if (this.life[i] <= 0) { this.alpha[i] = 0; continue; }
      this.life[i] -= dt;
      const t = 1 - this.life[i] / this.maxLife[i];
      const k = Math.exp(-this.drag[i] * dt);
      this.v[i * 3] *= k; this.v[i * 3 + 1] = this.v[i * 3 + 1] * k - this.grav[i] * dt; this.v[i * 3 + 2] *= k;
      this.p[i * 3] += this.v[i * 3] * dt; this.p[i * 3 + 1] += this.v[i * 3 + 1] * dt; this.p[i * 3 + 2] += this.v[i * 3 + 2] * dt;
      if (this.p[i * 3 + 1] < 0.02) { this.p[i * 3 + 1] = 0.02; this.v[i * 3 + 1] *= -0.4; }
      this.size[i] += this.grow[i] * dt;
      this.alpha[i] = this.a0[i] * (t < 0.12 ? t / 0.12 : 1 - (t - 0.12) / 0.88);
    }
    const g = this.points.geometry;
    g.attributes.position.needsUpdate = true; g.attributes.size.needsUpdate = true;
    g.attributes.alpha.needsUpdate = true; g.attributes.tint.needsUpdate = true;
  }
}

/** Streaks of air around the car at high speed. */
export class SpeedLines {
  lines: THREE.LineSegments;
  private n = 40;
  private pos: Float32Array;
  private seeds: Float32Array;
  private mat: THREE.LineBasicMaterial;
  constructor() {
    this.pos = new Float32Array(this.n * 6);
    this.seeds = new Float32Array(this.n * 3);
    for (let i = 0; i < this.n; i++) this.respawn(i, 0, 0, 0, true);
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(this.pos, 3).setUsage(THREE.DynamicDrawUsage));
    this.mat = new THREE.LineBasicMaterial({ color: '#ffffff', transparent: true, opacity: 0, depthWrite: false });
    this.lines = new THREE.LineSegments(g, this.mat);
    this.lines.frustumCulled = false;
  }
  private respawn(i: number, _x: number, _z: number, _h: number, init = false) {
    this.seeds[i * 3] = (Math.random() - 0.5) * 22;          // lateral
    this.seeds[i * 3 + 1] = 0.5 + Math.random() * 4;          // height
    this.seeds[i * 3 + 2] = init ? Math.random() * 60 - 20 : 40 + Math.random() * 10; // along
  }
  update(dt: number, x: number, z: number, dirX: number, dirZ: number, speed: number) {
    const k = Math.max(0, Math.min(1, (speed - 26) / 6));
    this.mat.opacity = k * 0.14;
    this.lines.visible = k > 0.01;
    if (!this.lines.visible) return;
    const sx = -dirZ, sz = dirX;
    const len = 2 + speed * 0.12;
    for (let i = 0; i < this.n; i++) {
      this.seeds[i * 3 + 2] -= speed * 1.6 * dt;
      if (this.seeds[i * 3 + 2] < -25) this.respawn(i, x, z, 0);
      const lat = this.seeds[i * 3], h = this.seeds[i * 3 + 1], a = this.seeds[i * 3 + 2];
      if (Math.abs(lat) < 2.5) this.seeds[i * 3] = Math.sign(lat || 1) * 3;
      const px = x + dirX * a + sx * lat, pz = z + dirZ * a + sz * lat;
      this.pos.set([px, h, pz, px + dirX * len, h, pz + dirZ * len], i * 6);
    }
    this.lines.geometry.attributes.position.needsUpdate = true;
  }
}
