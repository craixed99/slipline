import * as THREE from 'three';
import { DecalGeometry } from 'three/examples/jsm/geometries/DecalGeometry.js';
import { CarSpec, RIMS, RIM_FINISHES, type CarDesign } from '../../cars/cars';
import { buildBody, MAT, type BodyGeom } from './BodyBuilder';
import { buildWheelParts, type WheelParts } from './WheelBuilder';
import { headlightTexture, taillightTexture, fasciaTexture, diffuserTexture, plateTexture, panelTexture } from './CarTextures';

/**
 * A complete, PBR-shaded car assembled from the parametric body, decals,
 * aero parts and wheels. Purely visual: it reads the physics pose each
 * frame (position, heading, real steering angle, wheel speed, accelerations)
 * so it can never affect the driving model.
 */

export interface CarLook { paint: number; rim: number; finish: number; }

export interface CarPose {
  x: number; y: number; theta: number; steer: number; vLong: number;
  ax: number; ay: number; braking: boolean; rough: number;
}

const wheelCache = new Map<string, WheelParts>();
function wheelParts(d: CarDesign, rim: number): WheelParts {
  const key = `${d.wheelR}|${d.rimR}|${d.tireW}|${rim}`;
  let p = wheelCache.get(key);
  if (!p) { p = buildWheelParts(d.wheelR, d.rimR, d.tireW, RIMS[rim]); wheelCache.set(key, p); }
  return p;
}

export class CarModel {
  readonly root = new THREE.Group();
  readonly body = new THREE.Group();
  readonly spec: CarSpec;
  readonly geom: BodyGeom;
  /** rear wheel contact points in the physics frame (x forward, y left) */
  readonly rearWheelLocal: THREE.Vector2[] = [];
  private paintMat: THREE.MeshPhysicalMaterial;
  private rimMat: THREE.MeshStandardMaterial;
  private tailMat!: THREE.MeshStandardMaterial;
  private wheelMeshes: { pivot: THREE.Group; spinner: THREE.Group; face: THREE.Mesh; tire: THREE.Mesh; lip: THREE.Mesh; front: boolean; left: boolean }[] = [];
  private disposables: { dispose(): void }[] = [];
  private roll = 0; private rollV = 0; private pitch = 0; private pitchV = 0; private t = 0;
  private spin = 0;
  look: CarLook;

  constructor(spec: CarSpec, look: CarLook) {
    this.spec = spec;
    this.look = { ...look };
    const d = spec.design;
    const g = this.geom = buildBody(d, spec.cgToFront, spec.cgToRear);
    this.disposables.push(g.geometry);

    // ---------- materials -------------------------------------------------------
    const paint = spec.paints[look.paint % spec.paints.length];
    const panel = panelTexture(d, g.tailX, g.frontAxle, g.rearAxle, g.archR);
    this.paintMat = new THREE.MeshPhysicalMaterial({
      color: paint.color, metalness: paint.metallic, roughness: paint.roughness, map: panel,
      clearcoat: 1, clearcoatRoughness: 0.06, envMapIntensity: 1.1,
    });
    const glass = new THREE.MeshPhysicalMaterial({ color: '#0b1016', metalness: 0.2, roughness: 0.04, envMapIntensity: 1.6, clearcoat: 1 });
    const trim = new THREE.MeshStandardMaterial({ color: '#111214', roughness: 0.7, metalness: 0 });
    const gloss = new THREE.MeshStandardMaterial({ color: '#060607', roughness: 0.1, metalness: 0.3, envMapIntensity: 1.3 });
    const chrome = new THREE.MeshStandardMaterial({ color: '#d9dbe0', roughness: 0.12, metalness: 1 });
    const fin = RIM_FINISHES[look.finish % RIM_FINISHES.length];
    this.rimMat = new THREE.MeshStandardMaterial({ color: fin.color, metalness: fin.metal, roughness: fin.rough, envMapIntensity: 1.2 });
    this.disposables.push(this.paintMat, glass, trim, gloss, chrome, this.rimMat, panel);

    // names identify parts and materials in the exported glTF (tools/export-cars)
    this.paintMat.name = 'Paint'; glass.name = 'Glass'; trim.name = 'Trim'; gloss.name = 'GlossBlack';
    chrome.name = 'Chrome'; this.rimMat.name = 'Rim'; this.body.name = 'Body';
    const bodyMesh = new THREE.Mesh(g.geometry, [this.paintMat, glass, trim, gloss]);
    bodyMesh.name = 'Shell';
    bodyMesh.castShadow = true; bodyMesh.receiveShadow = false;
    this.body.add(bodyMesh);
    this.root.add(this.body);
    bodyMesh.updateMatrixWorld(true);

    this.buildDecals(bodyMesh, d, g);
    this.buildDetails(d, g, { trim, gloss, chrome });
    this.buildArches(d, g, trim);
    this.buildWheels(d, g, look);
    this.buildShadowBlob(d);
  }

