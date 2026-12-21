import * as THREE from 'three';
import type { CarDesign, HeadStyle, TailStyle, GrilleStyle } from '../../cars/cars';

/**
 * Canvas-drawn detail textures, projected onto the body as conformal decals:
 * headlight/taillight clusters (base colour + separate glow map), grilles,
 * intakes, diffuser, number plates and the panel-line map. Drawing them
 * procedurally keeps the app free of image assets and lets every car have
 * its own original light signature.
 */

export interface LightTex { map: THREE.Texture; glow: THREE.Texture; aspect: number; }

function canvas(w: number, h: number) {
  const c = document.createElement('canvas'); c.width = w; c.height = h;
  return { c, g: c.getContext('2d')! };
}
function tex(c: HTMLCanvasElement, srgb = true) {
  const t = new THREE.CanvasTexture(c);
  if (srgb) t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 4;
  return t;
}
type Pt = [number, number];
function poly(g: CanvasRenderingContext2D, pts: Pt[], w: number, h: number, round = 0) {
  g.beginPath();
  if (!round) {
    pts.forEach(([x, y], i) => (i ? g.lineTo(x * w, y * h) : g.moveTo(x * w, y * h)));
  } else {
    // rounded corners via arcTo
    const n = pts.length;
    const mid = (a: Pt, b: Pt): Pt => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
    const start = mid(pts[n - 1], pts[0]);
    g.moveTo(start[0] * w, start[1] * h);
    for (let i = 0; i < n; i++) {
      const p = pts[i], q = pts[(i + 1) % n];
      g.arcTo(p[0] * w, p[1] * h, (p[0] + q[0]) / 2 * w, (p[1] + q[1]) / 2 * h, round);
    }
  }
  g.closePath();
}

function chromeFill(g: CanvasRenderingContext2D, h: number) {
  const gr = g.createLinearGradient(0, 0, 0, h);
  gr.addColorStop(0, '#5a6068'); gr.addColorStop(0.45, '#1b1e23'); gr.addColorStop(0.55, '#2a2e35'); gr.addColorStop(1, '#0d0f12');
  return gr;
}

function projector(g: CanvasRenderingContext2D, x: number, y: number, r: number) {
  const gr = g.createRadialGradient(x - r * 0.3, y - r * 0.3, r * 0.1, x, y, r);
  gr.addColorStop(0, '#e9eef5'); gr.addColorStop(0.35, '#8a95a3'); gr.addColorStop(0.7, '#2a3038'); gr.addColorStop(1, '#5d646e');
  g.fillStyle = gr; g.beginPath(); g.arc(x, y, r, 0, Math.PI * 2); g.fill();
  g.strokeStyle = 'rgba(255,255,255,0.35)'; g.lineWidth = 2; g.stroke();
}

