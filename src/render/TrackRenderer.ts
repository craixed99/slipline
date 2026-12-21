import * as THREE from 'three';
import { Track, SPACING, type Obstacle } from '../world/Track';
import { biomeAt, sceneryBiome, mixColor, type Biome } from './Theme';
import { Rng } from '../world/Track';

/**
 * Streams the road into chunk meshes ahead of the player and disposes them
 * behind. Each chunk = 1 road mesh (asphalt, edge lines, centre dashes,
 * curbs on corners, gravel shoulders), 1 guardrail mesh, and instanced
 * scenery (trees by biome, rocks, grass tufts). Draw calls stay ~6/chunk.
 */

const CHUNK = 40; // samples per chunk
export const RAIL_OFFSET = 1.7; // rail distance beyond road edge

let asphaltTex: THREE.Texture | null = null;
function asphalt(): THREE.Texture {
  if (asphaltTex) return asphaltTex;
  const c = document.createElement('canvas'); c.width = c.height = 256;
  const g = c.getContext('2d')!;
  const img = g.createImageData(256, 256);
  for (let i = 0; i < 256 * 256; i++) {
    const n = 225 + Math.random() * 30 - (Math.random() < 0.04 ? 40 : 0);
    img.data[i * 4] = img.data[i * 4 + 1] = img.data[i * 4 + 2] = n; img.data[i * 4 + 3] = 255;
  }
  g.putImageData(img, 0, 0);
  // faint tyre-polished lanes
  g.fillStyle = 'rgba(255,255,255,0.05)';
  g.fillRect(40, 0, 40, 256); g.fillRect(176, 0, 40, 256);
  asphaltTex = new THREE.CanvasTexture(c);
  asphaltTex.wrapS = asphaltTex.wrapT = THREE.RepeatWrapping;
  asphaltTex.anisotropy = 4;
  asphaltTex.colorSpace = THREE.SRGBColorSpace;
  return asphaltTex;
}

// ---------- scenery geometry (vertex coloured, merged) -------------------------
function colored(geo: THREE.BufferGeometry, col: string, dy = 0): THREE.BufferGeometry {
  const g = geo.index ? geo.toNonIndexed() : geo;
  g.translate(0, dy, 0);
  const c = new THREE.Color(col);
  const arr = new Float32Array(g.attributes.position.count * 3);
  for (let i = 0; i < arr.length; i += 3) { arr[i] = c.r; arr[i + 1] = c.g; arr[i + 2] = c.b; }
  g.setAttribute('color', new THREE.BufferAttribute(arr, 3));
  g.deleteAttribute('uv');
  return g;
}
function merge(list: THREE.BufferGeometry[]): THREE.BufferGeometry {
  let n = 0; for (const g of list) n += g.attributes.position.count;
  const pos = new Float32Array(n * 3), nor = new Float32Array(n * 3), col = new Float32Array(n * 3);
  let o = 0;
  for (const g of list) {
    g.computeVertexNormals();
    pos.set(g.attributes.position.array as Float32Array, o * 3);
    nor.set(g.attributes.normal.array as Float32Array, o * 3);
    col.set(g.attributes.color.array as Float32Array, o * 3);
    o += g.attributes.position.count;
  }
  const out = new THREE.BufferGeometry();
  out.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  out.setAttribute('normal', new THREE.BufferAttribute(nor, 3));
  out.setAttribute('color', new THREE.BufferAttribute(col, 3));
  return out;
}