  // ---------------------------------------------------------------------------
  private decal(mesh: THREE.Mesh, at: THREE.Vector3, facing: 'front' | 'back', w: number, h: number, mat: THREE.Material, flipU: boolean, depth = 0.7) {
    const ori = new THREE.Euler(0, facing === 'front' ? Math.PI / 2 : -Math.PI / 2, 0);
    const geo = new DecalGeometry(mesh, at, ori, new THREE.Vector3(w, h, depth));
    // keep only triangles that face the projector (no smearing over the hood/boot)
    const p = geo.attributes.position, n = geo.attributes.normal, uv = geo.attributes.uv;
    const sign = facing === 'front' ? 1 : -1;
    const P: number[] = [], N: number[] = [], UV: number[] = [];
    for (let i = 0; i < p.count; i += 3) {
      const nx = (n.getX(i) + n.getX(i + 1) + n.getX(i + 2)) / 3 * sign;
      if (nx < 0.12) continue;
      for (let k = 0; k < 3; k++) {
        const j = i + k;
        // nudge outward to sit just above the paint
        P.push(p.getX(j) + n.getX(j) * 0.004, p.getY(j) + n.getY(j) * 0.004, p.getZ(j) + n.getZ(j) * 0.004);
        N.push(n.getX(j), n.getY(j), n.getZ(j));
        UV.push(flipU ? 1 - uv.getX(j) : uv.getX(j), uv.getY(j));
      }
    }
    geo.dispose();
    const out = new THREE.BufferGeometry();
    out.setAttribute('position', new THREE.Float32BufferAttribute(P, 3));
    out.setAttribute('normal', new THREE.Float32BufferAttribute(N, 3));
    out.setAttribute('uv', new THREE.Float32BufferAttribute(UV, 2));
    const m = new THREE.Mesh(out, mat);
    m.renderOrder = 2;
    this.body.add(m);
    this.disposables.push(out);
    return m;
  }

  private decalMat(map: THREE.Texture, glow: THREE.Texture | null, intensity: number, emissive = '#ffffff') {
    const m = new THREE.MeshStandardMaterial({
      map, transparent: true, depthWrite: false, metalness: 0.4, roughness: 0.18,
      emissive: glow ? emissive : '#000000', ...(glow ? { emissiveMap: glow } : {}), emissiveIntensity: intensity,
      polygonOffset: true, polygonOffsetFactor: -4, polygonOffsetUnits: -4, envMapIntensity: 1.2,
    });
    this.disposables.push(m, map); if (glow) this.disposables.push(glow);
    return m;
  }

