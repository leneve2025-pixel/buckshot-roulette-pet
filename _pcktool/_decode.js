'use strict';
// 尝试多种数据起点解码 DXT1 纹理，输出原始 BGRA 供 PowerShell 生成 PNG
const fs = require('fs');
const f = 'out/.godot/imported/dealer hands main1_magnifying glass.png-6222d6b68ab3936030fd438ccf8d9ae3.s3tc.ctex';
const b = fs.readFileSync(f);
const W = 163, H = 169;

// 扫描常见签名
for (const sig of ['RIFF', 'DDS ', 'PNG', 'GST', 'GPK4']) {
  const i = b.indexOf(Buffer.from(sig, 'ascii'));
  if (i >= 0) console.log('sig', sig, 'at', i);
}

function decodeDXT1(data, w, h) {
  const bw = Math.ceil(w / 4), bh = Math.ceil(h / 4);
  const out = Buffer.alloc(w * h * 4);
  for (let by = 0; by < bh; by++) for (let bx = 0; bx < bw; bx++) {
    const o = (by * bw + bx) * 8;
    const c0 = data.readUInt16LE(o), c1 = data.readUInt16LE(o + 2);
    const bits = data.readUInt32LE(o + 4);
    const rgb = [c0, c1].map(c => [
      Math.round(((c >> 11) & 31) * 255 / 31),
      Math.round(((c >> 5) & 63) * 255 / 63),
      Math.round((c & 31) * 255 / 31)]);
    for (let py = 0; py < 4; py++) for (let px = 0; px < 4; px++) {
      const x = bx * 4 + px, y = by * 4 + py;
      if (x >= w || y >= h) continue;
      const idx = 3 - ((py & 3) * 4 + (px & 3) - 0); // 低位在前
      const s = (bits >> (((py & 3) * 4 + (px & 3)) * 2)) & 3;
      const i = (y * w + x) * 4;
      let r, g, bl, a = 255;
      if (s === 0) { r = rgb[0][0]; g = rgb[0][1]; bl = rgb[0][2]; }
      else if (s === 1) { r = rgb[1][0]; g = rgb[1][1]; bl = rgb[1][2]; }
      else if (s === 2 && c0 > c1) { r = (2 * rgb[0][0] + rgb[1][0]) / 3 | 0; g = (2 * rgb[0][1] + rgb[1][1]) / 3 | 0; bl = (2 * rgb[0][2] + rgb[1][2]) / 3 | 0; }
      else if (s === 3 && c0 > c1) { r = (rgb[0][0] + 2 * rgb[1][0]) / 3 | 0; g = (rgb[0][1] + 2 * rgb[1][1]) / 3 | 0; bl = (rgb[0][2] + 2 * rgb[1][2]) / 3 | 0; }
      else if (s === 2) { r = g = bl = 0; a = 0; } // DXT1A: 透明
      else { r = g = bl = 0; a = 0; }
      out[i] = bl; out[i + 1] = g; out[i + 2] = r; out[i + 3] = a;
    }
  }
  return out;
}

const tries = [12, 20, 24, 44, 48, 56, 72];
for (const start of tries) {
  const need = Math.ceil(W / 4) * Math.ceil(H / 4) * 8;
  if (start + need > b.length) { console.log('skip', start); continue; }
  const rgba = decodeDXT1(b.slice(start, start + need), W, H);
  fs.writeFileSync(`_tex_${start}.rgba`, rgba);
  console.log('decoded @', start, '->', `_tex_${start}.rgba`);
}
console.log('OK');