function treeGeometry(b: Biome): THREE.BufferGeometry {
  const f = b.foliage;
  if (b.treeKind === 'pine' || b.treeKind === 'snowpine') {
    const parts = [colored(new THREE.CylinderGeometry(0.18, 0.28, 2.2, 6), b.trunk, 1.1)];
    const tiers = [[2.4, 3.2, 2.0], [1.9, 2.6, 3.6], [1.3, 2.2, 5.0], [0.7, 1.6, 6.2]];
    tiers.forEach(([r, h, y], i) => {
      parts.push(colored(new THREE.ConeGeometry(r, h, 7), f[i % f.length], y));
      if (b.treeKind === 'snowpine') parts.push(colored(new THREE.ConeGeometry(r * 0.55, h * 0.45, 7), '#f4f7fb', y + h * 0.3));
    });
    return merge(parts);
  }
  if (b.treeKind === 'round') {
    return merge([
      colored(new THREE.CylinderGeometry(0.2, 0.3, 2.6, 6), b.trunk, 1.3),
      colored(new THREE.IcosahedronGeometry(2.2, 0), f[0], 4.2),
      colored(new THREE.IcosahedronGeometry(1.6, 0).translate(1.1, 0, 0.5), f[1], 3.6),
      colored(new THREE.IcosahedronGeometry(1.5, 0).translate(-1, 0, -0.6), f[2], 4.8),
    ]);
  }
  // cactus
  const arm = (x: number, y: number, s: number) => [
    colored(new THREE.CylinderGeometry(0.28, 0.28, 1.0, 7).rotateZ(Math.PI / 2).translate(s * (x - 0.4), y, 0), f[1]),
    colored(new THREE.CylinderGeometry(0.26, 0.28, 1.6, 7).translate(s * x, y + 0.8, 0), f[1]),
  ];
  return merge([
    colored(new THREE.CylinderGeometry(0.45, 0.5, 4.6, 8), f[0], 2.3),
    colored(new THREE.SphereGeometry(0.45, 8, 5, 0, Math.PI * 2, 0, Math.PI / 2), f[0], 4.6),
    ...arm(1.0, 2.0, 1), ...arm(0.95, 2.8, -1),
  ]);
}
function rockGeometry(b: Biome): THREE.BufferGeometry {
  const g = new THREE.DodecahedronGeometry(1, 0);
  const p = g.attributes.position as THREE.BufferAttribute;
  for (let i = 0; i < p.count; i++) p.setXYZ(i, p.getX(i) * 1.3, p.getY(i) * 0.7, p.getZ(i));
  return merge([colored(g, b.rock, 0.3)]);
}
function tuftGeometry(): THREE.BufferGeometry {
  const parts: THREE.BufferGeometry[] = [];
  for (let i = 0; i < 5; i++) {
    const c = new THREE.ConeGeometry(0.12, 0.7 + (i % 3) * 0.2, 3);
    c.rotateZ((i - 2) * 0.25); c.translate((i - 2) * 0.12, 0.35, (i % 2) * 0.1);
    parts.push(colored(c, '#ffffff'));
  }
  return merge(parts);
}
function coneGeometry(): THREE.BufferGeometry {
  return merge([
    colored(new THREE.BoxGeometry(0.55, 0.06, 0.55), '#222222', 0.03),
    colored(new THREE.ConeGeometry(0.24, 0.75, 12), '#ff6a13', 0.43),
    colored(new THREE.CylinderGeometry(0.13, 0.16, 0.12, 12), '#f8f8f8', 0.5),
  ]);
}
function barrelGeometry(): THREE.BufferGeometry {
  return merge([
    colored(new THREE.CylinderGeometry(0.42, 0.42, 0.35, 14), '#f26a1b', 0.18),
    colored(new THREE.CylinderGeometry(0.43, 0.43, 0.14, 14), '#f5f5f5', 0.42),
    colored(new THREE.CylinderGeometry(0.42, 0.42, 0.35, 14), '#f26a1b', 0.66),
    colored(new THREE.CylinderGeometry(0.38, 0.42, 0.08, 14), '#e0e0e0', 0.87),
  ]);
}

interface Chunk { start: number; end: number; group: THREE.Group; disposables: { dispose(): void }[]; }

export class TrackRenderer {
  group = new THREE.Group();
  private chunks: Chunk[] = [];
  private nextStart = 0;
  private roadMat: THREE.MeshLambertMaterial;
  private railMat: THREE.MeshLambertMaterial;
  private sceneryMat: THREE.MeshLambertMaterial;
  private treeGeo = new Map<string, THREE.BufferGeometry>();
  private rockGeo = new Map<string, THREE.BufferGeometry>();
  private tuft = tuftGeometry();
  readonly sway = { value: 0 };
  // obstacles
  private coneMesh: THREE.InstancedMesh;
  private barrelMesh: THREE.InstancedMesh;
  private flying = new Map<number, { x: number; y: number; z: number; vx: number; vy: number; vz: number; rx: number; rz: number; vr: number }>();
  private tmpM = new THREE.Matrix4(); private tmpQ = new THREE.Quaternion(); private tmpE = new THREE.Euler();
  private tmpS = new THREE.Vector3(1, 1, 1); private tmpP = new THREE.Vector3();
  shadows = true;

