/**
 * Car definitions: physics tuning + visual design.
 * All six are original designs evoking real-world categories (no logos,
 * names or copied trade dress). To add a car, add an entry to CARS.
 *
 * Physics is tuned per unit mass, so forces scale with the car's real
 * weight and the driving feel stays consistent; the axle positions come from
 * the model's real wheelbase so visuals and physics always line up.
 */

export interface CarSpec {
  id: string;
  name: string;
  category: string;
  tagline: string;
  unlockScore: number;
  drivetrain: 'RWD' | 'AWD';
  // body
  mass: number; inertia: number; cgToFront: number; cgToRear: number; cgHeight: number;
  // engine
  engineForce: number; topSpeed: number; brakeForce: number; handbrakeForce: number;
  dragCoef: number; rollResist: number;
  frontDrive: number;        // 0..1 share of drive force on the front axle
  // tires
  grip: number; rearGripBias: number; peakSlipFront: number; peakSlipRear: number;
  slideRatioFront: number; slideRatioRear: number; powerOversteer: number; handbrakeGrip: number;
  // steering
  maxSteer: number; steerSpeedRef: number; rackSpeed: number; steerAttack: number; steerRelease: number;
  counterAssist: number; maxCounter: number; maxDriftAngle: number; antiSpin: number; slideScrub: number;
  yawDamping: number; driftDamping: number;
  // visuals
  bodyLength: number; bodyWidth: number;
  design: CarDesign;
  paints: Paint[];
  stats: { power: number; grip: number; drift: number; weight: number }; // 0..1 for garage bars
}

export interface Paint { name: string; color: string; metallic: number; roughness: number; }

export type BodyKind = 'sedan' | 'coupe' | 'wagon' | 'fastback';
export type HeadStyle = 'angular' | 'slim' | 'jdm' | 'gt';
export type TailStyle = 'lshape' | 'bar' | 'jdm' | 'ring';
export type GrilleStyle = 'wide' | 'hex' | 'jdm' | 'gt';
export type SpoilerStyle = 'lip' | 'roof' | 'duck' | 'wing' | 'gtwing';
export type ExhaustStyle = 'quad' | 'oval' | 'twin' | 'quadround';

export interface CarDesign {
  kind: BodyKind;
  length: number; width: number; height: number;
  wheelbase: number; frontOverhang: number;
  wheelR: number; rimR: number; tireW: number;
  groundClear: number;
  noseTop: number; beltH: number; deckH: number; tailTop: number;
  bumperBotF: number; bumperBotR: number;
  cowl: number;        // distance behind front axle of windshield base
  windshield: number;  // horizontal length of windshield
  roofRear: number;    // x (from rear axle, + forward) where roof starts falling
  cabinEnd: number;    // x (from rear axle) where rear glass/cabin meets deck
  sideGlassEnd: number;// x (from rear axle) rear edge of side glass
  doors: 2 | 4;
  noseLen: number; tailLen: number; nosePow: number; tailPow: number;
  flare: number; tumble: number;
  head: HeadStyle; tail: TailStyle; grille: GrilleStyle; spoiler: SpoilerStyle; exhaust: ExhaustStyle;
  blackRoof?: boolean; roofRails?: boolean;
  defaultRim: number; caliper: string;
  /** Unity only: end of the right-hand exhaust pipes, for the flames (m: right of the middle, above ground, behind the rear axle). */
  tailpipe?: [number, number, number];
}

/** per-kg tuning baseline (from the physics harness) */
const T = {
  inertiaPerKg: 1.0, engine: 6.6, brake: 7.8, handbrake: 2.2, drag: 0.9 / 1150, roll: 12 / 1150,
  grip: 1.6, rearGripBias: 0.84, peakSlipFront: 0.16, peakSlipRear: 0.09,
  slideRatioFront: 0.8, slideRatioRear: 0.68, powerOversteer: 0.75, handbrakeGrip: 0.45,
  maxSteer: 0.55, steerSpeedRef: 22, rackSpeed: 4.5, steerAttack: 7, steerRelease: 9,
  counterAssist: 0.9, maxCounter: 0.75, maxDriftAngle: 0.85, antiSpin: 14, slideScrub: 5.5, yawDamping: 0.35, driftDamping: 2.5,
};

