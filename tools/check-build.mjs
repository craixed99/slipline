// Plays a finished Unity web build in a browser, before it may go live:
//
//   node tools/check-build.mjs <folder with index.html, or the address of a game that is online> [folder for pictures] [what to look at]
//
//   play              (default) it has to load, reach the menu, start a run and show a moving picture of the town
//   test              the flat map: somebody steers, first to the right and then to the left, and leaves through the pause menu
//   screens           garage (the car has to stand still and to follow a finger), settings, records, choice of map, countdown,
//                     pause, a crash and the results
//   menu              every scene behind the main menu
//   tour:<metre>:<n>  n places along the lap, 400 m apart, with the test driver at the wheel
//   speed             no pictures: how long the game's own code takes per frame (the rest is the graphics card's work)
//
// Any error, missing file, pink (missing shader) or empty picture makes it fail. It prints how long loading took and how
// much is drawn per frame. With CHECK_LOG_PICTURES=1 the pictures are written into the log as well (see picturesFromLog).
import { createServer } from "node:http";
import { createRequire } from "node:module";
import { existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { extname, join, resolve } from "node:path";

// node tools/check-build.mjs --from-log <log file> <folder>: takes the pictures out of a build's log again
if (process.argv[2] === "--from-log") picturesFromLog(process.argv[3], process.argv[4]);

const online = /^https?:/.test(process.argv[2]) && process.argv[2];
const root = resolve(process.argv[2]), pictures = resolve(process.argv[3] || "build-pictures");
const [what, from, count] = (process.argv[4] || "play").split(":");
const require = createRequire(import.meta.url);
let chromium;
for (const name of ["playwright-core", "playwright"]) try { ({ chromium } = require(name)); break; } catch { /* try the other one */ }

const types = { ".html": "text/html", ".js": "text/javascript", ".wasm": "application/wasm", ".png": "image/png", ".css": "text/css", ".json": "application/json", ".webmanifest": "application/json" };
const server = createServer((q, a) => {
  const f = join(root, decodeURIComponent(q.url.split("?")[0]).replace(/\/$/, "/index.html"));
  if (!f.startsWith(root) || !existsSync(f) || !statSync(f).isFile()) { a.writeHead(404).end(); return; }
  a.writeHead(200, { "content-type": types[extname(f)] || "application/octet-stream" }).end(readFileSync(f));
}).listen(0, "127.0.0.1");
await new Promise((ok) => server.once("listening", ok));

const options = { args: ["--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--autoplay-policy=no-user-gesture-required"] };
const browser = await chromium.launch(process.env.CHECK_CHANNEL ? { ...options, channel: process.env.CHECK_CHANNEL } : options);
const context = await browser.newContext({ viewport: { width: 440, height: 956 }, deviceScaleFactor: 1, isMobile: true, hasTouch: true });
const page = await context.newPage(), errors = [], notes = new Set();
// a computer's screen cannot be turned, so its browser refuses to lock the orientation; the page tells nobody
const harmless = /favicon|orientation\.lock/;
page.on("pageerror", (e) => { if (!harmless.test(String(e))) errors.push(String(e).slice(0, 400)); });
page.on("console", (m) => { const t = m.text(); if (m.type() === "error" && !harmless.test(t)) errors.push(t.slice(0, 400)); else if (/exception|slipline:|shader error/i.test(t)) notes.add(t.slice(0, 300)); });
page.on("response", (r) => { if (r.status() >= 400) errors.push(`${r.status()} for ${new URL(r.url()).pathname}`); });
await page.addInitScript(() => { // what the game asks the graphics card to draw, frame by frame
  const c = { calls: 0, triangles: 0 }, frames = (window.__frames = []), P = WebGL2RenderingContext.prototype;
  window.__drawn = 0;
  const wrap = (name, count) => { const f = P[name]; P[name] = function (...a) { c.calls++; if (a[0] === 4) c.triangles += count(a) / 3; return f.apply(this, a); }; };
  wrap("drawElements", (a) => a[1]); wrap("drawArrays", (a) => a[2]); wrap("drawElementsInstanced", (a) => a[1] * a[4]); wrap("drawArraysInstanced", (a) => a[2] * a[3]); wrap("drawRangeElements", (a) => a[3]);
  const tick = (t) => { if (c.calls > 3) { frames.push([t, c.calls, c.triangles]); window.__drawn++; } c.calls = c.triangles = 0; requestAnimationFrame(tick); }; requestAnimationFrame(tick);
});

const eye = await context.newPage(); // looks at the screenshots
async function look(name) {
  await page.bringToFront();
  const jpg = await page.screenshot({ type: "jpeg", quality: 78 });
  mkdirSync(pictures, { recursive: true });
  writeFileSync(join(pictures, name + ".jpg"), jpg);
  const seen = await eye.evaluate(async (data) => {
    const im = new Image(); im.src = data; await im.decode();
    const c = document.createElement("canvas"); c.width = im.width; c.height = im.height;
    const g = c.getContext("2d"); g.drawImage(im, 0, 0);
    const d = g.getImageData(0, 0, im.width, im.height).data, n = d.length / 4, colours = new Set(), W = 6, H = 12;
    let pink = 0, sum = 0, sum2 = 0; const f = Array.from({ length: W * H }, () => [0, 0, 0, 0]);
    for (let i = 0; i < n; i++) {
      const r = d[4 * i], q = d[4 * i + 1], b = d[4 * i + 2], v = (r + q + b) / 3;
      if (r > 230 && q < 40 && b > 230) pink++;
      colours.add((r >> 4) << 8 | (q >> 4) << 4 | b >> 4); sum += v; sum2 += v * v;
      const k = f[Math.floor((Math.floor(i / im.width) * H) / im.height) * W + Math.floor(((i % im.width) * W) / im.width)];
      k[0] += r; k[1] += q; k[2] += b; k[3]++;
    }
    return { pink: pink / n, colours: colours.size, mean: sum / n, spread: Math.sqrt(sum2 / n - (sum / n) ** 2), fields: f.map((k) => [0, 1, 2].map((j) => Math.round(k[j] / k[3]))) };
  }, "data:image/jpeg;base64," + jpg.toString("base64"));
  if (seen.pink > 0.002) errors.push(`${name}: ${(seen.pink * 100).toFixed(1)} % of the picture is pink, as when a shader is missing`);
  if (seen.colours < 60 || seen.spread < 7) errors.push(`${name}: the picture is almost empty`); // the darkest screen, records without a run, has 11
  const f = await page.evaluate(() => window.__frames.splice(0).slice(-40)), mid = (k) => f.map((x) => x[k]).sort((a, b) => a - b)[f.length >> 1];
  console.log(`${name}: ${seen.colours} colours, brightness ${seen.mean.toFixed(0)}, contrast ${seen.spread.toFixed(0)}` + (f.length > 1 ? `; ${mid(1)} draw calls, ${(mid(2) / 1000).toFixed(0)}k triangles (${((f.at(-1)[0] - f[0][0]) / (f.length - 1)).toFixed(0)} ms a frame here, without a graphics card)` : ""));
  if (process.env.CHECK_LOG_PICTURES) {
    console.log(`::group::${name}.jpg`);
    for (let i = 0, t = jpg.toString("base64"); i < t.length; i += 3000) console.log(`PICTURE ${name} ${i / 3000} ${t.slice(i, i + 3000)}`);
    console.log("::endgroup::");
  }
  return seen.fields;
}
/** Two pictures of a moving scene differ somewhere. */
const moved = (a, b) => a.some((k, i) => k.some((v, j) => Math.abs(v - b[i][j]) > 1));
/** Waits until the game has drawn n more frames: without a graphics card that takes far longer than on a phone. */
const drawn = async (n, seconds = 90) => {
  const end = (await page.evaluate(() => window.__drawn)) + n;
  await page.waitForFunction((k) => window.__drawn >= k, end, { timeout: seconds * 1000, polling: 100 }).catch(() => { throw new Error(`fewer than ${n} frames in ${seconds} s`); });
};
const tap = async (x, y, frames) => { await page.touchscreen.tap(x, y); await drawn(frames); };
/** Fingers on the screen: each goes from one place to another, in small steps with the game drawing in between. */
const swipe = async (fingers, steps = 8) => {
  const cdp = await context.newCDPSession(page), at = (k) => fingers.map(([x0, y0, x1, y1], id) => ({ id, x: x0 + ((x1 - x0) * k) / steps, y: y0 + ((y1 - y0) * k) / steps }));
  await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: at(0) }); await drawn(2);
  for (let k = 1; k <= steps; k++) { await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: at(k) }); await drawn(1); }
  await drawn(2); await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] }); await drawn(3); await cdp.detach();
};
/** The main menu's buttons, from top to bottom. */
const button = { play: 656, garage: 732, records: 801, settings: 871 };
const open = (name, frames) => tap(220, button[name], frames);
/** Play, and then the map (0 = the town, 1 = the flat one). */
const play = async (map, frames) => { await open("play", 5); await tap(220, 147 + 140 * map, frames); };
/** A thumb on the steering bar, held at one place for a while. */
const steer = async (x, frames, name) => {
  const cdp = await context.newCDPSession(page), at = (px) => [{ id: 0, x: px, y: 765 }];
  await cdp.send("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: at(220) }); await drawn(2);
  await cdp.send("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: at(x) }); await drawn(frames);
  const seen = await look(name);
  await cdp.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] }); await drawn(2); await cdp.detach();
  return seen;
};
const tell = (method, value) => page.evaluate(([m, v]) => window.game.SendMessage("Game", m, v), [method, value]);

