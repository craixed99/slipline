import * as THREE from 'three';
import type { CarDesign } from '../../cars/cars';

/**
 * Parametric car body.
 *
 * The lower body is lofted from ~110 cross-sections. Each section is a
 * shaped profile (flat floor, rounded sill, vertical door skin, a sharp
 * shoulder crease and a crowned top) scaled by three side/plan curves:
 * roofline-free top line, underside line and plan half-width (squircle
 * nose/tail rounding plus wheel-arch flares). Wheel openings are cut out
 * of the side and finished with a lip and a black liner.
 *
 * The greenhouse is a second loft (windshield -> roof -> rear glass) with
 * tumblehome; its triangles are split into glass / paint / gloss-black
 * pillar groups by position and normal.
 *
 * Coordinates: x forward (0 = physics centre of mass), y up, z to the right.
 */

export const MAT = { paint: 0, glass: 1, trim: 2, gloss: 3 } as const;

/** monotone cubic (Fritsch-Carlson) — smooth, never overshoots */
export function monotone(xs: number[], ys: number[]): (x: number) => number {
  const n = xs.length;
  const d: number[] = [], m: number[] = new Array(n);
  for (let i = 0; i < n - 1; i++) d.push((ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]));
  m[0] = d[0]; m[n - 1] = d[n - 2];
  for (let i = 1; i < n - 1; i++) m[i] = d[i - 1] * d[i] <= 0 ? 0 : (d[i - 1] + d[i]) / 2;
  for (let i = 0; i < n - 1; i++) {
    if (d[i] === 0) { m[i] = 0; m[i + 1] = 0; continue; }
    const a = m[i] / d[i], b = m[i + 1] / d[i], s = a * a + b * b;
    if (s > 9) { const t = 3 / Math.sqrt(s); m[i] = t * a * d[i]; m[i + 1] = t * b * d[i]; }
  }
  return (x: number) => {
    if (x <= xs[0]) return ys[0];
    if (x >= xs[n - 1]) return ys[n - 1];
    let i = 0; while (x > xs[i + 1]) i++;
    const h = xs[i + 1] - xs[i], t = (x - xs[i]) / h;
    const t2 = t * t, t3 = t2 * t;
    return (2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h * m[i] + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h * m[i + 1];
  };
}

function sortedSpline(pts: [number, number][]) {
  pts.sort((a, b) => a[0] - b[0]);
  const xs: number[] = [], ys: number[] = [];
  for (const [x, y] of pts) { if (xs.length && x - xs[xs.length - 1] < 1e-4) continue; xs.push(x); ys.push(y); }
  return monotone(xs, ys);
}

// lower body cross-section (right half), from floor centre to roof-line centre
const LOWER: [number, number][] = [
  [0, 0], [0.8, 0], [0.9, 0.012], [0.955, 0.05], [0.985, 0.13], [0.995, 0.24],
  [1.0, 0.38], [1.0, 0.52], [0.998, 0.6], [0.99, 0.66], [1.0, 0.68],   // shoulder crease
  [0.99, 0.76], [0.965, 0.85], [0.92, 0.925], [0.84, 0.97], [0.7, 0.993], [0.45, 1.0], [0, 1.0],
];
// greenhouse section (right half), bottom (belt) to roof centre. Rows double
// as material bands: 0-1 belt trim, 1-4 side glass, 4-5 frame, 5+ roof/glass.
const CABIN: [number, number][] = [
  [1.0, 0], [0.995, 0.05], [0.978, 0.3], [0.955, 0.55], [0.925, 0.76], [0.895, 0.83],
  [0.835, 0.91], [0.73, 0.968], [0.56, 0.994], [0.3, 1.0], [0, 1.0],
];

export interface BodyGeom {
  geometry: THREE.BufferGeometry;      // groups: paint, glass, trim, gloss
  noseX: number; tailX: number; frontAxle: number; rearAxle: number;
  archR: number;
  hw: (x: number) => number;           // plan half-width of the lower body
  yTop: (x: number) => number; yBot: (x: number) => number;
  yRoof: (x: number) => number;
  cowlX: number; roofFrontX: number; roofRearX: number; cabinEndX: number;
  sideZ: (x: number, y: number) => number; // body skin half-width at (x, y)
  wheelZ: number;
  cabHalf: (x: number, yn: number) => number;
}