  constructor(private track: Track) {
    this.roadMat = new THREE.MeshLambertMaterial({ vertexColors: true, map: asphalt() });
    this.railMat = new THREE.MeshLambertMaterial({ vertexColors: true, side: THREE.DoubleSide });
    this.sceneryMat = new THREE.MeshLambertMaterial({ vertexColors: true });
    const sway = this.sway;
    this.sceneryMat.onBeforeCompile = (sh) => {
      sh.uniforms.uTime = sway;
      sh.vertexShader = 'uniform float uTime;\n' + sh.vertexShader.replace('#include <begin_vertex>', `
        #include <begin_vertex>
        #ifdef USE_INSTANCING
        float ph = instanceMatrix[3].x * 0.13 + instanceMatrix[3].z * 0.07;
        float h = max(0.0, position.y - 1.0);
        transformed.x += sin(uTime * 1.3 + ph) * 0.035 * h;
        transformed.z += cos(uTime * 1.1 + ph * 1.3) * 0.025 * h;
        #endif`);
    };
    this.coneMesh = new THREE.InstancedMesh(coneGeometry(), this.sceneryMat, 96);
    this.barrelMesh = new THREE.InstancedMesh(barrelGeometry(), this.sceneryMat, 48);
    for (const m of [this.coneMesh, this.barrelMesh]) { m.castShadow = true; m.count = 0; m.frustumCulled = false; this.group.add(m); }
  }

  reset() {
    for (const c of this.chunks) this.disposeChunk(c);
    this.chunks = []; this.nextStart = this.track.base; this.flying.clear();
  }

  private disposeChunk(c: Chunk) {
    this.group.remove(c.group);
    for (const d of c.disposables) d.dispose();
  }

  /** build chunks up to distance s ahead, drop chunks behind sBehind */
  update(sAhead: number, sBehind: number, dt: number) {
    this.sway.value += dt;
    if (this.nextStart < this.track.base) this.nextStart = this.track.base;
    let built = 0;
    while (this.track.get(this.nextStart).s < sAhead && this.nextStart + CHUNK < this.track.endIndex && built < 2) {
      this.buildChunk(this.nextStart, this.nextStart + CHUNK);
      this.nextStart += CHUNK; built++;
    }
    while (this.chunks.length && this.track.get(this.chunks[0].end).s < sBehind) {
      this.disposeChunk(this.chunks.shift()!);
    }
    this.updateObstacles(dt);
  }