/** headlight for the RIGHT-hand side as seen from the front (outer edge at right) */
export function headlightTexture(style: HeadStyle): LightTex {
  const W = 512, H = 192;
  const a = canvas(W, H), b = canvas(W, H);
  const g = a.g, e = b.g;
  let shape: Pt[] = [];
  if (style === 'angular') shape = [[0.02, 0.3], [0.62, 0.12], [0.98, 0.08], [0.96, 0.55], [0.7, 0.86], [0.08, 0.9]];
  else if (style === 'slim') shape = [[0.0, 0.42], [0.55, 0.3], [0.99, 0.2], [0.97, 0.52], [0.7, 0.66], [0.42, 0.66], [0.34, 0.78], [0.03, 0.78]];
  else if (style === 'jdm') shape = [[0.02, 0.52], [0.4, 0.2], [0.98, 0.06], [0.95, 0.5], [0.6, 0.82], [0.1, 0.86]];
  else shape = [[0.02, 0.35], [0.5, 0.2], [0.98, 0.1], [0.98, 0.62], [0.55, 0.9], [0.06, 0.82]];
  // housing
  poly(g, shape, W, H, 18);
  g.fillStyle = chromeFill(g, H); g.fill();
  g.save(); g.clip();
  // inner reflector bands
  g.fillStyle = 'rgba(255,255,255,0.06)';
  for (let i = 0; i < 6; i++) g.fillRect(0, H * (0.15 + i * 0.13), W, 3);
  if (style === 'angular') {
    projector(g, W * 0.32, H * 0.55, H * 0.2);
    projector(g, W * 0.62, H * 0.47, H * 0.17);
  } else if (style === 'slim') {
    for (let i = 0; i < 7; i++) projector(g, W * (0.2 + i * 0.1), H * (0.52 - i * 0.025), H * 0.07);
  } else if (style === 'jdm') {
    projector(g, W * 0.38, H * 0.56, H * 0.19);
    projector(g, W * 0.7, H * 0.4, H * 0.16);
  } else {
    projector(g, W * 0.3, H * 0.6, H * 0.16);
    projector(g, W * 0.52, H * 0.55, H * 0.14);
    projector(g, W * 0.72, H * 0.45, H * 0.12);
  }
  g.restore();
  // rim highlight
  poly(g, shape, W, H, 18); g.strokeStyle = 'rgba(210,220,235,0.8)'; g.lineWidth = 4; g.stroke();

  // DRL signature (glow map + white on base)
  const drl = (ctx: CanvasRenderingContext2D, col: string, glow: boolean) => {
    ctx.strokeStyle = col; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
    ctx.lineWidth = glow ? 12 : 9;
    ctx.beginPath();
    if (style === 'angular') { // L-shaped hockey stick
      ctx.moveTo(W * 0.1, H * 0.3); ctx.lineTo(W * 0.85, H * 0.17); ctx.lineTo(W * 0.88, H * 0.5);
    } else if (style === 'slim') { // segmented line along the top
      ctx.lineWidth = glow ? 10 : 7;
      for (let i = 0; i < 11; i++) { const x = 0.08 + i * 0.08; ctx.moveTo(W * x, H * (0.44 - i * 0.02)); ctx.lineTo(W * (x + 0.055), H * (0.43 - i * 0.02)); }
    } else if (style === 'jdm') { // thin brow
      ctx.moveTo(W * 0.15, H * 0.5); ctx.lineTo(W * 0.45, H * 0.27); ctx.lineTo(W * 0.92, H * 0.15);
    } else { // boomerang
      ctx.moveTo(W * 0.08, H * 0.4); ctx.lineTo(W * 0.85, H * 0.2); ctx.lineTo(W * 0.9, H * 0.58); ctx.lineTo(W * 0.62, H * 0.78);
    }
    ctx.stroke();
  };
  drl(g, '#ffffff', false);
  e.fillStyle = '#000'; e.fillRect(0, 0, W, H);
  drl(e, '#ffffff', true);
  e.fillStyle = 'rgba(180,200,255,0.25)'; poly(e, shape, W, H, 18); e.fill();
  return { map: tex(a.c), glow: tex(b.c), aspect: W / H };
}

