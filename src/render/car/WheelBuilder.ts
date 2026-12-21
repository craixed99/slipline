import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { RimOption } from '../../cars/cars';

/**
 * Wheels: lathe-turned tyre with rounded shoulders and tread grooves,
 * extruded multi-spoke rim face (4 designs) with concave dish, barrel,
 * polished lip, centre cap and lug nuts; drilled brake disc and caliper.
 * Geometry is built once per (size, design) and shared by all four wheels.
 */

export interface WheelParts {
  tire: THREE.BufferGeometry;
  face: THREE.BufferGeometry;
  barrel: THREE.BufferGeometry;
  lip: THREE.BufferGeometry;
  disc: THREE.BufferGeometry;
  caliper: THREE.BufferGeometry;
}

function window(path: THREE.Path, rIn: number, rOut: number, a: number, hIn: number, hOut: number, twist = 0, seg = 6) {
  const pts: THREE.Vector2[] = [];
  for (let i = 0; i <= seg; i++) { const t = a - hIn + (2 * hIn) * i / seg; pts.push(new THREE.Vector2(Math.cos(t) * rIn, Math.sin(t) * rIn)); }
  for (let i = 0; i <= seg; i++) { const t = a + twist + hOut - (2 * hOut) * i / seg; pts.push(new THREE.Vector2(Math.cos(t) * rOut, Math.sin(t) * rOut)); }
  path.setFromPoints(pts.reverse());
  path.closePath();
}

export function buildWheelParts(R: number, rimR: number, width: number, rim: RimOption): WheelParts {
  // --- tyre (lathe around Y, then turned to the Z axle) -----------------------
  const w = width / 2;
  const prof: THREE.Vector2[] = [];
  const side = [
    [rimR - 0.008, -w * 0.82], [rimR + 0.01, -w * 0.95], [rimR + 0.03, -w], [R - 0.045, -w * 0.98],
    [R - 0.02, -w * 0.9], [R - 0.006, -w * 0.76],
  ];
  for (const [r, y] of side) prof.push(new THREE.Vector2(r, y));
  // tread with 4 circumferential grooves
  const grooves = 4;
  for (let i = 0; i <= grooves * 2; i++) {
    const y = -w * 0.72 + (w * 1.44) * i / (grooves * 2);
    prof.push(new THREE.Vector2(i % 2 === 1 && i !== grooves ? R - 0.008 : R, y));
  }
  for (let i = side.length - 1; i >= 0; i--) prof.push(new THREE.Vector2(side[i][0], -side[i][1]));
  const tire = new THREE.LatheGeometry(prof, 40);
  tire.rotateX(Math.PI / 2);

  // --- rim face ------------------------------------------------------------------
  const faceR = rimR - 0.012;
  const shape = new THREE.Shape();
  shape.absarc(0, 0, faceR, 0, Math.PI * 2, false);
  const holes: THREE.Path[] = [];
  const add = (n: number, rIn: number, rOut: number, hIn: number, hOut: number, off = 0, twist = 0) => {
    for (let i = 0; i < n; i++) { const p = new THREE.Path(); window(p, rIn * faceR, rOut * faceR, off + i * Math.PI * 2 / n, hIn, hOut, twist); holes.push(p); }
  };
  if (rim.style === 'five') {
    // split five-spoke: each spoke has a thin slot down the middle
    add(5, 0.36, 0.9, 0.3, 0.46);
    add(5, 0.45, 0.86, 0.025, 0.035, Math.PI / 5);
  } else if (rim.style === 'ten') {
    add(5, 0.34, 0.9, 0.24, 0.34);
    add(5, 0.5, 0.9, 0.06, 0.13, Math.PI / 5);
  } else if (rim.style === 'mesh') {
    add(10, 0.32, 0.58, 0.16, 0.2);
    add(20, 0.62, 0.9, 0.09, 0.1, Math.PI / 20);
  } else {
    add(7, 0.34, 0.9, 0.17, 0.3, 0, 0.22);
  }
  shape.holes = holes;
  // centre bore
  const bore = new THREE.Path(); bore.absarc(0, 0, faceR * 0.16, 0, Math.PI * 2, true); shape.holes.push(bore);
  const depth = 0.028;
  const face = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: true, bevelThickness: 0.006, bevelSize: 0.005, bevelSegments: 1, curveSegments: 40 });
  // concave dish: pull the centre of the face inward
  const fp = face.attributes.position as THREE.BufferAttribute;
  for (let i = 0; i < fp.count; i++) {
    const r = Math.hypot(fp.getX(i), fp.getY(i)) / faceR;
    fp.setZ(i, fp.getZ(i) - (1 - r) * 0.045);
  }
  face.computeVertexNormals();
  // centre cap + lug nuts
  const cap = new THREE.CylinderGeometry(faceR * 0.17, faceR * 0.17, 0.02, 20); cap.rotateX(Math.PI / 2); cap.translate(0, 0, depth - 0.045 + 0.004);
  const lugs: THREE.BufferGeometry[] = [cap];
  for (let i = 0; i < 5; i++) {
    const a = i * Math.PI * 2 / 5 + 0.3;
    const l = new THREE.CylinderGeometry(0.011, 0.011, 0.03, 6); l.rotateX(Math.PI / 2);
    l.translate(Math.cos(a) * faceR * 0.27, Math.sin(a) * faceR * 0.27, depth - 0.045);
    lugs.push(l);
  }
  const faceAll = mergeGeometries([face.index ? face.toNonIndexed() : face, ...lugs.map(g => g.index ? g.toNonIndexed() : g)])!;
  // outer face of the wheel at +Z
  faceAll.translate(0, 0, w * 0.62);

  const barrel = new THREE.CylinderGeometry(rimR, rimR * 0.97, width * 0.92, 32, 1, true);
  barrel.rotateX(Math.PI / 2);
  const lip = new THREE.TorusGeometry(rimR - 0.004, 0.009, 6, 48);
  lip.translate(0, 0, w * 0.68);

  // brake disc with hat and a ring of cross-drill dimples
  const discR = rimR * 0.82;
  const disc = new THREE.CylinderGeometry(discR, discR, 0.026, 36); disc.rotateX(Math.PI / 2);
  const hat = new THREE.CylinderGeometry(discR * 0.45, discR * 0.45, 0.05, 20); hat.rotateX(Math.PI / 2); hat.translate(0, 0, 0.012);
  const discAll = mergeGeometries([disc.toNonIndexed(), hat.toNonIndexed()])!;
  discAll.translate(0, 0, w * 0.05);

  // caliper: a curved block hugging the disc at the rear
  const cal = new THREE.Shape();
  const c0 = -0.55, c1 = 0.55, rI = discR * 0.62, rO = discR * 1.06;
  cal.absarc(0, 0, rO, c0, c1, false);
  cal.absarc(0, 0, rI, c1, c0, true);
  const caliper = new THREE.ExtrudeGeometry(cal, { depth: 0.085, bevelEnabled: true, bevelThickness: 0.01, bevelSize: 0.01, bevelSegments: 2, curveSegments: 10 });
  caliper.translate(0, 0, w * 0.05 - 0.03);
  caliper.rotateZ(Math.PI * 0.78);

  return { tire, face: faceAll, barrel, lip, disc: discAll, caliper };
}
