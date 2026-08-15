using System.Globalization;

namespace AppleMusicFullscreenFix;

internal sealed record UiText(
    string TrayTitle,
    string SaveDiagnosticSnapshot,
    string StartWithWindows,
    string ExitAndRestore,
    string DiagnosticSaved,
    string DiagnosticSaveFailed,
    string StartupSettingFailed)
{
    internal static UiText Current => ForCulture(CultureInfo.CurrentUICulture);

    internal static UiText ForCulture(CultureInfo culture)
    {
        var language = culture.TwoLetterISOLanguageName;
        if (language == "zh")
        {
            var name = culture.Name;
            var traditional = name.Contains("Hant", StringComparison.OrdinalIgnoreCase) ||
                              name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase) ||
                              name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) ||
                              name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase);
            return traditional ? TraditionalChinese : SimplifiedChinese;
        }

        return language switch
        {
            "ja" => Japanese,
            "ko" => Korean,
            "en" => English,
            _ => English
        };
    }

    private static readonly UiText SimplifiedChinese = new(
        "Apple Music 全屏修复",
        "保存诊断快照",
        "开机自启",
        "退出并还原",
        "诊断快照已保存",
        "诊断快照保存失败",
        "开机自启设置失败");

    private static readonly UiText TraditionalChinese = new(
        "Apple Music 全螢幕修正",
        "儲存診斷快照",
        "開機時啟動",
        "結束並還原",
        "診斷快照已儲存",
        "診斷快照儲存失敗",
        "開機啟動設定失敗");

    private static readonly UiText English = new(
        "Apple Music Full-Screen Fix",
        "Save diagnostic snapshot",
        "Start with Windows",
        "Exit and restore",
        "Diagnostic snapshot saved",
        "Failed to save diagnostic snapshot",
        "Failed to update startup setting");

    private static readonly UiText Japanese = new(
        "Apple Music フルスクリーン修正",
        "診断スナップショットを保存",
        "Windows 起動時に実行",
        "終了して復元",
        "診断スナップショットを保存しました",
        "診断スナップショットを保存できませんでした",
        "自動起動の設定を変更できませんでした");

    private static readonly UiText Korean = new(
        "Apple Music 전체 화면 수정",
        "진단 스냅샷 저장",
        "Windows 시작 시 실행",
        "종료 및 복원",
        "진단 스냅샷을 저장했습니다",
        "진단 스냅샷을 저장하지 못했습니다",
        "자동 시작 설정을 변경하지 못했습니다");
}
