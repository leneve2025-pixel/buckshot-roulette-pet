# 恶魔轮盘赌桌宠 · 名单 / 更新服务（GitHub Pages 版）

整个服务就是一个 GitHub 仓库，不需要任何服务器进程。桌宠和页面读的都是仓库里的静态文件：

```
index.html          名单展示页（= 桌宠同款页面）
edit.html           编辑器（用 GitHub Token 上传）
api/devpepo         制作人员  {"credits":[...]}
api/thank           鸣谢      {"thanks":[...]}
api/update          版本号    {"version":"1.0.0"}
api/updata          更新包 zip（发版时由编辑器上传）
```

## 首次部署（三步）

1. **建仓库**：GitHub 新建一个**公开**仓库，把 `index.html`、`edit.html`、`api/` 目录原样传上去（网页端 Add file → Upload files 直接拖即可）。
2. **开 Pages**：仓库 Settings → Pages → Source 选 `Deploy from a branch`，Branch 选 `main` + `/ (root)`，保存。等 1~2 分钟，得到 `https://用户名.github.io/仓库名/`。
3. **造 Token**：GitHub → Settings → Developer settings → Fine-grained personal access tokens → Generate：
   - Repository access：**Only select repositories** → 只选这个仓库
   - Permissions → Contents：**Read and write**
   - 生成后复制（只显示一次）

## 日常使用

1. 打开 `https://用户名.github.io/仓库名/edit.html`
2. 填「用户名/仓库名」和 Token（存在本机浏览器，不写入仓库）
3. 点「从 GitHub 拉取」→ 编辑 → 点「上传名单到 GitHub」
4. Pages 自动重新发布（约 1~2 分钟），桌宠点「更新名单」即同步

## 发新版本

1. 编译新版 exe，调高 `AppVersion`，打包 `update.zip`
2. 编辑器里改「版本号」→ 点「提交版本号」
3. 点「上传 update.zip 发版」选 zip → 自动提交为 `api/updata`
4. Pages 发布完成后，桌宠启动发现版本更高就自动下载解压重启

## 桌宠接入

「设置名单地址」工具里填 base 地址：`https://用户名.github.io/仓库名`（结尾**不要**带 `/api/...`）。
生成的 `source.dat` 放 exe 同目录，重启桌宠。

## 注意

- 仓库必须**公开**（免费账号的 Pages 限制）；Token 是细粒度且只授权这一个仓库，泄露影响可控，泄露就去 GitHub 撤销。
- Pages 有约 **10 分钟 CDN 缓存**：上传后桌宠最迟 10 分钟内读到新名单，属正常现象，不是没传上。
- API 文件没有扩展名，Pages 会以 `application/octet-stream` 返回——`fetch().json()` 和桌宠解析都不在乎 content-type，无影响。
