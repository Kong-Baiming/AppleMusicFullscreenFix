# AppleMusicFullscreenFix

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

Fixes the top window border left behind when Apple Music for Windows enters the full-screen player or lyrics view on a secondary monitor.

## Usage

Download the archive from [Releases](../../releases), extract it, and run `AppleMusicFullscreenFix.exe`. The app stays in the system tray, applies the fix when Apple Music enters full screen on a secondary monitor, and restores the original window when full screen ends.

Right-click the tray icon to save a diagnostic snapshot, start the app with Windows, or exit. Exiting restores the original Apple Music window state.

## How it works

The app only touches Apple Music windows that match a secondary monitor's bounds. It temporarily removes the window styles responsible for the non-client frame, then refreshes the window against the monitor's actual bounds. It does not modify, inject into, or replace any Apple Music files.

## Diagnostics

```powershell
AppleMusicFullscreenFix.exe --snapshot apple-music-window.txt
```

The snapshot includes the HWND, window class, styles, window and DWM frame bounds, monitor bounds, work area, and DPI.

## Build

.NET 8 SDK is required.

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true
```

Windows 10/11 only. Licensed under the [MIT License](LICENSE). Not affiliated with Apple Inc.