export function buildBody(d: CarDesign, cgToFront: number, cgToRear: number): BodyGeom {
  const frontAxle = cgToFront, rearAxle = -cgToRear;
  const noseX = frontAxle + d.frontOverhang;
  const tailX = noseX - d.length;
  const archR = d.wheelR + 0.038;
  const W2 = d.width / 2;
  const cowlX = frontAxle - d.cowl;
  const roofFrontX = cowlX - d.windshield;
  const roofRearX = rearAxle + d.roofRear;
  const cabinEndX = Math.max(tailX + 0.1, rearAxle + d.cabinEnd);
  const isWagon = d.kind === 'wagon';

  // ---- side & plan curves ----------------------------------------------------
  const deckEnd = tailX + 0.14;
  const top: [number, number][] = [
    [tailX, d.tailTop - 0.16], [tailX + 0.012, d.tailTop - 0.07], [tailX + 0.045, d.tailTop - 0.015], [tailX + 0.1, d.tailTop],
    [deckEnd + 0.12, (d.tailTop + d.deckH) / 2 + (d.kind === 'fastback' ? 0.015 : 0)],
    [cabinEndX - 0.05, d.deckH], [cabinEndX + 0.25, d.beltH + 0.01],
    [cowlX - 0.2, d.beltH], [cowlX, d.beltH - 0.005],
    [cowlX + 0.45, d.beltH - 0.045], [frontAxle, (d.beltH + d.noseTop) / 2 - 0.01],
    [noseX - 0.34, d.noseTop + 0.035], [noseX - 0.14, d.noseTop + 0.005], [noseX - 0.05, d.noseTop - 0.025], [noseX - 0.012, d.noseTop - 0.09], [noseX, d.noseTop - 0.2],
  ];
  if (isWagon) { top.splice(3, 2, [cabinEndX + 0.02, d.beltH]); }
  const yTop = sortedSpline(top);
  const sill = d.groundClear;
  const yBot = sortedSpline([
    [tailX, d.bumperBotR + 0.14], [tailX + 0.012, d.bumperBotR + 0.06], [tailX + 0.06, d.bumperBotR + 0.01], [tailX + 0.25, d.bumperBotR],
    [rearAxle - 0.2, sill + 0.03], [rearAxle + archR + 0.15, sill], [frontAxle - archR - 0.15, sill],
    [frontAxle + 0.25, sill + 0.02], [noseX - 0.22, d.bumperBotF], [noseX - 0.04, d.bumperBotF + 0.02], [noseX - 0.008, d.bumperBotF + 0.07], [noseX, d.bumperBotF + 0.16],
  ]);
  const squircle = (e: number, L: number, p: number) => e >= L ? 1 : e <= 0 ? 0 : Math.pow(1 - Math.pow(1 - e / L, p), 1 / p);
  const flareBump = (x: number, ax: number) => {
    const t = Math.abs(x - ax) / (archR + 0.35);
    return t >= 1 ? 0 : 0.5 + 0.5 * Math.cos(t * Math.PI);
  };
  const hw = (x: number) => {
    const base = W2 * squircle(noseX - x, d.noseLen, d.nosePow) * squircle(x - tailX, d.tailLen, d.tailPow);
    const taper = 1 - 0.035 * Math.max(0, (x - frontAxle) / d.frontOverhang); // nose slightly narrower
    return base * taper * (1 + d.flare * (flareBump(x, frontAxle) + flareBump(x, rearAxle)) - d.flare * 0.6);
  };

  // roof line for the greenhouse
  const H = d.height;
  const roofPts: [number, number][] = [
    [cowlX, d.beltH - 0.02], [cowlX - d.windshield * 0.3, d.beltH + (H - d.beltH) * 0.42],
    [cowlX - d.windshield * 0.75, H - 0.04], [roofFrontX, H - 0.012],
    [(roofFrontX + roofRearX) / 2, H],
    [roofRearX, H - 0.02],
  ];
  if (isWagon) {
    roofPts.push([cabinEndX + 0.16, H - 0.07], [cabinEndX + 0.03, d.beltH + (H - d.beltH) * 0.45], [cabinEndX, d.beltH - 0.02]);
  } else {
    const run = roofRearX - cabinEndX;
    roofPts.push([roofRearX - run * 0.3, H - (H - d.deckH) * 0.25], [roofRearX - run * 0.7, d.deckH + (H - d.deckH) * 0.3], [cabinEndX, d.deckH - 0.03]);
  }
  const yRoof = sortedSpline(roofPts);

  // ---- stations (denser at the ends) --------------------------------------------
  const xsSet: number[] = [];
  const N = 110;
  for (let i = 0; i <= N; i++) {
    const t = i / N;
    const u = 0.5 - 0.5 * Math.cos(Math.PI * t); // cosine spacing
    xsSet.push(tailX + d.length * (0.25 * u + 0.75 * t));
  }
  xsSet.sort((a, b) => a - b);

  const pos: number[] = [], uvs: number[] = [];
  const groups: number[][] = [[], [], [], []];
  const U = (x: number) => (x - tailX) / d.length;

  // lower body ring: right half then mirrored left half (shared centre points)
  const ringR = LOWER;
  const ringPts: [number, number][] = [...ringR];
  for (let j = ringR.length - 2; j >= 1; j--) ringPts.push([-ringR[j][0], ringR[j][1]]);
  const RN = ringPts.length; // closed ring

  const lowerStart = 0;
  for (const x of xsSet) {
    const w = hw(x), yb = yBot(x), yt = yTop(x);
    for (const [zn, yn] of ringPts) {
      const y = yb + yn * (yt - yb);
      pos.push(x, y, zn * w);
      uvs.push(U(x), y / H);
    }
  }
  const wheelCut = (cx: number, cy: number, z: number, w: number) =>
    Math.abs(z) > 0.55 * w && (Math.hypot(cx - frontAxle, cy - d.wheelR) < archR || Math.hypot(cx - rearAxle, cy - d.wheelR) < archR);

  const P = (i: number) => new THREE.Vector3(pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]);
  const tri = (a: number, b: number, c: number, classify: (cen: THREE.Vector3, n: THREE.Vector3) => number) => {
    const A = P(a), B = P(b), C = P(c);
    const n = new THREE.Vector3().subVectors(B, A).cross(new THREE.Vector3().subVectors(C, A));
    if (n.lengthSq() < 1e-12) return;
    n.normalize();
    const cen = A.add(B).add(C).multiplyScalar(1 / 3);
    const g = classify(cen, n);
    if (g >= 0) groups[g].push(a, b, c);
  };

  const rowYn = (j: number) => ringPts[j][1];
  for (let si = 0; si < xsSet.length - 1; si++) {
    const r0 = lowerStart + si * RN, r1 = r0 + RN;
    for (let j = 0; j < RN; j++) {
      const j1 = (j + 1) % RN;
      // underside, rocker and lower valance: black, following the section rows
      const ynAvg = (rowYn(j) + rowYn(j1)) / 2;
      const grp = ynAvg < 0.04 ? MAT.trim : MAT.paint;
      const cls = (cen: THREE.Vector3) => wheelCut(cen.x, cen.y, cen.z, hw(cen.x)) ? -1 : grp;
      // ring goes floor -> +z side -> top -> -z side; outward winding per derivation
      tri(r0 + j, r1 + j1, r0 + j1, cls);
      tri(r0 + j, r1 + j, r1 + j1, cls);
    }
  }

  // ---- greenhouse --------------------------------------------------------------
  const cabRing: [number, number][] = [...CABIN];
  for (let j = CABIN.length - 2; j >= 0; j--) cabRing.push([-CABIN[j][0], CABIN[j][1]]);
  const CN = cabRing.length; // open ring (bottom edges not joined)
  const cabXs: number[] = [];
  const CNS = 64;
  for (let i = 0; i <= CNS; i++) {
    const t = i / CNS; const u = 0.5 - 0.5 * Math.cos(Math.PI * t);
    cabXs.push(cabinEndX + (cowlX - cabinEndX) * (0.4 * u + 0.6 * t));
  }
  const cabStart = pos.length / 3;
  const inset = 0.935;
  const cabHalf = (x: number, yn: number) => {
    const wb = hw(x) * inset;
    return wb * (1 - (1 - d.tumble) * Math.pow(yn, 1.4));
  };
  for (const x of cabXs) {
    const yb = d.beltH - 0.03, yr = Math.max(yb, yRoof(x));
    for (const [zn, yn] of cabRing) {
      const y = yb + yn * (yr - yb);
      const sgn = Math.sign(zn) || 1;
      const zz = Math.abs(zn) * cabHalf(x, yn) / (CABIN[0][0]);
      pos.push(x, y, sgn * zz);
      uvs.push(0.996, 0.996);
    }
  }
  const glassSideEnd = rearAxle + d.sideGlassEnd;
  const bPillar = d.doors === 4 ? cowlX - 1.0 : (d.kind === 'coupe' || d.kind === 'fastback') ? glassSideEnd + 0.38 : -99;
  const half = CABIN.length - 1; // index of the roof centre in the ring
  const rowOf = (j: number) => (j <= half ? j : 2 * half - j);
  for (let si = 0; si < cabXs.length - 1; si++) {
    const r0 = cabStart + si * CN, r1 = r0 + CN;
    const xm = (cabXs[si] + cabXs[si + 1]) / 2;
    for (let j = 0; j < CN - 1; j++) {
      const j1 = j + 1;
      const band = Math.min(rowOf(j), rowOf(j1));
      const inSide = xm > glassSideEnd && xm < cowlX - 0.04;
      let grp: number;
      if (band === 0) grp = inSide ? MAT.gloss : MAT.paint;               // belt-line trim
      else if (band <= 3) {
        if (!inSide) grp = MAT.paint;
        else if (Math.abs(xm - bPillar) < (d.doors === 4 ? 0.055 : 0.02)) grp = MAT.gloss;
        else grp = MAT.glass;
      } else if (band === 4) grp = inSide ? MAT.gloss : MAT.paint;        // window frame
      else if (band === 5) grp = d.blackRoof ? MAT.gloss : MAT.paint;      // roof rail / A-pillar
      else if (xm > roofFrontX - 0.01 && xm < cowlX - 0.01) grp = MAT.glass; // windshield
      else if (xm < roofRearX + 0.01 && xm > cabinEndX + 0.01) grp = MAT.glass; // rear glass
      else grp = d.blackRoof ? MAT.gloss : MAT.paint;
      const cls = () => grp;
      // cabin ring runs the same way as the lower ring on each side (upward on +z)
      tri(r0 + j, r1 + j1, r0 + j1, cls);
      tri(r0 + j, r1 + j, r1 + j1, cls);
    }
  }

  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
  geo.setAttribute('uv', new THREE.Float32BufferAttribute(uvs, 2));
  const index: number[] = [];
  groups.forEach((g, i) => { geo.addGroup(index.length, g.length, i); index.push(...g); });
  geo.setIndex(index);
  geo.computeVertexNormals();

  const sideZ = (x: number, y: number) => {
    const yb = yBot(x), yt = yTop(x);
    const yn = (y - yb) / Math.max(0.01, yt - yb);
    let zn = 1;
    for (let i = 0; i < LOWER.length - 1; i++) {
      const [z0, y0] = LOWER[i], [z1, y1] = LOWER[i + 1];
      if (yn >= y0 && yn <= y1 && y1 > y0) { zn = z0 + (z1 - z0) * (yn - y0) / (y1 - y0); break; }
    }
    return zn * hw(x);
  };
  const wheelZ = Math.min(sideZ(frontAxle, d.wheelR + 0.15), sideZ(rearAxle, d.wheelR + 0.15)) - d.tireW / 2 - 0.015;

  return { cabHalf, geometry: geo, noseX, tailX, frontAxle, rearAxle, archR, hw, yTop, yBot, yRoof, cowlX, roofFrontX, roofRearX, cabinEndX, sideZ, wheelZ };
}