  private buildDecals(mesh: THREE.Mesh, d: CarDesign, g: BodyGeom) {
    const W2 = d.width / 2;
    // front
    const head = headlightTexture(d.head);
    const headMat = this.decalMat(head.map, head.glow, 1.6);
    const hw = d.width * 0.27, hh = hw / head.aspect * 1.25;
    const hy = d.noseTop - 0.055 - (d.head === 'slim' ? 0.02 : 0);
    for (const s of [-1, 1]) this.decal(mesh, new THREE.Vector3(g.noseX - 0.15, hy, s * W2 * 0.64), 'front', hw, hh, headMat, s > 0);
    const fascia = this.decalMat(fasciaTexture(d.grille), null, 0);
    const fTop = d.noseTop - 0.13, fBot = d.bumperBotF + 0.02;
    this.decal(mesh, new THREE.Vector3(g.noseX - 0.2, (fTop + fBot) / 2, 0), 'front', d.width * 0.93, fTop - fBot, fascia, false, 0.9);

    // rear
    const tail = taillightTexture(d.tail);
    this.tailMat = this.decalMat(tail.map, tail.glow, 0.7, '#ff1020');
    this.tailMat.name = 'TailLight';
    const tw = d.width * (d.tail === 'bar' ? 0.3 : 0.27), th = tw / tail.aspect * 1.2;
    const ty = d.tailTop - 0.09;
    for (const s of [-1, 1]) this.decal(mesh, new THREE.Vector3(g.tailX + 0.2, ty, s * W2 * (d.tail === 'bar' ? 0.66 : 0.68)), 'back', tw, th, this.tailMat, s < 0);
    if (d.tail === 'bar') {
      const c = document.createElement('canvas'); c.width = 512; c.height = 32;
      const x = c.getContext('2d')!; x.fillStyle = '#3a050a'; x.fillRect(0, 6, 512, 20); x.fillStyle = '#ff3040'; x.fillRect(0, 13, 512, 6);
      const gl = document.createElement('canvas'); gl.width = 512; gl.height = 32;
      const y = gl.getContext('2d')!; y.fillStyle = '#000'; y.fillRect(0, 0, 512, 32); y.fillStyle = '#ff2030'; y.fillRect(0, 11, 512, 10);
      const t1 = new THREE.CanvasTexture(c), t2 = new THREE.CanvasTexture(gl); t1.colorSpace = THREE.SRGBColorSpace;
      this.decal(mesh, new THREE.Vector3(g.tailX + 0.2, ty + 0.012, 0), 'back', d.width * 0.42, 0.05, this.decalMat(t1, t2, 0.7, '#ff1020'), false);
    }
    const plate = this.decalMat(plateTexture(), null, 0);
    const py = (d.bumperBotR + ty) / 2 + 0.02;
    this.decal(mesh, new THREE.Vector3(g.tailX + 0.2, py, 0), 'back', 0.52, 0.12, plate, false);
    const diff = this.decalMat(diffuserTexture(d.exhaust === 'twin' ? 3 : 5), null, 0);
    this.decal(mesh, new THREE.Vector3(g.tailX + 0.25, d.bumperBotR + 0.08, 0), 'back', d.width * 0.82, 0.17, diff, false, 0.9);
  }

  private add(geo: THREE.BufferGeometry, mat: THREE.Material, x = 0, y = 0, z = 0, cast = true) {
    const m = new THREE.Mesh(geo, mat); m.position.set(x, y, z); m.castShadow = cast; this.body.add(m); this.disposables.push(geo); return m;
  }

