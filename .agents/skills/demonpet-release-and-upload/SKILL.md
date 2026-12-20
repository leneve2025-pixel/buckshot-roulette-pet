---
name: demonpet-release-and-upload
description: >-
  恶魔轮盘赌桌宠（DemonPet / buckshot-roulette-pet）的项目上传、API 名单与更新仓库发布、
  以及版本自动更新全流程指南。当需要上传源代码到主仓库、更新 api/devpepo / thank / update / updata、
  或编译发布新版本桌宠时激活此 Skill。
---

# 恶魔轮盘赌桌宠 · 上传与发版更新指南

## 1. 仓库与服务架构

本项目由两个独立 GitHub 仓库配合运行：

| 角色 | 仓库 | 用途 | 本地对应目录 |
| :--- | :--- | :--- | :--- |
| **主源码仓库** | `leneve2025-pixel/buckshot-roulette-pet` | 存放桌宠 C# 源码、素材、PCK 解包脚本、服务端代码 | 工作区根目录（`pet_src/`、`_pcktool/`、`github-pages/`、`tools/`、`scripts/` 等） |
| **API / 更新仓库** | `leneve2025-pixel/-api114514` | GitHub Pages 静态接口与更新包宿主（`https://leneve2025-pixel.github.io/-api114514`） | `github-pages/`（含 `index.html`、`edit.html`、`api/`） |

> **地址覆盖机制**：[CreditsSource.cs](../../../pet_src/CreditsSource.cs) 内置了默认 base 地址（`Enc`，XOR `0x3C` + Base64）。若程序同目录存在 `source.dat`，则优先解码 `source.dat` 作为 base 地址（当前指向 `https://leneve2025-pixel.github.io/-api114514`）。可用 `tools/设置名单地址.html` 重新生成 `source.dat`。

---

## 2. 本机无 `git.exe` 时的 GitHub 认证与 API 上传规范

当前开发机未安装 `git` / `gh` CLI，但 **Windows 凭据管理器** 中已保存目标 `git:https://github.com` 的 Token（具备 `repo` 权限）。

### 读取凭据（Python `ctypes`）
- 调用 `advapi32.CredReadW("git:https://github.com", 1, 0, ...)`。
- **注意编码**：`CredentialBlob` 按 `utf-16-le` 解码并去掉末尾 `\x00`（若非 ASCII 则回退 `utf-8`）。**严禁在日志或输出中打印 Token**。

### 上传主仓库的注意事项（防 GitHub 403 限流）
1. **过滤目录与产物**：上传主仓库时排除 `pet_src/bin/`、`pet_src/obj/`、`pet/`、`__pycache__/`、`.git/`、`_pcktool/out/`、`_pcktool/wav_out/`、`*.exe`、`*.zip`、`config.json`、`source.dat`。
2. **使用 Git Data API 原子提交**（`blobs` → `trees` → `commits` → `PATCH refs/heads/main`）：
   - **纯文本文件**（`.cs`、`.py`、`.js`、`.html`、`.md`、`.csproj` 等）：直接将 UTF-8 字符串内联写入 `POST /repos/{owner}/{repo}/git/trees` 的 `content` 字段，**不要**单独调用 `/git/blobs`。
   - **二进制文件**（`.png`、`.wav`、`.ico`）：顺序调用 `POST /repos/{owner}/{repo}/git/blobs`（`encoding: "base64"`），每次请求间隔 `0.6s`，若遇 `403 secondary rate limit` 等待 `15s` 后重试，避免并发打爆 GitHub 二级频率限制。

---

## 3. API 仓库上传（`leneve2025-pixel/-api114514`）

API 仓库根目录即 `github-pages/` 的内容，包含：
- `index.html`：名单展示页
- `edit.html`：网页端可视化编辑器
- `api/devpepo`：制作人员 JSON，格式 `{"credits":[{"name":"...","qq":"..."}]}`
- `api/thank`：鸣谢 JSON，格式 `{"thanks":[...]}`
- `api/update`：版本号 JSON，格式 `{"version":"1.0.9"}`
- `api/updata`：**无扩展名的更新 zip 包**（桌宠自动更新下载目标）

