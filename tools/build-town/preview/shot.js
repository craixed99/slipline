// node shot.js <out prefix> <scale> '<json list of views>' [width height]   Pictures of work/town.bytes; views: see view.html
const { chromium } = require("playwright"), http = require("http"), fs = require("fs"), path = require("path");
const here = __dirname, work = path.join(here, "../work"), root = path.join(here, "../../..");
const [out, scale, list, w, h] = process.argv.slice(2), views = JSON.parse(list);
const find = (u) => u === "/" ? path.join(here, "view.html") : u.startsWith("/three/") ? path.join(root, "node_modules", u) : u.startsWith("/tex/") ? path.join(work, u) : u === "/car.glb" ? path.join(root, "unity/Assets/Slipline/Resources/Slipline/Cars/osprey-95.glb") : u === "/town.bytes" && process.env.TOWN ? process.env.TOWN : path.join(work, u);
const type = { ".js": "text/javascript", ".html": "text/html", ".json": "application/json", ".png": "image/png" };
(async () => {
  const srv = http.createServer((q, a) => fs.readFile(find(decodeURIComponent(q.url.split("?")[0])), (e, d) => { a.writeHead(e ? 404 : 200, { "content-type": type[path.extname(q.url)] || (q.url === "/" ? "text/html" : "application/octet-stream") }); a.end(e ? "" : d); })).listen(0);
  const b = await chromium.launch({ args: ["--use-gl=angle", "--use-angle=swiftshader", "--enable-unsafe-swiftshader"] });
  const p = await b.newPage({ viewport: { width: +(w || 440), height: +(h || 956) }, deviceScaleFactor: +scale });
  p.on("pageerror", (e) => console.log("page error", e.message)); p.on("console", (m) => { if ((m.type() === "error" || m.type() === "warning") && !m.text().includes("GPU stall")) console.log(m.text().slice(0, 700)); });
  await p.goto(`http://localhost:${srv.address().port}/`); await p.waitForFunction(() => window.ready, null, { timeout: 100000 });
  for (let i = 0; i < views.length; i++) { console.log(i, await p.evaluate((v) => window.view(v), views[i])); await p.screenshot({ path: `${out}_${i}.png` }); }
  await b.close(); srv.close();
})();
