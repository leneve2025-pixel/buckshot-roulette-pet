/**
 * 桌宠名单 / 更新服务 —— Node.js 22.x，零依赖
 *
 * 启动：
 *   UPLOAD_TOKEN=你自己的口令 PORT=3000 node server.js
 *   （Windows PowerShell: $env:UPLOAD_TOKEN="xxx"; $env:PORT="3000"; node server.js）
 *
 * 环境变量：
 *   PORT         监听端口，默认 3000
 *   HOST         监听地址，默认 0.0.0.0
 *   UPLOAD_TOKEN 上传口令（POST 时放在 x-upload-token 头），不设则禁止上传
 *   SITE_DIR     静态页目录，默认 server.js 所在目录
 *   CREDITS_FILE 名单文件，默认 <SITE_DIR>/credits.json
 *   UPDATE_FILE  更新包，默认 <SITE_DIR>/update.zip
 *
 * 接口（桌宠约定，均不含域名）：
 *   GET  /api/devpepo  -> {"credits":[{"name","qq"}...]}          制作人员
 *   GET  /api/thank    -> {"thanks":["..."...]}                    鸣谢
 *   GET  /api/update   -> {"version":"1.2.3"}                      版本号
 *   GET  /api/updata   -> update.zip 二进制                        下载更新包
 *   POST /api/updata   -> 带 x-upload-token，body 为 zip，保存为 update.zip
 *   GET/POST /api/credits -> 完整名单 JSON（编辑器 edit.html 专用）
 * 静态页：/ -> hi.html，/edit.html -> edit.html
 */
'use strict';

const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const SITE_DIR = path.resolve(process.env.SITE_DIR || __dirname);
const CREDITS_FILE = path.resolve(process.env.CREDITS_FILE || path.join(SITE_DIR, 'credits.json'));
const UPDATE_FILE = path.resolve(process.env.UPDATE_FILE || path.join(SITE_DIR, 'update.zip'));
const PORT = Number(process.env.PORT || 3000);
const HOST = process.env.HOST || '0.0.0.0';
const TOKEN = process.env.UPLOAD_TOKEN || '';
const MAX_JSON = 1024 * 1024;
const MAX_ZIP = 64 * 1024 * 1024;

const SEED = {
  version: '1.0.0',
  credits: [{ name: '小海不想写作业', qq: '3941635877' }],
  thanks: []
};

const MIME = {
  '.html': 'text/html;charset=utf-8',
  '.htm': 'text/html;charset=utf-8',
  '.json': 'application/json;charset=utf-8',
  '.js': 'text/javascript;charset=utf-8',
  '.css': 'text/css;charset=utf-8',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.svg': 'image/svg+xml',
  '.txt': 'text/plain;charset=utf-8'
};

function cors(extra) {
  return Object.assign({
    'access-control-allow-origin': '*',
    'access-control-allow-methods': 'GET,POST,OPTIONS',
    'access-control-allow-headers': 'content-type,x-upload-token',
    'access-control-max-age': '600',
    'cache-control': 'no-store'
  }, extra || {});
}

function send(res, status, body, headers) {
  res.writeHead(status, cors(headers));
  res.end(body);
}

function json(res, status, obj) {
  send(res, status, JSON.stringify(obj), { 'content-type': 'application/json;charset=utf-8' });
}

function readCredits() {
  try { return normalize(JSON.parse(fs.readFileSync(CREDITS_FILE, 'utf8'))); }
  catch (e) { return normalize(SEED); }
}

function normalize(d) {
  if (!d || typeof d !== 'object' || Array.isArray(d)) throw new Error('bad shape');
  return {
    version: String(d.version == null ? '' : d.version),
    credits: (Array.isArray(d.credits) ? d.credits : []).map(function (p) {
      if (p && typeof p === 'object')
        return { name: String(p.name == null ? '' : p.name), qq: String(p.qq == null ? '' : p.qq) };
      return { name: String(p), qq: '' };
    }),
    thanks: (Array.isArray(d.thanks) ? d.thanks : []).map(function (t) {
      if (t && typeof t === 'object') return String(t.text || t.name || t.title || '');
      return String(t);
    })
  };
}

// 写完整名单；编辑器没带 version 时沿用文件里的旧版本号，防止被抹掉
function writeCredits(text) {
  const old = readCredits();
  const d = normalize(JSON.parse(text));
  if (!d.version && old.version) d.version = old.version;
  const out = JSON.stringify(d, null, 2) + '\n';
  const tmp = CREDITS_FILE + '.tmp';
  fs.writeFileSync(tmp, out, 'utf8');
  fs.renameSync(tmp, CREDITS_FILE);
  return d;
}

// 二进制 body（zip 上传），带大小上限
function readRaw(req, limit) {
  return new Promise(function (resolve, reject) {
    let size = 0;
    const parts = [];
    req.on('data', function (c) {
      size += c.length;
      if (size > limit) { reject(new Error('body too large')); req.destroy(); return; }
      parts.push(c);
    });
    req.on('end', function () { resolve(Buffer.concat(parts)); });
    req.on('error', reject);
  });
}