  private buildChunk(i0: number, i1: number) {
    const t = this.track;
    const group = new THREE.Group();
    const disposables: { dispose(): void }[] = [];
    const sMid = t.get((i0 + i1) >> 1).s;
    const bio = biomeAt(sMid);
    const col = new THREE.Color();
    const roadC = mixColor(new THREE.Color(), bio.a.road, bio.b.road, bio.t);
    const lineC = mixColor(new THREE.Color(), bio.a.line, bio.b.line, bio.t);
    const shoulderC = mixColor(new THREE.Color(), bio.a.shoulder, bio.b.shoulder, bio.t);
    const curbA = mixColor(new THREE.Color(), bio.a.curbA, bio.b.curbA, bio.t);
    const curbB = mixColor(new THREE.Color(), bio.a.curbB, bio.b.curbB, bio.t);
    const whiteLine = new THREE.Color('#f2f2ee');

    // ----- road ----------------------------------------------------------------
    const pos: number[] = [], cols: number[] = [], uvs: number[] = [], idx: number[] = [];
    const quad = (a: THREE.Vector3, b: THREE.Vector3, c: THREE.Vector3, d: THREE.Vector3, color: THREE.Color, ua: number, ub: number, va: number, vb: number) => {
      const o = pos.length / 3;
      for (const p of [a, b, c, d]) { pos.push(p.x, p.y, p.z); cols.push(color.r, color.g, color.b); }
      uvs.push(ua, va, ub, va, ub, vb, ua, vb);
      idx.push(o, o + 2, o + 1, o, o + 3, o + 2);
    };
    const pt = (i: number, lat: number, y: number) => {
      const p = t.get(i);
      return new THREE.Vector3(p.x - Math.sin(p.heading) * lat, y, -(p.y + Math.cos(p.heading) * lat));
    };
    for (let i = i0; i < i1; i++) {
      const p = t.get(i), q = t.get(i + 1);
      const h = p.half, hq = q.half;
      const curved = Math.abs(p.k) > 1 / 90 || Math.abs(q.k) > 1 / 90;
      const stripe = Math.floor(p.s / 1.6) % 2 === 0;
      const dash = (p.s % 10) < 4;
      // lateral columns: [lat at p, lat at q, colour, y]
      const cols9: [number, number, number, number, THREE.Color, number][] = [];
      const edgeCol = curved ? (stripe ? curbA : curbB) : shoulderC;
      const ey = curved ? 0.045 : 0.012;
      cols9.push([-(h + 1.2), -h, -(hq + 1.2), -hq, edgeCol, ey]);
      cols9.push([h, h + 1.2, hq, hq + 1.2, edgeCol, ey]);
      cols9.push([-h, -h + 0.35, -hq, -hq + 0.35, roadC, 0.02]);
      cols9.push([-h + 0.35, -h + 0.55, -hq + 0.35, -hq + 0.55, whiteLine, 0.022]);
      cols9.push([-h + 0.55, -0.09, -hq + 0.55, -0.09, roadC, 0.02]);
      cols9.push([-0.09, 0.09, -0.09, 0.09, dash ? lineC : roadC, 0.022]);
      cols9.push([0.09, h - 0.55, 0.09, hq - 0.55, roadC, 0.02]);
      cols9.push([h - 0.55, h - 0.35, hq - 0.55, hq - 0.35, whiteLine, 0.022]);
      cols9.push([h - 0.35, h, hq - 0.35, hq, roadC, 0.02]);
      for (const [a0, a1, b0, b1, c, y] of cols9) {
        // quad corners: p@a0, p@a1, q@b1, q@b0 (winding gives +Y normal)
        quad(pt(i, a0, y), pt(i, a1, y), pt(i + 1, b1, y), pt(i + 1, b0, y), c, a0 / 4, a1 / 4, p.s / 4, q.s / 4);
      }
    }
    const roadGeo = new THREE.BufferGeometry();
    roadGeo.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
    roadGeo.setAttribute('color', new THREE.Float32BufferAttribute(cols, 3));
    roadGeo.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
    roadGeo.setIndex(idx);
    roadGeo.computeVertexNormals();
    // ensure upward normals regardless of quad orientation
    const nrm = roadGeo.attributes.normal as THREE.BufferAttribute;
    let flip = false; if (nrm.getY(0) < 0) flip = true;
    if (flip) { for (let k = 0; k < idx.length; k += 3) { const tmp = idx[k + 1]; idx[k + 1] = idx[k + 2]; idx[k + 2] = tmp; } roadGeo.setIndex(idx); roadGeo.computeVertexNormals(); }
    const road = new THREE.Mesh(roadGeo, this.roadMat);
    road.receiveShadow = true;
    group.add(road); disposables.push(roadGeo);

    // ----- guardrails ------------------------------------------------------------
    const rp: number[] = [], rc: number[] = [], ri: number[] = [];
    const metal = new THREE.Color('#b9bec6'), post = new THREE.Color('#6d737c'), refl = new THREE.Color('#ffd23a');
    const railQuad = (a: THREE.Vector3, b: THREE.Vector3, c: THREE.Vector3, d: THREE.Vector3, color: THREE.Color) => {
      const o = rp.length / 3;
      for (const p of [a, b, c, d]) { rp.push(p.x, p.y, p.z); rc.push(color.r, color.g, color.b); }
      ri.push(o, o + 1, o + 2, o, o + 2, o + 3);
    };
    for (const side of [-1, 1]) {
      for (let i = i0; i < i1; i++) {
        const p = t.get(i), q = t.get(i + 1);
        const has = (s: typeof p) => side > 0 ? s.railL : s.railR;
        if (!has(p) || !has(q)) continue;
        const la = side * (p.half + RAIL_OFFSET), lb = side * (q.half + RAIL_OFFSET);
        railQuad(pt(i, la, 0.42), pt(i + 1, lb, 0.42), pt(i + 1, lb, 0.78), pt(i, la, 0.78), metal);
        if (Math.round(p.s) % 3 === 0) {
          const c = pt(i, la + side * 0.12, 0), up = 0.75, w = 0.09;
          const hd = p.heading;
          const fx = Math.cos(hd) * w, fz = -Math.sin(hd) * w;
          railQuad(new THREE.Vector3(c.x - fx, 0, c.z - fz), new THREE.Vector3(c.x + fx, 0, c.z + fz), new THREE.Vector3(c.x + fx, up, c.z + fz), new THREE.Vector3(c.x - fx, up, c.z - fz), post);
          if (Math.round(p.s) % 12 === 0) {
            const r = pt(i, la - side * 0.02, 0.6);
            railQuad(new THREE.Vector3(r.x - fx, 0.55, r.z - fz), new THREE.Vector3(r.x + fx, 0.55, r.z + fz), new THREE.Vector3(r.x + fx, 0.66, r.z + fz), new THREE.Vector3(r.x - fx, 0.66, r.z - fz), refl);
          }
        }
      }
    }
    if (rp.length) {
      const rg = new THREE.BufferGeometry();
      rg.setAttribute('position', new THREE.Float32BufferAttribute(rp, 3));
      rg.setAttribute('color', new THREE.Float32BufferAttribute(rc, 3));
      rg.setIndex(ri); rg.computeVertexNormals();
      const rail = new THREE.Mesh(rg, this.railMat); rail.castShadow = this.shadows;
      group.add(rail); disposables.push(rg);
    }

    // ----- scenery ----------------------------------------------------------------
    const rng = new Rng(i0 * 7919 + 13);
    const sb = sceneryBiome(sMid);
    const treeKey = sb.name;
    if (!this.treeGeo.has(treeKey)) { this.treeGeo.set(treeKey, treeGeometry(sb)); this.rockGeo.set(treeKey, rockGeometry(sb)); }
    const trees: THREE.Matrix4[] = [], rocks: THREE.Matrix4[] = [], tufts: THREE.Matrix4[] = [];
    const treeCols: THREE.Color[] = [], tuftCols: THREE.Color[] = [];
    const m4 = new THREE.Matrix4(), q4 = new THREE.Quaternion(), s4 = new THREE.Vector3(), p4 = new THREE.Vector3();
    const grassA = new THREE.Color(sb.ground), grassB = new THREE.Color(sb.foliage[0]);
    for (let i = i0; i < i1; i += 2) {
      const p = t.get(i);
      for (const side of [-1, 1]) {
        // trees: denser further out, keep a clear verge
        if (rng.next() < 0.55) {
          const lat = side * (p.half + 6 + Math.pow(rng.next(), 1.6) * 55);
          const w = t.pointAt(p.s, lat);
          if (!t.nearRoad(w.x, w.y, 4.5)) {
            const sc = rng.range(0.75, 1.35);
            q4.setFromAxisAngle(new THREE.Vector3(0, 1, 0), rng.range(0, Math.PI * 2));
            trees.push(m4.compose(p4.set(w.x, 0, -w.y), q4, s4.set(sc, sc * rng.range(0.85, 1.2), sc)).clone());
            treeCols.push(new THREE.Color().setHSL(0, 0, rng.range(0.82, 1.1)));
          }
        }
        if (rng.next() < 0.12) {
          const lat = side * (p.half + 3.5 + rng.next() * 25);
          const w = t.pointAt(p.s, lat);
          if (!t.nearRoad(w.x, w.y, 2.5)) {
            const sc = rng.range(0.4, 1.6);
            q4.setFromEuler(new THREE.Euler(rng.range(-0.3, 0.3), rng.range(0, 6.3), rng.range(-0.3, 0.3)));
            rocks.push(m4.compose(p4.set(w.x, -0.15 * sc, -w.y), q4, s4.set(sc, sc, sc)).clone());
          }
        }
        if (sb.treeKind !== 'snowpine' && rng.next() < 0.9) {
          const lat = side * (p.half + 1.6 + rng.next() * 9);
          const w = t.pointAt(p.s + rng.range(-1, 1), lat);
          if (!t.nearRoad(w.x, w.y, 1.2)) {
            const sc = rng.range(0.6, 1.3);
            q4.setFromAxisAngle(new THREE.Vector3(0, 1, 0), rng.range(0, 6.3));
            tufts.push(m4.compose(p4.set(w.x, 0, -w.y), q4, s4.set(sc, sc, sc)).clone());
            tuftCols.push(grassA.clone().lerp(grassB, rng.next() * 0.7).multiplyScalar(0.85));
          }
        }
      }
    }
    const inst = (geo: THREE.BufferGeometry, mats: THREE.Matrix4[], colors: THREE.Color[] | null, cast: boolean) => {
      if (!mats.length) return;
      const m = new THREE.InstancedMesh(geo, this.sceneryMat, mats.length);
      mats.forEach((mm, k) => { m.setMatrixAt(k, mm); if (colors) m.setColorAt(k, colors[k]); });
      m.castShadow = cast && this.shadows; m.receiveShadow = false;
      m.computeBoundingSphere();
      group.add(m);
      disposables.push({ dispose: () => m.dispose() });
    };
    inst(this.treeGeo.get(treeKey)!, trees, treeCols, true);
    inst(this.rockGeo.get(treeKey)!, rocks, null, true);
    inst(this.tuft, tufts, tuftCols, false);

    this.group.add(group);
    this.chunks.push({ start: i0, end: i1, group, disposables });
    void col; void SPACING;
  }