  private buildDetails(d: CarDesign, g: BodyGeom, m: { trim: THREE.Material; gloss: THREE.Material; chrome: THREE.Material }) {
    const W2 = d.width / 2;
    // mirrors: aero housing on a sculpted arm rising from the door skin
    for (const s of [-1, 1]) {
      const mx = g.cowlX - 0.2;
      const zDoor = g.sideZ(mx, d.beltH - 0.03);
      const zc = s * (zDoor + 0.09);
      const house = new THREE.SphereGeometry(1, 16, 12);
      house.scale(0.085, 0.06, 0.11);
      this.add(house, this.paintMat, mx, d.beltH + 0.1, zc);
      const glassG = new THREE.CircleGeometry(1, 16); glassG.scale(0.09, 0.05, 1); glassG.rotateY(-Math.PI / 2);
      this.add(glassG, m.chrome, mx - 0.084, d.beltH + 0.1, zc, false);
      const arm = new THREE.BoxGeometry(0.1, 0.09, 0.05);
      this.add(arm, m.gloss, mx + 0.01, d.beltH + 0.04, s * (zDoor + 0.01));
    }
    // front splitter and rear lower valance
    this.add(new THREE.BoxGeometry(0.3, 0.02, d.width * 0.66), m.gloss, g.noseX - 0.2, d.bumperBotF - 0.004, 0, false);
    // side skirt blades
    for (const s of [-1, 1]) {
      const len = (g.frontAxle - g.archR) - (g.rearAxle + g.archR) - 0.1;
      this.add(new THREE.BoxGeometry(len, 0.03, 0.05), m.gloss, (g.frontAxle + g.rearAxle) / 2, d.groundClear + 0.012, s * (W2 - 0.03), false);
    }

    // exhausts
    const ex = (z: number, r: number, oval = 1) => {
      const tip = new THREE.CylinderGeometry(r, r, 0.14, 20, 1, true); tip.rotateZ(Math.PI / 2); tip.scale(1, 1 / oval, oval);
      const inner = new THREE.CircleGeometry(r * 0.86, 20); inner.rotateY(-Math.PI / 2); inner.scale(1, 1 / oval, oval);
      const tm = this.add(tip, m.chrome, g.tailX + 0.04, d.bumperBotR + 0.05, z, false);
      (tm.material as THREE.Material).side = THREE.DoubleSide;
      this.add(inner, new THREE.MeshBasicMaterial({ color: '#050505' }), g.tailX + 0.06, d.bumperBotR + 0.05, z, false);
    };
    if (d.exhaust === 'quad') for (const s of [-1, 1]) { ex(s * W2 * 0.52, 0.044); ex(s * (W2 * 0.52 - 0.12), 0.044); }
    else if (d.exhaust === 'oval') for (const s of [-1, 1]) ex(s * W2 * 0.56, 0.05, 1.9);
    else if (d.exhaust === 'twin') { ex(W2 * 0.5, 0.05); ex(W2 * 0.5 - 0.13, 0.05); }
    else for (const s of [-1, 1]) { ex(s * W2 * 0.5, 0.052); ex(s * (W2 * 0.5 - 0.14), 0.052); }

    // aero
    const tail = g.tailX;
    const deckY = (x: number) => g.yTop(x);
    if (d.spoiler === 'lip' || d.spoiler === 'duck') {
      const h = d.spoiler === 'duck' ? 0.045 : 0.025, len = d.spoiler === 'duck' ? 0.2 : 0.12;
      const shape = new THREE.Shape([new THREE.Vector2(0, 0), new THREE.Vector2(len, 0), new THREE.Vector2(0, h)]);
      const geo = new THREE.ExtrudeGeometry(shape, { depth: d.width * 0.78, bevelEnabled: false });
      geo.translate(0, 0, -d.width * 0.39);
      this.add(geo, d.spoiler === 'duck' ? m.gloss : this.paintMat, tail + 0.06, deckY(tail + 0.12) - 0.01, 0);
    } else if (d.spoiler === 'roof') {
      const geo = new THREE.BoxGeometry(0.26, 0.03, g.hw(g.roofRearX) * 1.5);
      const sp = this.add(geo, this.paintMat, g.cabinEndX + 0.08, g.yRoof(g.cabinEndX + 0.2) + 0.01, 0);
      sp.rotation.z = -0.12;
    } else {
      const gt = d.spoiler === 'gtwing';
      const chord = gt ? 0.3 : 0.26, span = d.width * (gt ? 0.9 : 0.84), up = gt ? 0.2 : 0.14;
      const foil = new THREE.Shape();
      const N = 12;
      for (let i = 0; i <= N; i++) { const t = i / N; foil.lineTo(t * chord, 0.012 + 0.028 * Math.sin(Math.PI * Math.pow(t, 0.7)) * (1 - t * 0.3)); }
      for (let i = N; i >= 0; i--) { const t = i / N; foil.lineTo(t * chord, -0.006 * Math.sin(Math.PI * t)); }
      const wing = new THREE.ExtrudeGeometry(foil, { depth: span, bevelEnabled: false, curveSegments: 4 });
      wing.translate(-chord, 0, -span / 2);
      const wx = tail + 0.34;
      const wy = deckY(wx) + up;
      const wm = this.add(wing, gt ? this.paintMat : m.gloss, wx, wy, 0);
      wm.rotation.z = 0.08;
      for (const s of [-1, 1]) {
        this.add(new THREE.BoxGeometry(0.1, up + 0.02, 0.025), m.gloss, wx - 0.12, deckY(wx) + up / 2, s * span * 0.32);
        if (gt) this.add(new THREE.BoxGeometry(chord + 0.06, 0.1, 0.012), m.gloss, wx - chord / 2, wy + 0.01, s * span / 2);
      }
    }
    // roof: shark-fin antenna, optional rails
    const fin = new THREE.Shape([new THREE.Vector2(0, 0), new THREE.Vector2(0.16, 0), new THREE.Vector2(0.02, 0.055)]);
    const finG = new THREE.ExtrudeGeometry(fin, { depth: 0.04, bevelEnabled: true, bevelSize: 0.008, bevelThickness: 0.008, bevelSegments: 2 });
    finG.translate(-0.08, 0, -0.02);
    this.add(finG, d.blackRoof ? m.gloss : this.paintMat, g.roofRearX + 0.02, g.yRoof(g.roofRearX + 0.02) - 0.004, 0, false);
    if (d.roofRails) {
      for (const s of [-1, 1]) {
        const len = g.roofFrontX - g.roofRearX - 0.1;
        const rx = (g.roofFrontX + g.roofRearX) / 2 - 0.05;
        const ry = d.beltH - 0.03 + 0.93 * (g.yRoof(rx) - d.beltH + 0.03);
        this.add(new THREE.BoxGeometry(len, 0.03, 0.035), m.gloss, rx, ry + 0.03, s * g.cabHalf(rx, 1) * 0.82);
        for (const fx of [g.roofFrontX - 0.05, g.roofRearX + 0.1]) this.add(new THREE.BoxGeometry(0.08, 0.04, 0.04), m.gloss, fx, ry + 0.01, s * g.cabHalf(rx, 1) * 0.82);
      }
    }
  }

