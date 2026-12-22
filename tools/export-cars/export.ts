/**
 * Exports every car model as a binary glTF (.glb) for the Unity project.
 * Run with `npm run export-cars` (Vite + headless Chromium, writes unity/Assets/Slipline/Resources/Slipline/Cars).
 *
 * The web model is built in its own frame (x forward, y up, z right). glTF faces +Z with +Y up, so the
 * car is wrapped in a group turned -90° about Y. Unity's glTF importer then gives z forward, x right.
 * Node names (Body, WheelFL/FR/RL/RR, Spin) and material names (Paint, Rim, TailLight...) are what the
 * Unity CarVisual script looks up.
 */
import * as THREE from 'three';
import { GLTFExporter } from 'three/examples/jsm/exporters/GLTFExporter.js';
import { CARS } from '../../src/cars/cars';
import { CarModel } from '../../src/render/car/CarModel';

async function exportCar(i: number): Promise<{ id: string; b64: string; tris: number }> {
  const spec = CARS[i];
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
  for (let i = 0; i < CARS.length; i++) out.push(await exportCar(i));
  return out;
};
/** Per-car data the Unity catalogue needs (names, paints, the car-dependent physics values). */
(window as any).carCatalog = () => CARS.map(c => ({
  id: c.id, name: c.name, category: c.category, tagline: c.tagline, unlockScore: c.unlockScore,
  drivetrain: c.drivetrain, wheelR: c.design.wheelR, length: c.design.length, width: c.design.width,
  height: c.design.height, caliper: c.design.caliper,
  paints: c.paints,
  phys: {
    mass: c.mass, inertia: c.inertia, cgToFront: c.cgToFront, cgToRear: c.cgToRear, cgHeight: c.cgHeight,
    engineForce: c.engineForce, topSpeed: c.topSpeed, brakeForce: c.brakeForce, handbrakeForce: c.handbrakeForce,
    dragCoef: c.dragCoef, rollResist: c.rollResist, frontDrive: c.frontDrive, grip: c.grip,
    rearGripBias: c.rearGripBias, slideRatioRear: c.slideRatioRear, powerOversteer: c.powerOversteer,
    maxSteer: c.maxSteer, rackSpeed: c.rackSpeed, counterAssist: c.counterAssist, maxDriftAngle: c.maxDriftAngle,
  },
}));
(window as any).exportReady = true;
