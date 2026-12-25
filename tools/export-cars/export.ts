/**
 * Exports the garage of the Unity game: its catalogue (names, paints, handling) and, for cars from the web game,
 * their models as binary glTF (.glb). Run with `npm run export-cars` (Vite + headless Chromium).
 *
 * The garage holds the hand-made car only (its model comes from tools/build-car). To bring a car of the web
 * game back, add it to GARAGE, e.g. `...CARS.filter(c => c.id === 'kaze-s')`.
 *
 * The web model is built in its own frame (x forward, y up, z right). glTF faces +Z with +Y up, so the
 * car is wrapped in a group turned -90° about Y. Unity's glTF importer then gives z forward, x right.
 * Node names (Body, WheelFL/FR/RL/RR, Spin) and material names (Paint, Rim, TailLight...) are what the
 * Unity CarVisual script looks up.
 */
import * as THREE from 'three';
import { GLTFExporter } from 'three/examples/jsm/exporters/GLTFExporter.js';
import { CARS, HANDMADE, type CarSpec } from '../../src/cars/cars';
import { CarModel } from '../../src/render/car/CarModel';

const GARAGE: CarSpec[] = [...HANDMADE];

async function exportCar(spec: CarSpec): Promise<{ id: string; b64: string; tris: number }> {
  const model = new CarModel(spec, { paint: 0, rim: 0, finish: 0 });
  const wrap = new THREE.Group();
  wrap.name = spec.id;
  wrap.rotation.y = -Math.PI / 2;
  wrap.add(model.root);
  wrap.updateMatrixWorld(true);
  let tris = 0;
  wrap.traverse(o => {
    const m = o as THREE.Mesh;
    if (m.isMesh) { const g = m.geometry; tris += (g.index ? g.index.count : g.attributes.position.count) / 3; }
  });
  const exporter = new GLTFExporter();
  const buf = (await exporter.parseAsync(wrap, { binary: true, onlyVisible: true, maxTextureSize: 1024 })) as ArrayBuffer;
  const bytes = new Uint8Array(buf);
  let s = '';
  for (let k = 0; k < bytes.length; k += 0x8000) s += String.fromCharCode(...bytes.subarray(k, k + 0x8000));
  model.dispose();
  return { id: spec.id, b64: btoa(s), tris: Math.round(tris) };
}

(window as any).exportCars = async () => {
  const out = [];
  for (const c of GARAGE) if (CARS.includes(c)) out.push(await exportCar(c));
  return out;
};
/** Per-car data the Unity catalogue needs (names, paints, the car-dependent physics values). The first car is the default. */
(window as any).carCatalog = () => GARAGE.map(c => ({
  id: c.id, name: c.name, category: c.category, tagline: c.tagline, unlockScore: c.unlockScore,
  drivetrain: c.drivetrain, wheelR: c.design.wheelR, length: c.design.length, width: c.design.width,
  height: c.design.height, caliper: c.design.caliper,
  // in Unity's car frame: right, up, forward from the centre of mass
  exhaust: c.design.tailpipe ? [c.design.tailpipe[0], c.design.tailpipe[1], -c.cgToRear - c.design.tailpipe[2]] : [0, 0, 0],
  paints: c.paints,
  // the data sheet Unity's VehicleParams.WithGameTune turns into the handling
  phys: {
    mass: c.mass, inertia: c.inertia, cgToFront: c.cgToFront, cgToRear: c.cgToRear,
    engineForce: c.engineForce, topSpeed: c.topSpeed, frontDrive: c.frontDrive, grip: c.grip,
    rearGripBias: c.rearGripBias, maxSteer: c.maxSteer,
  },
}));
(window as any).exportReady = true;