  private buildArches(d: CarDesign, g: BodyGeom, trim: THREE.Material) {
    const liner = new THREE.CylinderGeometry(g.archR, g.archR, 0.5, 20, 1, true, Math.PI - 2.2, 4.4);
    liner.rotateX(Math.PI / 2);
    const linerMat = new THREE.MeshStandardMaterial({ color: '#08090a', roughness: 0.9, side: THREE.BackSide });
    this.disposables.push(liner, linerMat);
    const lip = new THREE.TorusGeometry(g.archR + 0.004, 0.02, 6, 28, Math.PI + 0.75);
    lip.rotateZ(-0.375);
    this.disposables.push(lip);
    for (const ax of [g.frontAxle, g.rearAxle]) {
      for (const s of [-1, 1]) {
        const zs = g.sideZ(ax, d.wheelR + g.archR * 0.8);
        const l = new THREE.Mesh(liner, linerMat); l.position.set(ax, d.wheelR, s * (zs - 0.26)); this.body.add(l);
        const lp = new THREE.Mesh(lip, this.paintMat); lp.position.set(ax, d.wheelR, s * (zs - 0.012)); lp.castShadow = true; this.body.add(lp);
      }
    }
    void trim;
  }

  private buildWheels(d: CarDesign, g: BodyGeom, look: CarLook) {
    const parts = wheelParts(d, look.rim % RIMS.length);
    const rubber = new THREE.MeshStandardMaterial({ color: '#19191b', roughness: 0.86, metalness: 0, side: THREE.DoubleSide });
    const barrelMat = new THREE.MeshStandardMaterial({ color: '#55585e', roughness: 0.4, metalness: 0.9, side: THREE.DoubleSide });
    const lipMat = new THREE.MeshStandardMaterial({ color: '#e4e6ea', roughness: 0.1, metalness: 1 });
    const discMat = new THREE.MeshStandardMaterial({ color: '#7d8085', roughness: 0.45, metalness: 0.85 });
    const calMat = new THREE.MeshStandardMaterial({ color: d.caliper, roughness: 0.35, metalness: 0.2 });
    this.disposables.push(rubber, barrelMat, lipMat, discMat, calMat);
    for (const [ax, front] of [[g.frontAxle, true], [g.rearAxle, false]] as [number, boolean][]) {
      for (const s of [-1, 1]) {
        const left = s < 0;
        const pivot = new THREE.Group();
        pivot.position.set(ax, d.wheelR, s * g.wheelZ);
        pivot.name = `Wheel${front ? 'F' : 'R'}${left ? 'L' : 'R'}`;
        const mirror = new THREE.Group(); // turns the wheel so the rim face points outward on both sides
        if (left) mirror.rotation.y = Math.PI;
        const spinner = new THREE.Group();
        spinner.name = 'Spin';
        const tire = new THREE.Mesh(parts.tire, rubber); tire.castShadow = true;
        const face = new THREE.Mesh(parts.face, this.rimMat); face.castShadow = true;
        const barrel = new THREE.Mesh(parts.barrel, barrelMat);
        const lip = new THREE.Mesh(parts.lip, lipMat);
        const disc = new THREE.Mesh(parts.disc, discMat);
        spinner.add(tire, face, barrel, lip, disc);
        const cal = new THREE.Mesh(parts.caliper, calMat);
        if (left) cal.rotation.y = 0; // caliper sits behind the axle on both sides
        mirror.add(spinner, cal);
        pivot.add(mirror);
        this.root.add(pivot);
        this.wheelMeshes.push({ pivot, spinner, face, tire, lip, front, left });
        if (!front) this.rearWheelLocal.push(new THREE.Vector2(ax, -s * g.wheelZ));
      }
    }
  }

