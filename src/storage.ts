/** Local persistence (localStorage works inside the iOS WKWebView and survives app restarts). */
export interface SaveData {
  best: number;
  bestDistance: number;
  totalRuns: number;
  carId: string;
  colors: Record<string, { paint: number; rim: number; finish: number }>; // car id -> look
  settings: { sound: boolean; driftButton: boolean; shake: boolean; quality: 'high' | 'low'; debug: boolean };
  history: number[]; // last scores
}

const KEY = 'slipline.save.v1';
const defaults: SaveData = {
  best: 0, bestDistance: 0, totalRuns: 0, carId: 'kestrel-s', colors: {},
  settings: { sound: true, driftButton: true, shake: true, quality: 'high', debug: false }, history: [],
};

export function load(): SaveData {
  try {
    const raw = localStorage.getItem(KEY);
    if (!raw) return structuredClone(defaults);
    const d = JSON.parse(raw);
    return { ...structuredClone(defaults), ...d, settings: { ...defaults.settings, ...(d.settings ?? {}) } };
  } catch { return structuredClone(defaults); }
}

export function save(d: SaveData) {
  try { localStorage.setItem(KEY, JSON.stringify(d)); } catch { /* storage full or disabled */ }
}