interface Tune {
  mass: number; topSpeed: number; power?: number; frontDrive?: number; frontWeight?: number;
  grip?: number; rearGripBias?: number; slideRatioRear?: number; powerOversteer?: number;
  maxSteer?: number; rackSpeed?: number; inertia?: number; maxDriftAngle?: number; counterAssist?: number;
}

function makeCar(meta: Pick<CarSpec, 'id' | 'name' | 'category' | 'tagline' | 'unlockScore' | 'paints' | 'stats'>, design: CarDesign, t: Tune): CarSpec {
  const wb = design.wheelbase;
  const fw = t.frontWeight ?? 0.5;
  const wbScale = (wb / 2.55) ** 2;
  const m = t.mass;
  return {
    ...meta,
    drivetrain: (t.frontDrive ?? 0) > 0 ? 'AWD' : 'RWD',
    mass: m,
    inertia: m * T.inertiaPerKg * wbScale * (t.inertia ?? 1),
    cgToFront: wb * (1 - fw), cgToRear: wb * fw,
    cgHeight: 0.5,
    engineForce: m * T.engine * (t.power ?? 1),
    topSpeed: t.topSpeed,
    brakeForce: m * T.brake, handbrakeForce: m * T.handbrake,
    dragCoef: m * T.drag, rollResist: m * T.roll,
    frontDrive: t.frontDrive ?? 0,
    grip: t.grip ?? T.grip, rearGripBias: t.rearGripBias ?? T.rearGripBias,
    peakSlipFront: T.peakSlipFront, peakSlipRear: T.peakSlipRear,
    slideRatioFront: T.slideRatioFront, slideRatioRear: t.slideRatioRear ?? T.slideRatioRear,
    powerOversteer: t.powerOversteer ?? T.powerOversteer, handbrakeGrip: T.handbrakeGrip,
    maxSteer: t.maxSteer ?? T.maxSteer, steerSpeedRef: T.steerSpeedRef, rackSpeed: t.rackSpeed ?? T.rackSpeed,
    steerAttack: T.steerAttack, steerRelease: T.steerRelease,
    counterAssist: t.counterAssist ?? T.counterAssist, maxCounter: T.maxCounter,
    maxDriftAngle: t.maxDriftAngle ?? T.maxDriftAngle, antiSpin: T.antiSpin, slideScrub: T.slideScrub,
    yawDamping: T.yawDamping, driftDamping: T.driftDamping,
    bodyLength: design.length, bodyWidth: design.width,
    design,
  };
}

const P = (name: string, color: string, metallic = 0.55, roughness = 0.3): Paint => ({ name, color, metallic, roughness });