  private buildShadowBlob(d: CarDesign) {
    const c = document.createElement('canvas'); c.width = c.height = 64;
    const x = c.getContext('2d')!;
    const gr = x.createRadialGradient(32, 32, 6, 32, 32, 32);
    gr.addColorStop(0, 'rgba(0,0,0,0.6)'); gr.addColorStop(0.55, 'rgba(0,0,0,0.35)'); gr.addColorStop(1, 'rgba(0,0,0,0)');
    x.fillStyle = gr; x.fillRect(0, 0, 64, 64);
    const t = new THREE.CanvasTexture(c);
    const mat = new THREE.MeshBasicMaterial({ map: t, transparent: true, depthWrite: false });
    const geo = new THREE.PlaneGeometry(d.length * 1.15, d.width * 1.45);
    geo.rotateX(-Math.PI / 2);
    const blob = new THREE.Mesh(geo, mat);
    blob.name = 'ShadowBlob';
    blob.position.set((this.geom.noseX + this.geom.tailX) / 2, 0.03, 0); blob.renderOrder = 1;
    this.root.add(blob);
    this.disposables.push(t, mat, geo);
  }

  // ---------------------------------------------------------------------------
  setPaint(i: number) {
    const p = this.spec.paints[i % this.spec.paints.length];
    this.paintMat.color.set(p.color); this.paintMat.metalness = p.metallic; this.paintMat.roughness = p.roughness;
    this.look.paint = i;
  }
  setRim(rim: number, finish: number) {
    const f = RIM_FINISHES[finish % RIM_FINISHES.length];
    this.rimMat.color.set(f.color); this.rimMat.metalness = f.metal; this.rimMat.roughness = f.rough;
    if (rim !== this.look.rim) {
      const parts = wheelParts(this.spec.design, rim % RIMS.length);
      for (const w of this.wheelMeshes) w.face.geometry = parts.face;
    }
    this.look.rim = rim; this.look.finish = finish;
  }

  update(dt: number, p: CarPose) {
    this.root.position.set(p.x, 0, -p.y);
    this.root.rotation.y = p.theta;
    this.spin -= p.vLong / this.spec.design.wheelR * dt;
    for (const w of this.wheelMeshes) {
      if (w.front) w.pivot.rotation.y = p.steer;
      // mirrored wheels rotate the other way in their local frame
      w.spinner.rotation.z = w.left ? -this.spin : this.spin;
    }
    // suspension: critically-damped-ish springs for roll and pitch
    const k = 70, c = 11;
    const rollT = Math.max(-0.07, Math.min(0.07, -p.ay * 0.0055));
    const pitchT = Math.max(-0.035, Math.min(0.035, p.ax * 0.0032));
    this.rollV += ((rollT - this.roll) * k - this.rollV * c) * dt; this.roll += this.rollV * dt;
    this.pitchV += ((pitchT - this.pitch) * k - this.pitchV * c) * dt; this.pitch += this.pitchV * dt;
    this.t += dt;
    const bump = p.rough * 0.012 * (Math.sin(this.t * 31) * 0.6 + Math.sin(this.t * 17.3) * 0.4);
    // roll about the forward (x) axis, pitch about the lateral (z) axis; pivot near the ground
    this.body.rotation.set(this.roll, 0, this.pitch);
    this.body.position.y = bump + Math.abs(this.roll) * 0.25;
    this.tailMat.emissiveIntensity = p.braking ? 2.6 : 0.7;
  }

  dispose() { for (const d of this.disposables) d.dispose(); }
}
