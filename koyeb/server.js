'use strict';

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

const HI_HTML = "<!doctype html>\n<html lang=\"zh-CN\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>恶魔轮盘赌 · 桌宠</title>\n<style>\n  * { box-sizing: border-box; }\n  body {\n    margin: 0; min-height: 100vh; color: #f3ece3;\n    background: radial-gradient(1200px 600px at 50% -10%, #3a151b 0%, #14100f 60%, #0d0a09 100%);\n    font-family: \"Microsoft YaHei UI\", \"PingFang SC\", system-ui, sans-serif;\n  }\n  .wrap { max-width: 720px; margin: 0 auto; padding: 56px 20px 48px; }\n  header h1 { margin: 0 0 10px; font-size: 34px; letter-spacing: 2px; }\n  header h1 span { color: #e11d48; }\n  .sub { margin: 0; color: #b8a99a; font-size: 14px; }\n  .bar { display: flex; align-items: center; gap: 14px; margin-top: 22px; }\n  .btn {\n    padding: 8px 18px; border-radius: 8px; cursor: pointer; font-size: 14px;\n    color: #fff; background: #e11d48; border: 1px solid #e11d48;\n    font-family: inherit;\n  }\n  .btn:hover { background: #f03560; }\n  .state { font-size: 13px; color: #b8a99a; }\n  .card {\n    margin-top: 24px; padding: 22px 24px; border-radius: 14px;\n    background: rgba(255,255,255,.045); border: 1px solid rgba(255,255,255,.09);\n  }\n  .card h2 { margin: 0 0 14px; font-size: 18px; color: #e8d9c8; letter-spacing: 4px; }\n  .row { display: flex; justify-content: space-between; gap: 16px; padding: 10px 0; border-bottom: 1px dashed rgba(255,255,255,.09); }\n  .row:last-child { border-bottom: 0; }\n  .name { font-size: 15px; }\n  .qq { font-size: 14px; color: #e8919f; font-variant-numeric: tabular-nums; }\n  .thanks { line-height: 1.9; color: #cfc2b4; font-size: 14px; }\n  .thanks div { padding: 5px 0; }\n  .tip { color: #8a7b6d; font-size: 13px; }\n  footer { margin-top: 32px; color: #7d6f63; font-size: 12px; line-height: 1.8; }\n  code { color: #c9a98a; }\n</style>\n</head>\n<body>\n<div class=\"wrap\">\n  <header>\n    <h1>恶魔轮盘赌 <span>·</span> 桌宠</h1>\n    <p class=\"sub\">Buckshot Roulette 桌面小宠物 · 名单数据服务</p>\n  </header>\n\n  <div class=\"bar\">\n    <button class=\"btn\" id=\"update\">更新名单</button>\n    <span class=\"state\" id=\"state\">来源：互联网 · 加载中</span>\n  </div>\n\n  <section class=\"card\">\n    <h2>制 作 人 员</h2>\n    <div id=\"credits\" class=\"tip\">名单加载中…</div>\n  </section>\n\n  <section class=\"card\">\n    <h2>鸣 谢</h2>\n    <div id=\"thanks\" class=\"thanks tip\">名单加载中…</div>\n  </section>\n\n  <footer>\n    本页与桌宠都读拆分接口：<code>/api/devpepo</code> 制作人员、<code>/api/thank</code> 鸣谢、<code>/api/update</code> 版本号（桌宠发现新版本会自动经 <code>/api/updata</code> 下载 zip 解压更新）。<br>\n    在编辑器里点「上传到服务器」写入服务端 <code>credits.json</code> 后，点「更新名单」即可同步，无需重新部署。\n  </footer>\n</div>\n<script>\nvar state = document.getElementById('state');\nfunction render(d) {\n  var people = d.credits || [], thanks = d.thanks || [];\n  var c = document.getElementById('credits');\n  c.className = '';\n  c.innerHTML = people.length\n    ? people.map(function () { return '<div class=\"row\"><span class=\"name\"></span><span class=\"qq\"></span></div>'; }).join('')\n    : '<div class=\"tip\">（暂无）</div>';\n  var rows = c.querySelectorAll('.row');\n  people.forEach(function (p, i) {\n    rows[i].querySelector('.name').textContent = p.name || '';\n    rows[i].querySelector('.qq').textContent = p.qq || '';\n  });\n  var t = document.getElementById('thanks');\n  t.className = 'thanks';\n  t.innerHTML = thanks.length\n    ? thanks.map(function () { return '<div></div>'; }).join('')\n    : '<div class=\"tip\">（暂无）</div>';\n  var items = t.querySelectorAll('div');\n  thanks.forEach(function (x, i) {\n    items[i].textContent = '·  ' + (typeof x === 'string' ? x : (x.text || x.name || x.title || ''));\n  });\n}\n// 名单走拆分接口：api/devpepo 制作人员、api/thank 鸣谢\nfunction load() {\n  state.textContent = '来源：互联网 · 更新中';\n  var g = function (u) {\n    return fetch(u + '?_=' + Date.now()).then(function (r) {\n      if (!r.ok) throw new Error('HTTP ' + r.status); return r.json();\n    });\n  };\n  Promise.all([g('./api/devpepo'), g('./api/thank')])\n    .then(function (r) {\n      var d = { credits: r[0].credits || [], thanks: r[1].thanks || [] };\n      if (!d.credits.length && !d.thanks.length) throw new Error('名单为空');\n      render(d);\n      state.textContent = '来源：互联网 · 已同步';\n    })\n    .catch(function (e) {\n      state.textContent = '来源：互联网 · ' + (e && e.message ? e.message : '未连接');\n    });\n}\ndocument.getElementById('update').onclick = load;\nload();\n</script>\n</body>\n</html>\n";
const EDIT_HTML = "<!doctype html>\n<html lang=\"zh-CN\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>名单编辑器 · 恶魔轮盘赌桌宠</title>\n<style>\n  * { box-sizing: border-box; }\n  body {\n    margin: 0; min-height: 100vh; color: #f3ece3;\n    background: radial-gradient(1200px 600px at 50% -10%, #3a151b 0%, #14100f 60%, #0d0a09 100%);\n    font-family: \"Microsoft YaHei UI\", \"PingFang SC\", system-ui, sans-serif;\n  }\n  .wrap { max-width: 780px; margin: 0 auto; padding: 44px 20px 60px; }\n  h1 { margin: 0 0 8px; font-size: 28px; letter-spacing: 2px; }\n  h1 span { color: #e11d48; }\n  .sub { margin: 0; color: #b8a99a; font-size: 13px; line-height: 1.8; }\n  .bar { display: flex; flex-wrap: wrap; gap: 10px; margin: 22px 0 6px; }\n  button {\n    padding: 8px 15px; border-radius: 8px; cursor: pointer; font-size: 13px;\n    font-family: inherit; border: 1px solid rgba(255,255,255,.18);\n    background: rgba(255,255,255,.07); color: #f3ece3;\n  }\n  button:hover { background: rgba(255,255,255,.14); }\n  button.primary { background: #e11d48; border-color: #e11d48; color: #fff; }\n  button.primary:hover { background: #f03560; }\n  button.del { padding: 6px 11px; color: #e8919f; }\n  .state { font-size: 13px; color: #b8a99a; min-height: 20px; margin: 8px 0 4px; }\n  .endpoint {\n    width: 180px; padding: 7px 10px; border-radius: 8px; font-size: 13px; font-family: inherit;\n    color: #f3ece3; background: rgba(0,0,0,.25); border: 1px solid rgba(255,255,255,.14);\n  }\n  .endpoint:focus { outline: none; border-color: #e11d48; }\n  .ep-hint { font-size: 12px; color: #8a7b6d; align-self: center; }\n  .state.bad { color: #f07a8c; }\n  .card {\n    margin-top: 20px; padding: 20px 22px; border-radius: 14px;\n    background: rgba(255,255,255,.045); border: 1px solid rgba(255,255,255,.09);\n  }\n  .card h2 { margin: 0 0 6px; font-size: 17px; color: #e8d9c8; letter-spacing: 4px; }\n  .hint { font-size: 12px; color: #8a7b6d; margin: 0 0 14px; }\n  .row { display: flex; gap: 10px; align-items: center; margin-bottom: 9px; }\n  .row input {\n    flex: 1; min-width: 0; padding: 9px 11px; border-radius: 8px; font-size: 14px;\n    font-family: inherit; color: #f3ece3;\n    background: rgba(0,0,0,.25); border: 1px solid rgba(255,255,255,.14);\n  }\n  .row input:focus { outline: none; border-color: #e11d48; }\n  .row input.qq { flex: 0 0 190px; font-variant-numeric: tabular-nums; }\n  .head { display: flex; gap: 10px; font-size: 12px; color: #8a7b6d; margin-bottom: 8px; }\n  .head span:first-child { flex: 1; }\n  .head span.qq { flex: 0 0 190px; }\n  .add { margin-top: 6px; }\n  textarea {\n    width: 100%; height: 190px; resize: vertical; padding: 12px; border-radius: 8px;\n    font-family: Consolas, \"Courier New\", monospace; font-size: 12.5px; line-height: 1.6;\n    color: #cfc2b4; background: rgba(0,0,0,.3); border: 1px solid rgba(255,255,255,.14);\n  }\n  footer { margin-top: 26px; color: #7d6f63; font-size: 12px; line-height: 1.9; }\n  code { color: #c9a98a; }\n</style>\n</head>\n<body>\n<div class=\"wrap\">\n  <h1>名单编辑器 <span>·</span> 桌宠</h1>\n  <p class=\"sub\">直接添加、删除、修改制作人员（网名 + QQ）和鸣谢内容，改完导出 <code>credits.json</code> 覆盖到静态服务器同目录；桌宠点「更新名单」即同步。</p>\n\n  <div class=\"bar\">\n    <button id=\"pick\">上传本地 JSON</button>\n    <button id=\"push\" class=\"primary\">上传到服务器</button>\n    <button id=\"save\">保存回原文件</button>\n    <button id=\"download\">下载 credits.json</button>\n    <button id=\"copy\">复制 JSON</button>\n    <button id=\"reload\">重新拉取线上</button>\n  </div>\n  <div class=\"bar\">\n    <input id=\"endpoint\" class=\"endpoint\" value=\"./api/credits\" spellcheck=\"false\" title=\"上传接口路径（相对本页，不含域名）\">\n    <input id=\"token\" class=\"endpoint\" type=\"password\" placeholder=\"上传口令\" spellcheck=\"false\" title=\"服务端 UPLOAD_TOKEN 的值，不是云 API 密钥\">\n    <span class=\"ep-hint\">接口 / 口令 · Node.js 22 服务 /api/credits</span>\n  </div>\n  <div class=\"bar\">\n    <input id=\"version\" class=\"endpoint\" value=\"1.0.0\" spellcheck=\"false\" style=\"width:110px\" title=\"版本号：桌宠发现服务器版本更高会自动下载 update.zip 更新\">\n    <span class=\"ep-hint\">版本号 · 桌宠发现更高版本会经 /api/updata 自动更新</span>\n  </div>\n  <div class=\"state\" id=\"state\">准备就绪</div>\n\n  <section class=\"card\">\n    <h2>制 作 人 员</h2>\n    <p class=\"hint\">网名 + QQ 号；桌宠名单里的 QQ 点 10 下会触发彩蛋。</p>\n    <div class=\"head\"><span>网名</span><span class=\"qq\">QQ 号</span></div>\n    <div id=\"people\"></div>\n    <button class=\"add\" id=\"addPerson\">＋ 添加人员</button>\n  </section>\n\n  <section class=\"card\">\n    <h2>鸣 谢</h2>\n    <p class=\"hint\">每条一行，内容自定义。</p>\n    <div id=\"thanks\"></div>\n    <button class=\"add\" id=\"addThanks\">＋ 添加鸣谢</button>\n  </section>\n\n  <section class=\"card\">\n    <h2>JSON 预 览</h2>\n    <p class=\"hint\">自动生成，格式与桌宠 / hi.html 读取的完全一致。</p>\n    <textarea id=\"preview\" readonly spellcheck=\"false\"></textarea>\n  </section>\n\n  <footer>\n    「上传到服务器」会把当前名单 POST 到接口路径（默认 <code>./api/credits</code>，相对本页、不含域名）并带上「上传口令」；口令是服务端环境变量 <code>UPLOAD_TOKEN</code> 的值，不是腾讯云 API 密钥。服务端为 Node.js 22：<code>node server.js</code> 零依赖启动（名单写入 <code>credits.json</code> 文件），或部署 <code>node-functions/api/credits.js</code> / <code>cloud-functions/api/credits.js</code> 到 Node.js 运行时函数；都不需要 KV 绑定。<br>\n    也可以直接把本地 <code>credits.json</code> 拖进页面，或点「上传本地 JSON」载入。线上名单统一走动态接口 <code>/api/credits</code>，<code>credits.json</code> 只是本地可导入 / 下载的文件；本编辑器不写入域名，也不会改动其它文件。\n  </footer>\n</div>\n<input type=\"file\" id=\"file\" accept=\".json,application/json\" style=\"display:none\">\n<script>\nvar handle = null, stateEl = document.getElementById('state');\nvar peopleEl = document.getElementById('people'), thanksEl = document.getElementById('thanks');\nvar preview = document.getElementById('preview');\n\nfunction setState(msg, bad) { stateEl.textContent = msg; stateEl.className = 'state' + (bad ? ' bad' : ''); }\nfunction norm(v) { return v == null ? '' : String(v).trim(); }\n\nfunction normalize(d) {\n  if (!d || typeof d !== 'object') throw new Error('不是合法的 JSON 对象');\n  var out = { version: norm(d.version), credits: [], thanks: [] };\n  var cs = Array.isArray(d.credits) ? d.credits : [];\n  cs.forEach(function (p) {\n    if (typeof p === 'string') out.credits.push({ name: norm(p), qq: '' });\n    else if (p && typeof p === 'object')\n      out.credits.push({ name: norm(p.name || p.nick || p['网名/昵称']), qq: norm(p.qq || p.QQ || p['QQ号']) });\n  });\n  var ts = Array.isArray(d.thanks) ? d.thanks : (typeof d.thanks === 'string' ? [d.thanks] : []);\n  ts.forEach(function (t) {\n    var s = typeof t === 'string' ? norm(t) : (t && typeof t === 'object' ? norm(t.text || t.name || t.title || t.content) : '');\n    if (s) out.thanks.push(s);\n  });\n  return out;\n}\n\nfunction mkInput(cls, val, ph) {\n  var i = document.createElement('input');\n  i.className = cls; i.value = val; i.placeholder = ph || '';\n  i.oninput = updatePreview;\n  return i;\n}\nfunction mkDel(row) {\n  var b = document.createElement('button');\n  b.className = 'del'; b.textContent = '删除';\n  b.onclick = function () { row.remove(); updatePreview(); };\n  return b;\n}\nfunction addPerson(name, qq) {\n  var row = document.createElement('div'); row.className = 'row';\n  row.appendChild(mkInput('', name || '', '网名'));\n  row.appendChild(mkInput('qq', qq || '', 'QQ 号'));\n  row.appendChild(mkDel(row));\n  peopleEl.appendChild(row);\n}\nfunction addThanks(text) {\n  var row = document.createElement('div'); row.className = 'row';\n  row.appendChild(mkInput('', text || '', '鸣谢内容'));\n  row.appendChild(mkDel(row));\n  thanksEl.appendChild(row);\n}\nfunction collect() {\n  var d = { version: document.getElementById('version').value.trim(), credits: [], thanks: [] };\n  Array.prototype.forEach.call(peopleEl.children, function (row) {\n    var ins = row.querySelectorAll('input'), n = norm(ins[0].value), q = norm(ins[1].value);\n    if (n || q) d.credits.push({ name: n, qq: q });\n  });\n  Array.prototype.forEach.call(thanksEl.children, function (row) {\n    var t = norm(row.querySelector('input').value);\n    if (t) d.thanks.push(t);\n  });\n  return d;\n}\nfunction jsonText(d) { return JSON.stringify(d, null, 2) + '\\n'; }\nfunction updatePreview() {\n  var d = collect();\n  preview.value = jsonText(d);\n  setState('制作人员 ' + d.credits.length + ' 位 · 鸣谢 ' + d.thanks.length + ' 条 · JSON 有效');\n}\nfunction render(d) {\n  document.getElementById('version').value = d.version || '';\n  peopleEl.innerHTML = ''; thanksEl.innerHTML = '';\n  d.credits.forEach(function (p) { addPerson(p.name, p.qq); });\n  d.thanks.forEach(function (t) { addThanks(t); });\n  updatePreview();\n}\nfunction applyText(text, from) {\n  var d = normalize(JSON.parse(text));\n  render(d);\n  setState('已从' + from + '载入 · 制作人员 ' + d.credits.length + ' 位 · 鸣谢 ' + d.thanks.length + ' 条');\n}\n\ndocument.getElementById('addPerson').onclick = function () { addPerson('', ''); updatePreview(); };\ndocument.getElementById('addThanks').onclick = function () { addThanks(''); updatePreview(); };\n\ndocument.getElementById('pick').onclick = async function () {\n  try {\n    if (window.showOpenFilePicker) {\n      var hs = await window.showOpenFilePicker({\n        types: [{ description: 'JSON', accept: { 'application/json': ['.json'] } }], multiple: false\n      });\n      handle = hs[0];\n      var f = await handle.getFile();\n      applyText(await f.text(), ' ' + f.name);\n      return;\n    }\n  } catch (e) { if (e && e.name === 'AbortError') return; }\n  document.getElementById('file').click();\n};\ndocument.getElementById('file').onchange = async function (e) {\n  var f = e.target.files[0]; if (!f) return;\n  try { applyText(await f.text(), ' ' + f.name); }\n  catch (err) { setState('载入失败：' + err.message, true); }\n  e.target.value = '';\n};\ndocument.getElementById('save').onclick = async function () {\n  var text = jsonText(collect());\n  try {\n    if (!handle) throw new Error('未选择本地文件，请用「下载 credits.json」');\n    var w = await handle.createWritable();\n    await w.write(text); await w.close();\n    setState('已保存回原文件，上传到服务器后桌宠点「更新名单」即可同步');\n  } catch (e) { setState('无法直接保存：' + e.message, true); }\n};\ndocument.getElementById('download').onclick = function () {\n  var blob = new Blob([jsonText(collect())], { type: 'application/json;charset=utf-8' });\n  var a = document.createElement('a');\n  a.href = URL.createObjectURL(blob); a.download = 'credits.json';\n  document.body.appendChild(a); a.click(); a.remove();\n  setTimeout(function () { URL.revokeObjectURL(a.href); }, 1000);\n  setState('已下载 credits.json，覆盖服务器上同目录文件即可');\n};\ndocument.getElementById('copy').onclick = async function () {\n  try { await navigator.clipboard.writeText(jsonText(collect())); setState('JSON 已复制'); }\n  catch (e) { setState('复制失败：' + e.message, true); }\n};\n// 互联网名单只走动态 API；空名单也照常载入，方便往 KV 里添加第一条\nasync function fetchOnline() {\n  var r = await fetch('./api/credits?_=' + Date.now());\n  if (!r.ok) throw new Error('HTTP ' + r.status);\n  var t = await r.text();\n  JSON.parse(t);\n  return t;\n}\ndocument.getElementById('reload').onclick = async function () {\n  try { applyText(await fetchOnline(), '线上'); }\n  catch (e) { setState('拉取失败：' + e.message, true); }\n};\n\n// 拖拽上传本地 JSON 到编辑器\ndocument.addEventListener('dragover', function (e) { e.preventDefault(); });\ndocument.addEventListener('drop', async function (e) {\n  e.preventDefault();\n  var f = e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files[0];\n  if (!f) return;\n  try { applyText(await f.text(), ' ' + f.name); }\n  catch (err) { setState('载入失败：' + err.message, true); }\n});\n\n// 上传到服务器：POST 到相对路径（不含域名），由服务器上的接收接口写入 credits.json\ndocument.getElementById('push').onclick = async function () {\n  var ep = document.getElementById('endpoint').value.trim() || './api/credits';\n  var text = jsonText(collect());\n  setState('正在上传到 ' + ep + ' …');\n  try {\n    var r = await fetch(ep, {\n      method: 'POST',\n      headers: {\n        'Content-Type': 'application/json;charset=utf-8',\n        'x-upload-token': document.getElementById('token').value.trim()\n      },\n      body: text\n    });\n    if (!r.ok) throw new Error('HTTP ' + r.status);\n    setState('已上传到服务器，桌宠点「更新名单」即可同步');\n  } catch (e) {\n    setState('上传失败：' + e.message + ' · 静态服务器需提供该接收接口，否则请用「下载 credits.json」覆盖上传', true);\n  }\n};\n\n// 打开时自动读动态 API，失败则用一份默认数据起手，编辑后点「上传到服务器」写入 KV\nfetchOnline()\n  .then(function (t) { applyText(t, '线上 API'); })\n  .catch(function () {\n    render({ credits: [{ name: '小海不想写作业', qq: '3941635877' }], thanks: [] });\n    setState('未读到线上 API 名单，已用默认名单起手，编辑后点「上传到服务器」');\n  });\n</script>\n</body>\n</html>\n";

const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const DATA_DIR = path.resolve(process.env.DATA_DIR || __dirname);
const CREDITS_FILE = path.join(DATA_DIR, 'credits.json');
const UPDATE_FILE = path.join(DATA_DIR, 'update.zip');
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

// 内嵌页面：/ -> hi.html，/edit.html -> edit.html，其余 404
function serveStatic(req, res, pathname) {
  let rel;
  try { rel = decodeURIComponent(pathname); } catch (err) { return send(res, 400, 'Bad Request'); }
  if (rel === '/' || rel === '/index.html') rel = '/hi.html';
  const page = rel === '/edit.html' ? EDIT_HTML
             : rel === '/hi.html'   ? HI_HTML
             : null;
  if (!page) return send(res, 404, 'Not Found');
  const buf = Buffer.from(page, 'utf8');
  res.writeHead(200, Object.assign(cors(), {
    'content-type': 'text/html;charset=utf-8',
    'content-length': buf.length
  }));
  res.end(req.method === 'HEAD' ? undefined : buf);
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
});