function serveStatic(req, res, pathname) {
  let rel;
  try { rel = decodeURIComponent(pathname); } catch (e) { return send(res, 400, 'Bad Request'); }
  if (rel === '/' || rel === '/index.html') rel = '/hi.html';
  rel = rel.replace(/^\/+/, '');
  const full = path.resolve(SITE_DIR, rel);
  if (full !== SITE_DIR && !full.startsWith(SITE_DIR + path.sep)) return send(res, 403, 'Forbidden');
  // 服务脚本 / 数据 / 更新包不通过静态路径提供
  if (/(^|\/)(server\.js|package\.json|credits\.json|update\.zip)(\/|$)/.test(rel))
    return send(res, 404, 'Not Found');
  let st;
  try { st = fs.statSync(full); } catch (e) { return send(res, 404, 'Not Found'); }
  if (st.isDirectory()) return serveStatic(req, res, path.posix.join(pathname, 'hi.html'));
  try {
    const buf = fs.readFileSync(full);
    const type = MIME[path.extname(full).toLowerCase()] || 'application/octet-stream';
    res.writeHead(200, Object.assign(cors(), { 'content-type': type, 'content-length': buf.length }));
    res.end(req.method === 'HEAD' ? undefined : buf);
  } catch (e) { send(res, 500, 'Read Error'); }
}

function checkToken(req) {
  if (!TOKEN) return 'UPLOAD_TOKEN not set on server';
  if (req.headers['x-upload-token'] !== TOKEN) return 'Forbidden';
  return null;
}

const server = http.createServer(async function (req, res) {
  let pathname;
  try { pathname = new URL(req.url, 'http://localhost').pathname; }
  catch (e) { return send(res, 400, 'Bad Request'); }

  if (pathname.indexOf('/api/') === 0) {
    const api = pathname.slice(5); // 去掉 '/api/'：devpepo / thank / update / updata / credits
    if (req.method === 'OPTIONS') return send(res, 204, '');

    if (req.method === 'GET' || req.method === 'HEAD') {
      const d = readCredits();
      if (api === 'devpepo') return json(res, 200, { credits: d.credits });
      if (api === 'thank') return json(res, 200, { thanks: d.thanks });
      if (api === 'update') return json(res, 200, { version: d.version || '1.0.0' });
      if (api === 'updata') {
        try {
          const buf = fs.readFileSync(UPDATE_FILE);
          res.writeHead(200, Object.assign(cors(), {
            'content-type': 'application/zip',
            'content-length': buf.length,
            'content-disposition': 'attachment; filename="update.zip"'
          }));
          return res.end(req.method === 'HEAD' ? undefined : buf);
        } catch (e) { return send(res, 404, 'update.zip not found on server'); }
      }
      if (api === 'credits') {
        return send(res, 200, JSON.stringify(d), { 'content-type': 'application/json;charset=utf-8' });
      }
      return send(res, 404, 'Not Found');
    }

    if (req.method === 'POST') {
      const bad = checkToken(req);
      if (bad) return send(res, 403, bad, { 'content-type': 'text/plain;charset=utf-8' });
      if (api === 'updata') {
        let buf;
        try { buf = await readRaw(req, MAX_ZIP); } catch (e) { return send(res, 400, 'Bad Request'); }
        if (!buf.length || buf[0] !== 0x50 || buf[1] !== 0x4B)
          return send(res, 400, 'Not a zip file');
        const tmp = UPDATE_FILE + '.tmp';
        fs.writeFileSync(tmp, buf);
        fs.renameSync(tmp, UPDATE_FILE);
        return send(res, 200, 'OK ' + buf.length + ' bytes', { 'content-type': 'text/plain;charset=utf-8' });
      }
      if (api === 'credits') {
        let text;
        try { text = (await readRaw(req, MAX_JSON)).toString('utf8'); }
        catch (e) { return send(res, 400, 'Bad Request'); }
        try { writeCredits(text); }
        catch (e) { return json(res, 400, { error: 'Invalid JSON: ' + e.message }); }
        return send(res, 200, 'OK', { 'content-type': 'text/plain;charset=utf-8' });
      }
      return send(res, 405, 'Method Not Allowed');
    }
    return send(res, 405, 'Method Not Allowed');
  }

  if (req.method === 'GET' || req.method === 'HEAD') return serveStatic(req, res, pathname);
  return send(res, 405, 'Method Not Allowed');
});

server.listen(PORT, HOST, function () {
  console.log('[server] node ' + process.version + ' listening on http://' + HOST + ':' + PORT);
  console.log('[server] API  /api/devpepo  /api/thank  /api/update  /api/updata  /api/credits');
  console.log('[server] data ' + CREDITS_FILE);
  console.log('[server] zip  ' + UPDATE_FILE);
  console.log('[server] token ' + (TOKEN ? 'enabled' : 'DISABLED (set UPLOAD_TOKEN)'));
  console.log('[server] pages ' + SITE_DIR);
});
