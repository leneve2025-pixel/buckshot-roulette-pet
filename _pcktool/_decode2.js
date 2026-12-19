'use strict';
const fs = require('fs');
const path = require('path');
const dir = __dirname;
function decodeDXT1(data, w, h) {
  const bw = Math.ceil(w / 4), bh = Math.ceil(h / 4);
  const out = Buffer.alloc(w * h * 4);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) {
    const o = (by * bw + bx) * 8;
    const c0 = data.readUInt16LE(o), c1 = data.readUInt16LE(o + 2);
    const bits = data.readUInt32LE(o + 4);
    const rgb = [c0, c1].map(c => [Math.round(((c >> 11) & 31) * 255 / 31), Math.round(((c >> 5) & 63) * 255 / 63), Math.round((c & 31) * 255 / 31)]);
    for (let py = 0; py < 4; py++) for (let px = 0; px < 4; px++) {
      const x = bx * 4 + px, y = by * 4 + py;
      if (x >= w || y >= h) continue;
      const s = (bits >> (((py & 3) * 4 + (px & 3)) * 2)) & 3;
      const i = (y * w + x) * 4;
      let r, g, bl, a = 255;
      if (s === 0) { r = rgb[0][0]; g = rgb[0][1]; bl = rgb[0][2]; }
      else if (s === 1) { r = rgb[1][0]; g = rgb[1][1]; bl = rgb[1][2]; }
      else if (s === 2 && c0 > c1) { r = (2 * rgb[0][0] + rgb[1][0]) / 3 | 0; g = (2 * rgb[0][1] + rgb[1][1]) / 3 | 0; bl = (2 * rgb[0][2] + rgb[1][2]) / 3 | 0; }
      else if (s === 3 && c0 > c1) { r = (rgb[0][0] + 2 * rgb[1][0]) / 3 | 0; g = (rgb[0][1] + 2 * rgb[1][1]) / 3 | 0; bl = (rgb[0][2] + 2 * rgb[1][2]) / 3 | 0; }
      else { a = 0; }
      out[i] = bl; out[i + 1] = g; out[i + 2] = r; out[i + 3] = a;
    }
  }
  return out;
}
const { savePng } = require('./_png.js');
const files = [
  ['shotgun main1_metal24 pump action painted.png-6e9f2a303c0b259b18a5007dab061088.s3tc.ctex', 'shotgun_metal'],
  ['mp_cigarette interaction2_plastic base zippo.png-e8c7e426f6a67d92af72a846829551c2.s3tc.ctex', 'zippo_body'],
  ['mp_cigarette interaction2_jet flame2.png-8e7e88e74d452410cb078f386fe865fe.s3tc.ctex', 'zippo_flame'],
];
for (const [f, name] of files) {
  const p = path.join(dir, 'out/.godot/imported', f);
  const b = fs.readFileSync(p);
  const w = b.readUInt16LE(8), h = b.readUInt16LE(12);
  console.log(name, 'dims', w + 'x' + h, 'len', b.length);
  savePng(path.join(dir, name + '.png'), w, h, decodeDXT1(b.slice(20), w, h));
}
console.log('decoded');
