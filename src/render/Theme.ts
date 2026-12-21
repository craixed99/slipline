import * as THREE from 'three';

/** Biomes cycle with distance; colours blend smoothly between them. */
export interface Biome {
  name: string;
  sky: string; fog: string; ground: string; groundAlt: string;
  road: string; shoulder: string; line: string;
  curbA: string; curbB: string;
  foliage: string[]; trunk: string; rock: string;
  sun: string; sunIntensity: number; ambient: string; hemiGround: string;
  treeKind: 'pine' | 'round' | 'cactus' | 'snowpine';
}

export const BIOMES: Biome[] = [
  {
    name: 'MEADOW', sky: '#9fd3e6', fog: '#bfe0de', ground: '#7fb35a', groundAlt: '#6fa34f',
    road: '#4a4f5a', shoulder: '#c9b98f', line: '#f4f1e8', curbA: '#e8453c', curbB: '#f4f1e8',
    foliage: ['#3f8f4a', '#4f9e45', '#2f7a44'], trunk: '#6b4a32', rock: '#9a9a90',
    sun: '#fff1d6', sunIntensity: 2.4, ambient: '#bcd7e8', hemiGround: '#6b8a4a', treeKind: 'pine',
  },
  {
    name: 'AUTUMN', sky: '#f2c79a', fog: '#f0cfa8', ground: '#b49a52', groundAlt: '#a88c47',
    road: '#4b4750', shoulder: '#d0b07a', line: '#fff3dd', curbA: '#e0602f', curbB: '#fff3dd',
    foliage: ['#e0782f', '#d9a12a', '#c4472d'], trunk: '#5e3d2a', rock: '#a08f7d',
    sun: '#ffd9a8', sunIntensity: 2.3, ambient: '#f0c9a0', hemiGround: '#8a6a3a', treeKind: 'round',
  },
  {
    name: 'CANYON', sky: '#f29a7a', fog: '#e9a888', ground: '#d08a5a', groundAlt: '#c27a4c',
    road: '#504650', shoulder: '#e8b088', line: '#ffe9d6', curbA: '#3a7bd5', curbB: '#ffe9d6',
    foliage: ['#5c8a4a', '#6f9a52', '#4d7a44'], trunk: '#5c8a4a', rock: '#b8694a',
    sun: '#ffc9a0', sunIntensity: 2.2, ambient: '#e8a8a0', hemiGround: '#9a5a3a', treeKind: 'cactus',
  },
  {
    name: 'ALPINE', sky: '#b8c8e8', fog: '#d8e2f0', ground: '#eef2f6', groundAlt: '#dde5ee',
    road: '#454b58', shoulder: '#c8ccd4', line: '#ffd84a', curbA: '#d93a4a', curbB: '#f8f8f8',
    foliage: ['#2f5e4e', '#3a6a58', '#28503f'], trunk: '#4a3a30', rock: '#8a909a',
    sun: '#f4f6ff', sunIntensity: 2.5, ambient: '#c8d4ec', hemiGround: '#a8b4c8', treeKind: 'snowpine',
  },
];

export const BIOME_LEN = 2400;   // metres per biome
export const BIOME_BLEND = 400;  // blend distance

/** biome index and blend factor toward next at distance s */
export function biomeAt(s: number): { a: Biome; b: Biome; t: number; idx: number } {
  const f = Math.max(0, s) / BIOME_LEN;
  const idx = Math.floor(f);
  const local = (f - idx) * BIOME_LEN;
  const t = Math.max(0, Math.min(1, (local - (BIOME_LEN - BIOME_BLEND)) / BIOME_BLEND));
  return { a: BIOMES[idx % BIOMES.length], b: BIOMES[(idx + 1) % BIOMES.length], t: t * t * (3 - 2 * t), idx };
}

const ca = new THREE.Color(), cb = new THREE.Color();
export function mixColor(out: THREE.Color, a: string, b: string, t: number): THREE.Color {
  ca.set(a); cb.set(b);
  return out.copy(ca).lerp(cb, t);
}

/** discrete biome for placing scenery (no half-cactus-half-pine trees) */
export function sceneryBiome(s: number): Biome {
  const { a, b, t } = biomeAt(s);
  return t > 0.5 ? b : a;
}
