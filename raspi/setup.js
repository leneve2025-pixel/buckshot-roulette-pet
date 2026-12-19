#!/usr/bin/env node
/**
 * 桌宠「制作人员 / 鸣谢」名单服务 —— 树莓派一键部署（纯 JS，替代 bash 脚本）
 *
 * 用法：
 *   sudo node setup.js                 安装并启动，开机自启（默认 install）
 *   sudo UPLOAD_TOKEN=我的口令 node setup.js    指定上传口令（不给就随机生成）
 *   sudo PORT=8080 node setup.js       指定端口（默认 3000）
 *   sudo node setup.js remove          停止并卸载
 *   sudo node setup.js status          查看运行状态与口令
 * 没有 systemd 的环境（如 Windows 本机调试）：直接 node server.js
 */
'use strict';

const { execSync, spawn } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const crypto = require('node:crypto');

const SERVICE = 'credits';
const UNIT = `/etc/systemd/system/${SERVICE}.service`;
const DIR = __dirname;
const PORT = process.env.PORT || '3000';
const cmd = (process.argv[2] || 'install').toLowerCase();

function sh(c, quiet) {
  return execSync(c, { stdio: quiet ? 'ignore' : ['ignore', 'pipe', 'pipe'] })
    .toString().trim();
}
function run(c) { try { return sh(c, true) !== undefined; } catch (e) { return false; } }
function ips() {
  const out = [];
  for (const list of Object.values(os.networkInterfaces()))
    for (const it of list || [])
      if (it.family === 'IPv4' && !it.internal) out.push(it.address);
  return out;
}

// 非 root 自动用 sudo 重跑自己
if (typeof process.getuid === 'function' && process.getuid() !== 0 && os.platform() === 'linux') {
  const args = process.argv.slice(2).map(a => `'${a}'`).join(' ');
  const code = spawn('sudo', ['-E', 'node', process.argv[1], ...process.argv.slice(2)],
    { stdio: 'inherit' });
  code.on('exit', c => process.exit(c || 0));
  return;
}

if (!fs.existsSync(path.join(DIR, 'server.js'))) {
  console.error('缺少 server.js，请把部署包解压到同一目录后再运行。');
  process.exit(1);
}

// 没有 systemd（Windows / 无 init 的容器）：不硬装，给出手动运行方式
if (os.platform() !== 'linux' || !run('command -v systemctl')) {
  const ip = ips()[0] || '127.0.0.1';
  console.log('本环境没有 systemd，跳过服务安装，直接前台运行：\n');
  console.log(`  UPLOAD_TOKEN=你的口令 PORT=${PORT} node server.js\n`);
  console.log(`  接口: http://${ip}:${PORT}/api/credits`);
  console.log('  （Linux 树莓派上用 sudo node setup.js 安装为开机自启服务）');
  process.exit(0);
}

if (cmd === 'remove') {
  run(`systemctl stop ${SERVICE}`);
  run(`systemctl disable ${SERVICE}`);
  try { fs.unlinkSync(UNIT); } catch (e) {}
  sh('systemctl daemon-reload', true);
  console.log('已卸载服务。');
  process.exit(0);
}

if (cmd === 'status') {
  try { console.log(sh(`systemctl status ${SERVICE} --no-pager`)); }
  catch (e) { console.log('(服务未运行)'); }
  let token = '未知';
  try {
    token = fs.readFileSync(UNIT, 'utf8').match(/UPLOAD_TOKEN=(.*)/)?.[1] || token;
  } catch (e) {}
  console.log(`\n接口地址: http://${ips()[0] || '<树莓派IP>'}:${PORT}/api/credits`);
  console.log(`上传口令: ${token}`);
  process.exit(0);
}

if (cmd !== 'install') {
  console.log('用法: sudo node setup.js [install|remove|status]');
  process.exit(1);
}

let nodeBin = process.execPath;
let token = process.env.UPLOAD_TOKEN || crypto.randomBytes(16).toString('base64url');

const unit = `[Unit]
Description=Demon Pet Credits List Service
After=network.target

[Service]
WorkingDirectory=${DIR}
ExecStart=${nodeBin} ${DIR}/server.js
Environment=PORT=${PORT}
Environment=HOST=0.0.0.0
Environment=UPLOAD_TOKEN=${token}
Restart=on-failure
RestartSec=3

[Install]
WantedBy=multi-user.target
`;
fs.writeFileSync(UNIT, unit);
sh('systemctl daemon-reload', true);
run(`systemctl enable ${SERVICE}`);
run(`systemctl restart ${SERVICE}`);

// 防火墙放行（有 ufw 且启用时）
try {
  if (sh('ufw status', true).includes('active')) {
    run(`ufw allow ${PORT}/tcp`);
    console.log(`ufw 已放行 ${PORT}/tcp`);
  }
} catch (e) {}

setTimeout(() => {
  const active = run(`systemctl is-active --quiet ${SERVICE}`);
  const ip = ips().join('  ');
  console.log('\n==============================================');
  console.log(` 服务${active ? '已启动并设为开机自启' : '已安装（当前未运行，看下面日志）'}`);
  console.log(` 接口地址: http://${ip || '<树莓派IP>'}:${PORT}/api/credits`);
  console.log(` 名单页面: http://${ips()[0] || '<树莓派IP>'}:${PORT}/`);
  console.log(` 编辑器  : http://${ips()[0] || '<树莓派IP>'}:${PORT}/edit.html`);
  console.log(` 上传口令: ${token}`);
  console.log(` 数据文件: ${DIR}/credits.json`);
  console.log(' 管理: sudo node setup.js status | sudo systemctl restart ' + SERVICE);
  console.log(' 日志: journalctl -u ' + SERVICE + ' -n 20 --no-pager');
  console.log('==============================================');
  console.log('\n下一步（Windows 上）：打开「设置名单地址.html」，');
  console.log(`填 http://${ips()[0] || '<树莓派IP>'}:${PORT}/api/credits，`);
  console.log('下载 source.dat 放到桌宠 exe 同目录，重启桌宠即可。');
  process.exit(0);
}, 1200);
