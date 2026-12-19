'use strict';
// 从 Godot 自包含 exe 中解析内嵌 PCK，列出/导出文件
// 用法: node _pck.js <exe路径> <输出目录> [名称过滤(不区分大小写, 只列出)]
const fs = require('fs'), path = require('path');
const exe = process.argv[2], outDir = process.argv[3], filter = (process.argv[4] || '').toLowerCase();

const buf = fs.readFileSync(exe);
console.log('exe size:', buf.length);

// 找 GDPC 魔数（通常只有一个真正的 PCK 头）
const MAGIC = Buffer.from('GDPC', 'ascii');
const starts = [];
for (let i = buf.indexOf(MAGIC); i >= 0; i = buf.indexOf(MAGIC, i + 1)) starts.push(i);
console.log('GDPC candidates:', starts.join(','));

let ok = false, FBASE = 0;
for (const base of starts) {
  try {
    let p = base + 4;
    const u32 = () => { const v = buf.readUInt32LE(p); p += 4; return v; };
    const u64 = () => { const v = buf.readBigUInt64LE(p); p += 8; return v; };
    const ver = u32(), maj = u32(), min = u32(), pat = u32();
    console.log(`@${base}: pack_ver=${ver} godot=${maj}.${min}.${pat}`);
    if (ver < 1 || ver > 2) continue;
    if (ver === 2) { const flags = u32(); FBASE = Number(u64()); console.log('flags=' + flags, 'file_base=' + FBASE); }
    p += 16 * 4; // reserved
    const count = u32();
    console.log('file count:', count);
    if (count <= 0 || count > 200000) continue;

    const entries = [];
    for (let i = 0; i < count; i++) {
      const plen = u32();
      if (plen <= 0 || plen > 1024) throw new Error('bad path len @entry ' + i);
      const pth = buf.slice(p, p + plen).toString('utf8').replace(/\0+$/, '');
      p += plen;
      const off = Number(u64()), size = Number(u64());
      p += 16; // md5
      if (ver === 2) p += 4; // flags
      entries.push({ pth, off, size });
    }
    // 导出
    fs.mkdirSync(outDir, { recursive: true });
    let n = 0, listed = 0;
    for (const e of entries) {
      const hit = !filter || e.pth.toLowerCase().includes(filter);
      if (hit) { console.log('  ', e.pth, e.size + 'B'); listed++; }
      if (filter && !hit) continue;
      // 内嵌 PCK：绝对偏移 = entry.off + file_base（已验证），兜底 off+base
      const o = (FBASE && e.off + FBASE + e.size <= buf.length) ? e.off + FBASE
              : (e.off + base + e.size <= buf.length) ? e.off + base : e.off;
      const dst = path.join(outDir, e.pth.replace(/\\/g, '/').replace(/^res:\/+/i, '').replace(/:/g, '_'));
      fs.mkdirSync(path.dirname(dst), { recursive: true });
      fs.writeFileSync(dst, buf.slice(o, o + e.size));
      n++;
    }
    console.log('exported', n, 'files, matched', listed);
    fs.writeFileSync(path.join(outDir, '_index.txt'), entries.map(e => e.pth + '\t' + e.size).join('\n'));
    ok = true;
    break;
  } catch (err) {
    console.log('  parse fail @' + base + ':', err.message);
  }
}
console.log(ok ? 'DONE' : 'ALL_FAILED');