### 上传方式
- **方式 A（脚本调用 Contents API）**：
  1. `GET /repos/leneve2025-pixel/-api114514/contents/<路径>` 获取当前文件的 `sha`（若文件已存在，更新时必须带 `sha`）。
  2. `PUT /repos/leneve2025-pixel/-api114514/contents/<路径>` 提交：
     ```json
     {
       "message": "update api/...",
       "content": "<Base64 编码的文件内容>",
       "sha": "<原文件 sha>"
     }
     ```
- **方式 B（网页编辑器）**：打开 `https://leneve2025-pixel.github.io/-api114514/edit.html`，填入 `leneve2025-pixel/-api114514` 与 Token，直接编辑名单、版本号或上传 `update.zip`（自动提交为 `api/updata`）。

---

## 4. 新版本编译与自动更新发布流程（`Updater.cs`）

桌宠启动 4 秒后（或右键「🚀 检查更新」）请求 `api/update`：当 `CompareVersion(remote, Updater.AppVersion) > 0` 且 `cfg.updated_to != remote` 时，自动下载 `api/updata` 并热替换重启。

### 发版必须按以下顺序执行

1. **修改代码并递增版本号**：
   - 编辑 `pet_src/Updater.cs`，将 `public const string AppVersion = "x.y.z";` 调高（例如 `"1.0.9"` → `"1.0.10"`）。
2. **编译 Release 可执行文件**（使用系统自带 `.NET Framework 4.8` `csc.exe`）：
   ```powershell
   & "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
     /nologo /target:winexe /optimize+ `
     /out:"pet_src\bin\恶魔轮盘赌桌宠.exe" `
     /win32icon:"pet_src\icon.ico" /win32manifest:"pet_src\app.manifest" `
     /r:System.Windows.Forms.dll /r:System.Drawing.dll `
     /r:System.Web.Extensions.dll /r:System.IO.Compression.dll `
     /r:System.IO.Compression.FileSystem.dll `
     pet_src\Program.cs pet_src\Config.cs pet_src\CreditsSource.cs `
     pet_src\CreditsForm.cs pet_src\Updater.cs pet_src\PetForm.cs
   ```
3. **同步本地运行目录 `pet/` 与分享包**：
   - 将新版 `恶魔轮盘赌桌宠.exe` 和 `pet_src/assets/` 同步到 `pet/`（确保包含 `assets/sfx/*.wav` 等全部运行时素材）。
   - 用 Python `zipfile` 打包 `恶魔轮盘赌桌宠_分享包.zip`（**不要用** PowerShell 5.1 的 `Compress-Archive`，在非交互控制台会因 `Write-Progress` 报错）。
4. **制作更新包 `api/updata`**：
   - 更新包 zip 内部必须包含 `.exe` 与 `assets/`（`Updater.Apply` 会自动查找 `*.exe` 所在目录并递归覆盖；已存在的 `config.json` 会自动保留不被覆盖；若需随更新下发 `source.dat` 也可打入包内，但通常不需要覆盖）。
   - 将更新包保存为 `github-pages/api/updata`，将 `github-pages/api/update` 改为 `{"version":"<新版本号>"}`。
5. **发布到 API 仓库（顺序不可颠倒）**：
   - **先上传** `api/updata`（新 zip 包）。
   - **再上传** `api/update`（新版本号 JSON），避免客户端读到新版本号却下载到旧 zip。
   - 注：GitHub Pages 存在约 10 分钟 CDN 缓存，推送后稍等片刻即可在客户端触发更新。
6. **同步提交到主源码仓库**：
   - 将修改后的 `pet_src/`、`github-pages/api/update`、`README.md` 等提交到 `leneve2025-pixel/buckshot-roulette-pet`。
