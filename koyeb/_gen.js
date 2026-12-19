'use strict';
// 生成自包含单文件 server.js：内嵌 hi.html / edit.html
// 运行一次即可：node _gen.js
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
const raspi = path.join(root, 'raspi');
const hi = fs.readFileSync(path.join(raspi, 'hi.html'), 'utf8');
const edit = fs.readFileSync(path.join(raspi, 'edit.html'), 'utf8');
const tpl = fs.readFileSync(path.join(raspi, 'server.js'), 'utf8');

const PH_HI = '/*__HI_HTML__*/';
const PH_EDIT = '/*__EDIT_HTML__*/';
const PH_REST = '/*__REST__*/';

let out = `'use strict';

/* ============================================================
 * 桌宠名单 / 更新服务 —— 单文件版（Koyeb / Render / 任意 Node 18+ 平台）
 * 零依赖，页面已内嵌，整个服务就是这一个 server.js
 *
 * Koyeb 免费层（免信用卡）部署：
 *   - 仓库里放这一个文件（可加一个 package.json：{"scripts":{"start":"node server.js"}}）
 *   - Build command: npm install   （无依赖，秒过）
 *   - Run command:   node server.js
 *   - 端口自动取环境变量 PORT，平台注入什么就听什么
 *   - 环境变量 UPLOAD_TOKEN 建议设一个口令（编辑器上传用）
 *   - 注意：免费层磁盘是临时的，重新部署后 credits.json / update.zip
 *     回到内置种子，重新用编辑器和上传工具发一遍即可
 *
 * 接口（与树莓派版完全一致）：
 *   GET  /api/devpepo  -> {"credits":[...]}
 *   GET  /api/thank    -> {"thanks":[...]}
 *   GET  /api/update   -> {"version":"1.0.0"}
 *   GET  /api/updata   -> update.zip 二进制
 *   POST /api/updata   -> 带 x-upload-token 上传 zip
 *   GET/POST /api/credits -> 完整名单 JSON（edit.html 用）
 *   GET  /             -> 名单展示页 hi.html
 *   GET  /edit.html    -> 编辑页
 * ============================================================ */

const HI_HTML = ${PH_HI};
const EDIT_HTML = ${PH_EDIT};

${PH_REST}
`;

out = out.replace(PH_HI, JSON.stringify(hi));
out = out.replace(PH_EDIT, JSON.stringify(edit));

// 取 raspi/server.js 正文（去掉头部注释与 'use strict'）
let rest = tpl.slice(tpl.indexOf("'use strict';") + "'use strict';".length);
rest = rest.trim();

// 1) 删掉 SITE_DIR/CREDITS_FILE/UPDATE_FILE 常量段
rest = rest.replace(/const SITE_DIR[\s\S]*?const UPDATE_FILE[^\n]*\n/, '');
// 2) 数据文件落到 DATA_DIR（默认 __dirname，平台可用 DATA_DIR 覆盖）
rest = rest.replace(
  'const PORT = Number(process.env.PORT || 3000);',
  "const DATA_DIR = path.resolve(process.env.DATA_DIR || __dirname);\n" +
  "const CREDITS_FILE = path.join(DATA_DIR, 'credits.json');\n" +
  "const UPDATE_FILE = path.join(DATA_DIR, 'update.zip');\n" +
  'const PORT = Number(process.env.PORT || 3000);'
);
// 3) serveStatic 换成内嵌页面服务
const s = rest.indexOf('function serveStatic');
const e = rest.indexOf('function checkToken');
const embeddedStatic = [
  "// 内嵌页面：/ -> hi.html，/edit.html -> edit.html，其余 404",
  "function serveStatic(req, res, pathname) {",
  "  let rel;",
  "  try { rel = decodeURIComponent(pathname); } catch (err) { return send(res, 400, 'Bad Request'); }",
  "  if (rel === '/' || rel === '/index.html') rel = '/hi.html';",
  "  const page = rel === '/edit.html' ? EDIT_HTML",
  "             : rel === '/hi.html'   ? HI_HTML",
  "             : null;",
  "  if (!page) return send(res, 404, 'Not Found');",
  "  const buf = Buffer.from(page, 'utf8');",
  "  res.writeHead(200, Object.assign(cors(), {",
  "    'content-type': 'text/html;charset=utf-8',",
  "    'content-length': buf.length",
  "  }));",
  "  res.end(req.method === 'HEAD' ? undefined : buf);",
  "}",
  ""
].join('\n');
rest = rest.slice(0, s) + embeddedStatic + '\n' + rest.slice(e);
// 4) 启动日志去掉 pages 行
rest = rest.replace(/\s*console\.log\('\[server\] pages '[^\n]*\);/, '');

out = out.replace(PH_REST, rest);
fs.writeFileSync(path.join(__dirname, 'server.js'), out, 'utf8');
console.log('generated koyeb/server.js,', out.length, 'bytes');