/** taillight for the RIGHT-hand side as seen from behind (outer edge at right) */
export function taillightTexture(style: TailStyle): LightTex {
  const W = 512, H = 192;
  const a = canvas(W, H), b = canvas(W, H);
  const g = a.g, e = b.g;
  e.fillStyle = '#000'; e.fillRect(0, 0, W, H);
  let shape: Pt[];
  if (style === 'lshape') shape = [[0.02, 0.2], [0.98, 0.12], [0.98, 0.92], [0.62, 0.92], [0.55, 0.55], [0.04, 0.6]];
  else if (style === 'bar') shape = [[0.0, 0.3], [0.98, 0.2], [0.96, 0.62], [0.0, 0.72]];
  else if (style === 'jdm') shape = [[0.04, 0.22], [0.9, 0.1], [0.98, 0.5], [0.9, 0.9], [0.06, 0.86]];
  else shape = [[0.02, 0.15], [0.98, 0.15], [0.98, 0.88], [0.02, 0.88]];

  poly(g, shape, W, H, 14);
  const gr = g.createLinearGradient(0, 0, 0, H);
  gr.addColorStop(0, '#6b0a12'); gr.addColorStop(0.5, '#3a050a'); gr.addColorStop(1, '#25030a');
  g.fillStyle = gr; g.fill();
  g.save(); g.clip();
  const lines = (ctx: CanvasRenderingContext2D, col: string, lw: number) => {
    ctx.strokeStyle = col; ctx.lineWidth = lw; ctx.lineCap = 'round'; ctx.lineJoin = 'round';
    ctx.beginPath();
    if (style === 'lshape') {
      for (let i = 0; i < 3; i++) { ctx.moveTo(W * 0.08, H * (0.3 + i * 0.09)); ctx.lineTo(W * (0.86 - i * 0.05), H * (0.24 + i * 0.09)); ctx.lineTo(W * (0.9 - i * 0.05), H * 0.84); }
    } else if (style === 'bar') {
      ctx.moveTo(0, H * 0.44); ctx.lineTo(W * 0.92, H * 0.36);
      for (let i = 0; i < 10; i++) { const x = W * (0.05 + i * 0.09); ctx.moveTo(x, H * 0.5); ctx.lineTo(x + W * 0.05, H * 0.5); }
    } else if (style === 'jdm') {
      ctx.moveTo(W * 0.1, H * 0.35); ctx.lineTo(W * 0.85, H * 0.25); ctx.lineTo(W * 0.9, H * 0.5);
      ctx.moveTo(W * 0.1, H * 0.72); ctx.lineTo(W * 0.85, H * 0.75);
    } else {
      ctx.moveTo(W * 0.73 + H * 0.3, H * 0.5); ctx.arc(W * 0.73, H * 0.5, H * 0.3, 0, Math.PI * 2);
      ctx.moveTo(W * 0.73 + H * 0.17, H * 0.5); ctx.arc(W * 0.73, H * 0.5, H * 0.17, 0, Math.PI * 2);
      ctx.moveTo(W * 0.06, H * 0.5); ctx.lineTo(W * 0.48, H * 0.5);
    }
    ctx.stroke();
  };
  lines(g, '#ff3b48', 7);
  if (style === 'jdm' || style === 'lshape') { // clear reverse lamp section
    g.fillStyle = 'rgba(220,225,232,0.85)';
    if (style === 'jdm') g.fillRect(W * 0.1, H * 0.48, W * 0.3, H * 0.14);
    else g.fillRect(W * 0.12, H * 0.42, W * 0.32, H * 0.1);
  }
  g.restore();
  poly(g, shape, W, H, 14); g.strokeStyle = 'rgba(30,8,10,0.9)'; g.lineWidth = 6; g.stroke();
  lines(e, '#ff2030', 12);
  e.fillStyle = 'rgba(255,20,30,0.28)'; poly(e, shape, W, H, 14); e.fill();
  return { map: tex(a.c), glow: tex(b.c), aspect: W / H };
}

function honeycomb(g: CanvasRenderingContext2D, w: number, h: number, cell: number, col: string) {
  g.strokeStyle = col; g.lineWidth = 2.5;
  const dx = cell * 1.5, dy = cell * Math.sqrt(3) / 2;
  for (let y = 0, r = 0; y < h + cell; y += dy, r++) {
    for (let x = (r % 2) * dx / 2; x < w + cell; x += dx) {
      g.beginPath();
      for (let k = 0; k < 6; k++) {
        const ang = k * Math.PI / 3;
        const px = x + Math.cos(ang) * cell * 0.5, py = y + Math.sin(ang) * cell * 0.5;
        k ? g.lineTo(px, py) : g.moveTo(px, py);
      }
      g.closePath(); g.stroke();
    }
  }
}

