# AppleMusicFullscreenFix

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

Windows 版 Apple Music をサブモニターでフルスクリーンプレイヤーまたは歌詞表示にしたとき、画面上部にウィンドウ枠が残る問題を修正します。

## 使い方

[Releases](../../releases) から ZIP をダウンロードして展開し、`AppleMusicFullscreenFix.exe` を実行します。アプリはシステムトレイに常駐し、サブモニターでのフルスクリーン開始時に自動で修正し、終了時に元の状態へ戻します。

トレイアイコンを右クリックすると、診断スナップショットの保存、自動起動の設定、アプリの終了ができます。終了時には Apple Music のウィンドウ状態が復元されます。

## 仕組み

サブモニターの表示領域と一致する Apple Music のフルスクリーンウィンドウだけを対象にします。上部の非クライアント領域を作るウィンドウスタイルを一時的に外し、現在のモニター境界でウィンドウを更新します。Apple Music のファイル変更、置換、コード注入は行いません。

## 診断

```powershell
AppleMusicFullscreenFix.exe --snapshot apple-music-window.txt
```

HWND、ウィンドウクラス、Style、ExStyle、WindowRect、DWM Frame Bounds、Monitor Rect、Work Area、DPI を記録します。

## ビルド

.NET 8 SDK が必要です。

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true
```

Windows 10/11 専用です。[MIT License](LICENSE) で公開されており、Apple Inc. とは関係ありません。
