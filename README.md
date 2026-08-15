# AppleMusicFullscreenFix

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

修复 Windows 版 Apple Music 在副显示器进入全屏播放器或全屏歌词后，顶部仍有窗口边框的问题。

## 使用

从 [Releases](../../releases) 下载压缩包，解压后运行 `AppleMusicFullscreenFix.exe`。程序会留在系统托盘中，Apple Music 进入副显示器全屏时自动修复，退出全屏时自动恢复。

右键托盘图标可以保存诊断快照、设置开机自启或退出程序。退出程序会恢复 Apple Music 原来的窗口状态。

## 原理

程序只处理副显示器上与显示器边界吻合的 Apple Music 全屏窗口。它会暂时移除造成顶部非客户区的窗口样式，再按当前显示器的真实边界刷新窗口；不会修改、注入或替换 Apple Music 的文件。

## 诊断

```powershell
AppleMusicFullscreenFix.exe --snapshot apple-music-window.txt
```

快照包含 HWND、窗口类、Style、ExStyle、WindowRect、DWM Frame Bounds、Monitor Rect、Work Area 和 DPI。

## 构建

需要 .NET 8 SDK。

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true
```

仅支持 Windows 10/11。项目采用 [MIT License](LICENSE)，与 Apple Inc. 无关。