/** full-width front fascia: grille + lower intakes, drawn in one texture */
export function fasciaTexture(style: GrilleStyle): THREE.Texture {
  const W = 1024, H = 384;
  const { c, g } = canvas(W, H);
  const black = '#0b0c0e';
  const mesh = (pts: Pt[], round: number, frame = 'rgba(150,155,165,0.9)', cell = 22) => {
    poly(g, pts, W, H, round);
    g.fillStyle = black; g.fill();
    g.save(); g.clip(); honeycomb(g, W, H, cell, 'rgba(60,64,70,1)'); g.restore();
    poly(g, pts, W, H, round); g.strokeStyle = frame; g.lineWidth = 6; g.stroke();
  };
  if (style === 'wide') {
    // wide upper opening with vertical slats + three-section lower bumper
    poly(g, [[0.3, 0.06], [0.7, 0.06], [0.74, 0.36], [0.26, 0.36]], W, H, 20);
    g.fillStyle = black; g.fill();
    g.save(); g.clip(); g.fillStyle = '#3a3e45';
    for (let i = 0; i < 26; i++) g.fillRect(W * (0.26 + i * 0.019), 0, 5, H); g.restore();
    poly(g, [[0.3, 0.06], [0.7, 0.06], [0.74, 0.36], [0.26, 0.36]], W, H, 20); g.strokeStyle = '#1a1c20'; g.lineWidth = 10; g.stroke();
    mesh([[0.3, 0.55], [0.7, 0.55], [0.67, 0.86], [0.33, 0.86]], 16);
    mesh([[0.02, 0.5], [0.22, 0.52], [0.27, 0.9], [0.04, 0.86]], 18);
    mesh([[0.98, 0.5], [0.78, 0.52], [0.73, 0.9], [0.96, 0.86]], 18);
  } else if (style === 'hex') {
    mesh([[0.3, 0.04], [0.7, 0.04], [0.76, 0.3], [0.7, 0.86], [0.3, 0.86], [0.24, 0.3]], 26, 'rgba(40,42,48,1)', 26);
    mesh([[0.02, 0.48], [0.18, 0.44], [0.2, 0.86], [0.03, 0.82]], 20);
    mesh([[0.98, 0.48], [0.82, 0.44], [0.8, 0.86], [0.97, 0.82]], 20);
  } else if (style === 'jdm') {
    poly(g, [[0.36, 0.12], [0.64, 0.12], [0.62, 0.26], [0.38, 0.26]], W, H, 12); g.fillStyle = black; g.fill();
    mesh([[0.14, 0.42], [0.86, 0.42], [0.8, 0.9], [0.2, 0.9]], 30, 'rgba(25,26,30,1)', 20);
    mesh([[0.0, 0.55], [0.1, 0.5], [0.12, 0.82], [0.01, 0.8]], 10);
    mesh([[1.0, 0.55], [0.9, 0.5], [0.88, 0.82], [0.99, 0.8]], 10);
  } else {
    mesh([[0.2, 0.08], [0.8, 0.08], [0.84, 0.5], [0.72, 0.88], [0.28, 0.88], [0.16, 0.5]], 30, 'rgba(170,175,185,0.95)', 18);
    mesh([[0.0, 0.5], [0.12, 0.46], [0.13, 0.9], [0.01, 0.86]], 12);
    mesh([[1.0, 0.5], [0.88, 0.46], [0.87, 0.9], [0.99, 0.86]], 12);
  }
  return tex(c);
}

export function diffuserTexture(fins: number): THREE.Texture {
  const W = 512, H = 128;
  const { c, g } = canvas(W, H);
  poly(g, [[0.0, 0.05], [1, 0.05], [0.94, 0.95], [0.06, 0.95]], W, H, 10);
  g.fillStyle = '#121316'; g.fill();
  g.fillStyle = '#2d3036';
  for (let i = 0; i < fins; i++) g.fillRect(W * (0.25 + i * (0.5 / Math.max(1, fins - 1))) - 3, H * 0.1, 6, H * 0.85);
  g.fillStyle = 'rgba(255,255,255,0.08)'; g.fillRect(0, H * 0.05, W, 4);
  return tex(c);
}

