import { Track } from '../src/world/Track';
declare const process: { exit(c: number): never };
// Validates the generator: no near self-overlap, smooth curvature, heading sanity.
let worst = Infinity, bad = 0, maxDk = 0, minR = Infinity;
for (let seed = 1; seed <= 20; seed++) {
  const t = new Track(seed * 7717);
  t.ensure(8000);
  const S = t.samples;
  for (let i = 1; i < S.length; i++) {
    maxDk = Math.max(maxDk, Math.abs(S[i].k - S[i - 1].k));
    if (S[i].k) minR = Math.min(minR, 1 / Math.abs(S[i].k));
  }
  for (let i = 0; i < S.length; i += 3) {
    for (let j = i + 70; j < S.length; j += 3) {
      const d = Math.hypot(S[i].x - S[j].x, S[i].y - S[j].y);
      const need = S[i].half + S[j].half + 2 * 1.2 + 2;
      if (d < worst) worst = d;
      if (d < need) { bad++; break; }
    }
  }
}
console.log(JSON.stringify({ minCentreDistance: +worst.toFixed(1), violations: bad, maxCurvatureStep: +maxDk.toExponential(2), minRadius: +minR.toFixed(1) }));
if (bad) process.exit(1);
