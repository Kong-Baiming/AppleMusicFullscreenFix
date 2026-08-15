# AppleMusicFullscreenFix

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

修正 Windows 版 Apple Music 在副顯示器進入全螢幕播放器或全螢幕歌詞後，頂端仍殘留視窗邊框的問題。

## 使用

從 [Releases](../../releases) 下載壓縮檔，解壓後執行 `AppleMusicFullscreenFix.exe`。程式會留在系統匣中，Apple Music 在副顯示器進入全螢幕時自動修正，離開全螢幕時自動還原。

在系統匣圖示上按右鍵，可以儲存診斷快照、設定開機啟動或結束程式。結束程式會還原 Apple Music 原本的視窗狀態。

## 原理

程式只處理副顯示器上與螢幕邊界吻合的 Apple Music 全螢幕視窗。它會暫時移除造成頂端非客戶區的視窗樣式，再依目前顯示器的實際邊界重新整理視窗；不會修改、注入或取代 Apple Music 的檔案。

## 診斷

```powershell
AppleMusicFullscreenFix.exe --snapshot apple-music-window.txt
```

快照包含 HWND、視窗類別、Style、ExStyle、WindowRect、DWM Frame Bounds、Monitor Rect、Work Area 與 DPI。

## 建置

需要 .NET 8 SDK。

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true
```

僅支援 Windows 10/11。專案採用 [MIT License](LICENSE)，與 Apple Inc. 無關。
