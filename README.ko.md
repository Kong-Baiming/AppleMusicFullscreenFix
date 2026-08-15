# AppleMusicFullscreenFix

[简体中文](README.md) · [繁體中文](README.zh-TW.md) · [English](README.en.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

Windows용 Apple Music을 보조 모니터에서 전체 화면 플레이어 또는 가사 화면으로 전환했을 때 상단에 창 테두리가 남는 문제를 수정합니다.

## 사용법

[Releases](../../releases)에서 압축 파일을 내려받아 풀고 `AppleMusicFullscreenFix.exe`를 실행하세요. 앱은 시스템 트레이에 머물며, Apple Music이 보조 모니터에서 전체 화면으로 전환되면 자동으로 수정하고 전체 화면을 종료하면 원래 상태로 복원합니다.

트레이 아이콘을 마우스 오른쪽 버튼으로 클릭하면 진단 스냅샷 저장, 자동 시작 설정, 앱 종료를 할 수 있습니다. 앱을 종료하면 Apple Music의 원래 창 상태가 복원됩니다.

## 작동 방식

보조 모니터 경계와 일치하는 Apple Music 전체 화면 창만 처리합니다. 상단 비클라이언트 영역을 만드는 창 스타일을 잠시 제거한 뒤 현재 모니터의 실제 경계에 맞춰 창을 갱신합니다. Apple Music 파일을 수정하거나 교체하지 않으며 코드를 주입하지도 않습니다.

## 진단

```powershell
AppleMusicFullscreenFix.exe --snapshot apple-music-window.txt
```

HWND, 창 클래스, Style, ExStyle, WindowRect, DWM Frame Bounds, Monitor Rect, Work Area, DPI가 기록됩니다.

## 빌드

.NET 8 SDK가 필요합니다.

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true
```

Windows 10/11 전용입니다. [MIT License](LICENSE)로 배포되며 Apple Inc.와 관련이 없습니다.