const t0 = Date.now();
try {
  await page.goto(online || `http://127.0.0.1:${server.address().port}/`, { timeout: 60000 });
  await page.waitForFunction(() => getComputedStyle(document.querySelector("#loading")).display === "none", null, { timeout: 240000 });
  console.log(`loaded in ${((Date.now() - t0) / 1000).toFixed(1)} s`);
  await drawn(10);
  await tap(220, 450, 6); // the first touch starts the sound
  if (what === "play") {
    const menu = await look("menu"); await drawn(8);
    if (!moved(menu, await look("menu-later"))) errors.push("the menu's picture stands still");
    await play(0, 16);
    const start = await look("run"); await drawn(14);
    if (!moved(start, await look("run-later"))) errors.push("the run's picture stands still");
  } else if (what === "test") {
    await play(1, 8); const start = await look("test"); await drawn(40); // 3, 2, 1
    if (!moved(start, await steer(340, 30, "test-right"))) errors.push("the car on the flat map stands still");
    await steer(120, 40, "test-left"); await steer(222, 60, "test-later");
    await tap(40, 37, 5); await look("test-pause"); await tap(220, 593, 14); await look("test-menu");
  } else if (what === "screens") {
    await open("garage", 12); const parked = await look("garage"); await drawn(8);
    if (moved(parked, await look("garage-later"))) errors.push("the car in the garage does not stand still");
    let side = parked;
    for (const [name, ...fingers] of [["garage-side", [120, 420, 240, 420]], ["garage-back", [100, 420, 300, 420]], ["garage-above", [220, 300, 220, 480]]]) {
      await swipe(fingers); const now = await look(name);
      if (!moved(side, now)) errors.push(name + ": the finger does not turn the car");
      side = now;
    }
    await swipe([[220, 480, 220, 300]]); await swipe([[190, 380, 90, 380], [250, 380, 350, 380]]); await look("garage-near");
    await tap(346, 825, 6); await look("garage-black"); await tap(220, 894, 8);
    await look("menu-after-garage");
    await open("settings", 6); await look("settings"); await tap(65, 37, 5);
    await open("records", 6); await look("records"); await tap(65, 37, 5);
    await open("play", 5); await look("maps"); await tap(65, 37, 5); await play(0, 9); await look("countdown");
    await drawn(20); await tap(40, 37, 5); await look("pause"); await tap(220, 470, 3);
    for (let i = 0; i < 9; i++) { await drawn(8); await look("unsteered-" + i); } // nobody steers: into the first wall
  } else if (what === "menu") {
    for (let i = 0; i < 7; i++) { await tell("ShowScene", i); await drawn(12); await look("scene-" + i); await drawn(9); await look("scene-" + i + "b"); }
  } else if (what === "speed") {
    const cdp = await context.newCDPSession(page);
    await cdp.send("Profiler.enable"); await cdp.send("Profiler.setSamplingInterval", { interval: 400 });
    const measure = async (name) => {
      const first = await page.evaluate(() => window.__drawn);
      await cdp.send("Profiler.start"); await drawn(40);
      const { profile } = await cdp.send("Profiler.stop"), frames = (await page.evaluate(() => window.__drawn)) - first;
      const code = new Set(profile.nodes.filter((n) => /wasm/.test(n.callFrame.url)).map((n) => n.id));
      const ms = profile.samples.reduce((sum, id, i) => sum + (code.has(id) ? profile.timeDeltas[i] / 1000 : 0), 0);
      console.log(`${name}: the game's own code takes ${(ms / frames).toFixed(1)} ms a frame`);
    };
    await measure("menu"); await play(0, 12); await measure("run");
  } else if (what === "tour") {
    await play(0, 3);
    for (let i = 0; i < +count; i++) { const s = +from + 400 * i; await tell("Visit", s); await drawn(6); await look("metre-" + s); }
  }
} catch (e) { errors.push(String(e).slice(0, 400)); await look("stuck").catch(() => {}); }
if (notes.size) console.log("\nnotes from the game:\n  " + [...notes].slice(0, 12).join("\n  "));
console.log(errors.length ? `\nNOT FIT TO GO LIVE, ${errors.length} error(s):\n  ` + [...new Set(errors)].slice(0, 12).join("\n  ") : `\nThe build works (${what}, ${((Date.now() - t0) / 1000).toFixed(0)} s).`);
await browser.close(); server.close();
process.exit(errors.length ? 1 : 0);

function picturesFromLog(log, folder) {
  const parts = {};
  for (const m of readFileSync(log, "utf8").matchAll(/PICTURE ([\w-]+) (\d+) ([A-Za-z0-9+/=]+)/g)) (parts[m[1]] ??= [])[+m[2]] = m[3];
  mkdirSync(folder, { recursive: true });
  for (const [name, p] of Object.entries(parts)) writeFileSync(join(folder, name + ".jpg"), Buffer.from(p.join(""), "base64"));
  console.log(Object.keys(parts).join(" ") || "no pictures in this log");
  process.exit(0);
}
