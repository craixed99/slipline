// Turns title.svg into the picture the menu loads (a PNG stored as .bytes, so no texture import settings are needed)
// and puts the drawing itself on the loading page. Run after title.py: node render.js
const { chromium } = require("playwright");
const fs = require("fs"), path = require("path");
const svg = fs.readFileSync(path.join(__dirname, "title.svg"), "utf8").trim();
const assets = path.join(__dirname, "../../unity/Assets");
const W = 732, H = 158, SCALE = 2, SPLIT = 114; // below SPLIT the letters are white

(async () => {
  const b = await chromium.launch(), p = await b.newPage({ viewport: { width: W, height: H } });
  // see-through pixels get the colour of the letters next to them: black ones would show as a dark rim
  const png = await p.evaluate(async ([svg, w, h, split]) => {
    const im = new Image(); im.src = "data:image/svg+xml;base64," + btoa(svg.replace("<svg ", `<svg width="${w}" height="${h}" `)); await im.decode();
    const c = document.createElement("canvas"); c.width = w; c.height = h;
    const x = c.getContext("2d"); x.drawImage(im, 0, 0, w, h);
    const d = x.getImageData(0, 0, w, h), a = d.data;
    for (let i = 0; i < a.length; i += 4) { const red = i / 4 / w < split; a[i] = red ? 233 : 244; a[i + 1] = red ? 82 : 240; a[i + 2] = red ? 99 : 251; }
    return [w, h, Array.from(a)];
  }, [svg, W * SCALE, H * SCALE, SPLIT * SCALE]);
  await b.close();
  const zlib = require("zlib"), [w, h, px] = png, row = w * 4, raw = Buffer.alloc((row + 1) * h);
  for (let y = 0; y < h; y++) for (let x = 0; x < row; x++) raw[y * (row + 1) + 1 + x] = px[y * row + x]; // written here: a canvas would lose the colour of see-through pixels
  const table = Array.from({ length: 256 }, (_, n) => { for (let k = 0; k < 8; k++) n = n & 1 ? 0xedb88320 ^ (n >>> 1) : n >>> 1; return n >>> 0; });
  const crc = (d) => { let c = ~0; for (const v of d) c = table[(c ^ v) & 255] ^ (c >>> 8); return ~c >>> 0; };
  const chunk = (t, d) => { const o = Buffer.alloc(12 + d.length); o.writeUInt32BE(d.length); o.write(t, 4, "latin1"); d.copy(o, 8); o.writeUInt32BE(crc(o.subarray(4, 8 + d.length)), 8 + d.length); return o; };
  const head = Buffer.alloc(13); head.writeUInt32BE(w); head.writeUInt32BE(h, 4); head.set([8, 6, 0, 0, 0], 8);
  const out = Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", head), chunk("IDAT", zlib.deflateSync(raw, { level: 9 })), chunk("IEND", Buffer.alloc(0))]);
  const dir = path.join(assets, "Slipline/Resources/Slipline/UI"); fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, "title.bytes"), out);
  const page = path.join(assets, "WebGLTemplates/Slipline/index.html"), html = fs.readFileSync(page, "utf8");
  const next = html.replace(/<div id="title">.*<\/div>/, `<div id="title">${svg}</div>`);
  if (!next.includes(svg)) throw new Error("the loading page has no place for the title");
  fs.writeFileSync(page, next);
  console.log("title", w, "x", h, out.length, "bytes");
})();
