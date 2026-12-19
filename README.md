# 恶魔轮盘赌桌宠 (Buckshot Roulette Desktop Pet)

基于 C# (.NET Framework 4.8 WinForms) 开发的《恶魔轮盘赌》主题桌面宠物，支持 API 余额监控、扣费受击/充值抽烟/手动开枪动画、原版游戏解包贴图与音效、以及在线名单/自动更新。

## 目录结构

- `pet_src/`：桌宠主程序源码与运行素材（`assets/`）
- `_pcktool/`：Steam 版 Godot 4 游戏 `.pck` 资源解包、DXT1 贴图解码及 `AudioStreamOggVorbis` 音效提取脚本
- `github-pages/` / `koyeb/` / `raspi/` / `site/`：制作人员名单与自动更新服务端
- `tools/`：名单地址配置工具（`设置名单地址.html`）
- `scripts/`：辅助测试脚本

## 编译方法（Windows）

需要 `.NET Framework 4.8`（Windows 10/11 自带 `csc.exe`）：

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

编译后将 `pet_src\assets\` 复制到 `恶魔轮盘赌桌宠.exe` 同级目录即可运行。