export const CARS: CarSpec[] = [
  makeCar(
    { id: 'kestrel-s', name: 'KESTREL S', category: 'German Sports Sedan', tagline: 'Four doors, six cylinders, zero manners.',
      unlockScore: 0,
      paints: [P('Isle Green', '#1f6b5c'), P('Frozen Blue', '#2f5fa8'), P('Alpine White', '#eef0f2', 0.1, 0.25), P('Toronto Red', '#b3242a'), P('Sapphire Black', '#15171c', 0.7, 0.25), P('Sao Gold', '#c9a23a')],
      stats: { power: 0.72, grip: 0.7, drift: 0.78, weight: 0.62 } },
    { kind: 'sedan', length: 4.79, width: 1.9, height: 1.43, wheelbase: 2.857, frontOverhang: 0.86,
      wheelR: 0.345, rimR: 0.245, tireW: 0.27, groundClear: 0.13,
      noseTop: 0.73, beltH: 0.95, deckH: 1.02, tailTop: 0.98, bumperBotF: 0.2, bumperBotR: 0.27,
      cowl: 0.78, windshield: 0.8, roofRear: 0.08, cabinEnd: -0.52, sideGlassEnd: -0.14, doors: 4,
      noseLen: 0.75, tailLen: 0.55, nosePow: 4.2, tailPow: 3.6, flare: 0.025, tumble: 0.74,
      head: 'angular', tail: 'lshape', grille: 'wide', spoiler: 'lip', exhaust: 'quad', defaultRim: 0, caliper: '#1a4fd6' },
    { mass: 1730, topSpeed: 31, power: 1.0 },
  ),
  makeCar(
    { id: 'kestrel-c', name: 'KESTREL C', category: 'German Performance Coupe', tagline: 'Long hood, short temper.',
      unlockScore: 12000,
      paints: [P('Sao Yellow', '#e3b81f', 0.3), P('Portimao Blue', '#1d4fa0'), P('Brooklyn Grey', '#8d9196', 0.4, 0.35), P('Isle Green', '#1f6b5c'), P('Black Sapphire', '#15171c', 0.7, 0.25), P('Frozen Orange', '#d4561c', 0.2, 0.55)],
      stats: { power: 0.76, grip: 0.72, drift: 0.82, weight: 0.6 } },
    { kind: 'coupe', length: 4.8, width: 1.89, height: 1.39, wheelbase: 2.857, frontOverhang: 0.86,
      wheelR: 0.345, rimR: 0.255, tireW: 0.275, groundClear: 0.12,
      noseTop: 0.72, beltH: 0.94, deckH: 1.0, tailTop: 0.97, bumperBotF: 0.19, bumperBotR: 0.27,
      cowl: 0.84, windshield: 0.86, roofRear: 0.28, cabinEnd: -0.56, sideGlassEnd: -0.04, doors: 2,
      noseLen: 0.75, tailLen: 0.55, nosePow: 4.2, tailPow: 3.6, flare: 0.03, tumble: 0.72,
      head: 'angular', tail: 'lshape', grille: 'wide', spoiler: 'duck', exhaust: 'quad', blackRoof: true, defaultRim: 3, caliper: '#d8b21c' },
    { mass: 1700, topSpeed: 31.5, power: 1.03, rearGripBias: 0.82 },
  ),
  makeCar(
    { id: 'osprey-t', name: 'OSPREY TOURING', category: 'German Super Wagon', tagline: 'Family hauler. Tire destroyer.',
      unlockScore: 25000,
      paints: [P('Nardo Grey', '#8f9294', 0.05, 0.4), P('Daytona Grey', '#4a4d52', 0.6, 0.3), P('Ascari Blue', '#1c3f8f'), P('Tango Red', '#a3161c'), P('Glacier White', '#eef0f2', 0.3, 0.25), P('Mythos Black', '#121317', 0.7, 0.22)],
      stats: { power: 0.88, grip: 0.82, drift: 0.62, weight: 0.85 } },
    { kind: 'wagon', length: 4.995, width: 1.95, height: 1.46, wheelbase: 2.926, frontOverhang: 0.98,
      wheelR: 0.36, rimR: 0.28, tireW: 0.285, groundClear: 0.12,
      noseTop: 0.75, beltH: 0.97, deckH: 0.97, tailTop: 0.97, bumperBotF: 0.2, bumperBotR: 0.27,
      cowl: 0.8, windshield: 0.84, roofRear: -0.82, cabinEnd: -1.0, sideGlassEnd: -0.66, doors: 4,
      noseLen: 0.85, tailLen: 0.38, nosePow: 4.4, tailPow: 4.5, flare: 0.04, tumble: 0.76,
      head: 'slim', tail: 'bar', grille: 'hex', spoiler: 'roof', exhaust: 'oval', roofRails: true, defaultRim: 1, caliper: '#c41d24' },
    { mass: 2075, topSpeed: 32, power: 1.08, frontDrive: 0.3, frontWeight: 0.47, rearGripBias: 0.86, inertia: 1.1 },
  ),
  makeCar(
    { id: 'osprey-f', name: 'OSPREY FASTBACK', category: 'German Fastback Coupe', tagline: 'All-wheel grip, all-out angle.',
      unlockScore: 40000,
      paints: [P('Sonoma Green', '#55613f', 0.5, 0.35), P('Navarra Blue', '#20366f'), P('Misano Red', '#b01a22'), P('Kemora Grey', '#6e7277', 0.3, 0.3), P('Turbo Blue', '#2c78c8', 0.1, 0.3), P('Panther Black', '#121317', 0.7, 0.22)],
      stats: { power: 0.8, grip: 0.86, drift: 0.66, weight: 0.68 } },
    { kind: 'fastback', length: 4.72, width: 1.86, height: 1.37, wheelbase: 2.766, frontOverhang: 0.9,
      wheelR: 0.345, rimR: 0.255, tireW: 0.275, groundClear: 0.12,
      noseTop: 0.72, beltH: 0.93, deckH: 0.98, tailTop: 1.0, bumperBotF: 0.19, bumperBotR: 0.28,
      cowl: 0.82, windshield: 0.86, roofRear: 0.5, cabinEnd: -0.78, sideGlassEnd: 0.0, doors: 2,
      noseLen: 0.8, tailLen: 0.5, nosePow: 4.2, tailPow: 3.4, flare: 0.03, tumble: 0.7,
      head: 'slim', tail: 'bar', grille: 'hex', spoiler: 'duck', exhaust: 'oval', defaultRim: 2, caliper: '#c41d24' },
    { mass: 1780, topSpeed: 31.5, power: 1.02, frontDrive: 0.25, frontWeight: 0.48 },
  ),
  makeCar(
    { id: 'kaze-s', name: 'KAZE S', category: 'Japanese Drift Coupe', tagline: 'Light, eager and always sideways.',
      unlockScore: 60000,
      paints: [P('Lightning Yellow', '#e8c21c', 0.2), P('Brilliant Blue', '#2a5bd7'), P('Pearl White', '#f1efe8', 0.3, 0.2), P('Sparkling Silver', '#b9bcc2', 0.8, 0.3), P('Active Red', '#c8202a', 0.3), P('Super Black', '#101114', 0.6, 0.25)],
      stats: { power: 0.6, grip: 0.62, drift: 0.96, weight: 0.4 } },
    { kind: 'coupe', length: 4.445, width: 1.695, height: 1.285, wheelbase: 2.525, frontOverhang: 0.87,
      wheelR: 0.322, rimR: 0.23, tireW: 0.245, groundClear: 0.1,
      noseTop: 0.64, beltH: 0.86, deckH: 0.93, tailTop: 0.9, bumperBotF: 0.17, bumperBotR: 0.25,
      cowl: 0.7, windshield: 0.84, roofRear: 0.16, cabinEnd: -0.5, sideGlassEnd: -0.12, doors: 2,
      noseLen: 0.7, tailLen: 0.5, nosePow: 3.6, tailPow: 3.4, flare: 0.02, tumble: 0.74,
      head: 'jdm', tail: 'jdm', grille: 'jdm', spoiler: 'wing', exhaust: 'twin', defaultRim: 2, caliper: '#d81f2a' },
    { mass: 1250, topSpeed: 30, power: 0.95, rearGripBias: 0.8, slideRatioRear: 0.66, maxSteer: 0.6, rackSpeed: 5.2, inertia: 0.95 },
  ),
  makeCar(
    { id: 'raijin-gt', name: 'RAIJIN GT', category: 'Japanese Supercar', tagline: 'Twin-turbo thunder. AWD bite.',
      unlockScore: 90000,
      paints: [P('Bayside Blue', '#1e4fb8', 0.6, 0.25), P('Ultimate Silver', '#c4c7cc', 0.9, 0.22), P('Katsura Orange', '#d4621f'), P('Pearl White', '#f1efe8', 0.3, 0.2), P('Vibrant Red', '#b5121b'), P('Meteor Grey', '#3c3f45', 0.7, 0.28)],
      stats: { power: 0.98, grip: 0.92, drift: 0.6, weight: 0.78 } },
    { kind: 'fastback', length: 4.71, width: 1.895, height: 1.37, wheelbase: 2.78, frontOverhang: 0.92,
      wheelR: 0.355, rimR: 0.262, tireW: 0.29, groundClear: 0.11,
      noseTop: 0.73, beltH: 0.94, deckH: 1.0, tailTop: 1.04, bumperBotF: 0.18, bumperBotR: 0.27,
      cowl: 0.82, windshield: 0.86, roofRear: 0.26, cabinEnd: -0.68, sideGlassEnd: -0.02, doors: 2,
      noseLen: 0.8, tailLen: 0.42, nosePow: 4.0, tailPow: 4.2, flare: 0.04, tumble: 0.7,
      head: 'gt', tail: 'ring', grille: 'gt', spoiler: 'gtwing', exhaust: 'quadround', defaultRim: 3, caliper: '#2a2c33' },
    { mass: 1750, topSpeed: 34, power: 1.2, frontDrive: 0.35, frontWeight: 0.47, grip: 1.66, rearGripBias: 0.85, inertia: 1.05 },
  ),
];