  // ----- obstacles -------------------------------------------------------------------
  knock(o: Obstacle, vx: number, vy: number) {
    const sp = Math.hypot(vx, vy);
    this.flying.set(o.id, { x: o.x, y: 0, z: -o.y, vx: vx * 1.1 + (Math.random() - 0.5) * 3, vy: 3 + sp * 0.25, vz: -vy * 1.1 + (Math.random() - 0.5) * 3, rx: 0, rz: 0, vr: 6 + Math.random() * 8 });
  }

  private updateObstacles(dt: number) {
    let nc = 0, nb = 0;
    for (const o of this.track.obstacles) {
      if (o.x === 0 && o.y === 0) continue;
      const f = this.flying.get(o.id);
      if (f) {
        if (f.y > -2) {
          f.vy -= 18 * dt; f.x += f.vx * dt; f.y += f.vy * dt; f.z += f.vz * dt; f.rx += f.vr * dt; f.rz += f.vr * 0.7 * dt;
          if (f.y < 0) { f.y = 0; f.vy *= -0.3; f.vx *= 0.6; f.vz *= 0.6; f.vr *= 0.6; if (Math.abs(f.vy) < 0.5) f.vy = 0; }
        }
        this.tmpP.set(f.x, f.y, f.z); this.tmpQ.setFromEuler(this.tmpE.set(f.rx, 0, f.rz));
      } else {
        this.tmpP.set(o.x, 0, -o.y); this.tmpQ.identity();
      }
      this.tmpM.compose(this.tmpP, this.tmpQ, this.tmpS);
      if (o.kind === 'cone' && nc < 96) this.coneMesh.setMatrixAt(nc++, this.tmpM);
      else if (o.kind === 'barrel' && nb < 48) this.barrelMesh.setMatrixAt(nb++, this.tmpM);
    }
    this.coneMesh.count = nc; this.barrelMesh.count = nb;
    this.coneMesh.instanceMatrix.needsUpdate = true; this.barrelMesh.instanceMatrix.needsUpdate = true;
  }
}