export function plateTexture(): THREE.Texture {
  const { c, g } = canvas(256, 64);
  g.fillStyle = '#f4f4f0'; g.beginPath(); g.roundRect(2, 2, 252, 60, 6); g.fill();
  g.strokeStyle = '#222'; g.lineWidth = 3; g.stroke();
  g.fillStyle = '#2d4fa8'; g.fillRect(6, 6, 18, 52);
  return tex(c);
}

/**
 * Panel-line / detail map for the paint (side projection: u along the car,
 * v up). Door shut lines, handles, fuel flap, hood and boot seams.
 */
export function panelTexture(d: CarDesign, tailX: number, frontAxle: number, rearAxle: number, archR: number): THREE.Texture {
  const W = 1024, H = 512;
  const { c, g } = canvas(W, H);
  g.fillStyle = '#ffffff'; g.fillRect(0, 0, W, H);
  const U = (x: number) => (x - tailX) / d.length * W;
  const V = (y: number) => (1 - y / d.height) * H;
  const line = (x0: number, y0: number, x1: number, y1: number, w = 2.2, a = 0.6) => {
    g.strokeStyle = `rgba(0,0,0,${a})`; g.lineWidth = w; g.beginPath(); g.moveTo(U(x0), V(y0)); g.lineTo(U(x1), V(y1)); g.stroke();
  };
  const sill = d.groundClear + 0.1, belt = d.beltH - 0.015;
  const cowlX = frontAxle - d.cowl;
  const doorFront = frontAxle - archR - 0.12;
  const handle = (x: number) => {
    g.fillStyle = 'rgba(0,0,0,0.5)'; g.beginPath(); g.roundRect(U(x - 0.16), V(belt - 0.1), U(x) - U(x - 0.16), 7, 3); g.fill();
    g.fillStyle = 'rgba(255,255,255,0.5)'; g.fillRect(U(x - 0.15), V(belt - 0.1) - 2, U(x) - U(x - 0.15), 2);
  };
  // front door leading edge (curving forward over the arch)
  line(doorFront, sill, doorFront + 0.02, belt);
  if (d.doors === 4) {
    const b = cowlX - 1.0;
    line(b, sill, b, belt);
    const rd = rearAxle + archR + 0.06;
    line(rd, sill + 0.18, rd + 0.04, belt);
    g.strokeStyle = 'rgba(0,0,0,0.6)'; g.lineWidth = 2.2; g.beginPath();
    g.arc(U(rearAxle), V(d.wheelR), (U(rearAxle + archR + 0.06) - U(rearAxle)), Math.PI * 1.0, Math.PI * 1.32); g.stroke();
    handle(b - 0.08); handle(rd - 0.06);
  } else {
    const de = cowlX - 1.25;
    line(de, sill, de + 0.03, belt);
    handle(de - 0.1);
  }
  // fuel flap
  g.strokeStyle = 'rgba(0,0,0,0.45)'; g.lineWidth = 2; g.beginPath();
  g.roundRect(U(rearAxle + 0.05), V(belt - 0.07), U(rearAxle + 0.22) - U(rearAxle + 0.05), V(belt - 0.22) - V(belt - 0.07), 6); g.stroke();
  // sill shadow line
  line(rearAxle + archR + 0.05, sill + 0.02, frontAxle - archR - 0.05, sill + 0.02, 2, 0.35);
  // hood seam at the cowl and near the nose (only top band)
  line(cowlX + 0.08, belt - 0.08, cowlX + 0.08, d.height, 2.2, 0.5);
  line(frontAxle + d.frontOverhang - 0.3, d.noseTop - 0.05, frontAxle + d.frontOverhang - 0.3, d.height, 2, 0.45);
  // boot seams
  if (d.kind !== 'wagon') line(rearAxle + d.cabinEnd - 0.05, d.deckH - 0.06, rearAxle + d.cabinEnd - 0.05, d.height, 2, 0.45);
  line(tailX + 0.22, d.tailTop - 0.12, tailX + 0.22, d.height, 2, 0.45);
  // clean white pixel region (used for cabin UVs)
  g.fillStyle = '#fff'; g.fillRect(W - 8, 0, 8, 8);
  const t = tex(c);
  return t;
}