/**
 * Cars whose Unity model is built by its own scripts (tools/build-car) instead of the parametric builder.
 * They make up the garage of the Unity game; the web game does not list them. Of `design`, only the size,
 * wheelbase, wheel radius, caliper colour and tailpipe are read.
 */
export const HANDMADE: CarSpec[] = [
  makeCar(
    { id: 'osprey-95', name: 'AUDI A4 B5', category: 'German Classic Sedan', tagline: 'Born in the nineties. Still sideways.',
      unlockScore: 0,
      paints: [P('Racing Blue', '#1b4a9c', 0.6, 0.25), P('Lagoon Green', '#2c8c82', 0.6, 0.28), P('Polished Silver', '#b9bdc3', 0.85, 0.28), P('Signal Yellow', '#e6bb1a', 0.15, 0.25), P('Laser Red', '#a8141c', 0.3, 0.25), P('Midnight Black', '#111216', 0.1, 0.08)],
      stats: { power: 0.68, grip: 0.74, drift: 0.76, weight: 0.48 } },
    { kind: 'sedan', length: 4.479, width: 1.733, height: 1.38, wheelbase: 2.617, frontOverhang: 0.92,
      wheelR: 0.317, rimR: 0.235, tireW: 0.225, groundClear: 0.12,
      noseTop: 0.72, beltH: 0.93, deckH: 1.0, tailTop: 1.0, bumperBotF: 0.2, bumperBotR: 0.27,
      cowl: 0.42, windshield: 0.7, roofRear: 0.25, cabinEnd: -0.42, sideGlassEnd: 0.0, doors: 4,
      noseLen: 0.75, tailLen: 0.5, nosePow: 4.0, tailPow: 3.8, flare: 0.01, tumble: 0.76,
      head: 'angular', tail: 'lshape', grille: 'wide', spoiler: 'lip', exhaust: 'quadround', defaultRim: 0, caliper: '#bd2320',
      tailpipe: [0.43, 0.279, 0.885] },
    // all-wheel drive with the engine ahead of the front axle: the most weight on the nose of all cars
    { mass: 1450, topSpeed: 31, power: 0.98, frontDrive: 0.3, frontWeight: 0.54 },
  ),
];

export function carById(id: string): CarSpec {
  return CARS.find(c => c.id === id) ?? CARS[0];
}

export interface RimOption { name: string; style: 'five' | 'ten' | 'mesh' | 'turbine'; }
export const RIMS: RimOption[] = [
  { name: 'Split 5', style: 'five' },
  { name: 'Y-Spoke', style: 'ten' },
  { name: 'Cross Mesh', style: 'mesh' },
  { name: 'Forged Turbine', style: 'turbine' },
];
export const RIM_FINISHES = [
  { name: 'Silver', color: '#c9ccd2', metal: 1, rough: 0.28 },
  { name: 'Gunmetal', color: '#4a4e55', metal: 1, rough: 0.35 },
  { name: 'Gloss Black', color: '#141518', metal: 0.6, rough: 0.2 },
  { name: 'Bronze', color: '#8a6a3a', metal: 1, rough: 0.3 },
  { name: 'White', color: '#e8e8e6', metal: 0.1, rough: 0.3 },
];
