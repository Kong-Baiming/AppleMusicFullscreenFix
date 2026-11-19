using System.Runtime.InteropServices;
using System.Text;
using System.Globalization;

namespace AppleMusicFullscreenFix;

internal static class Diagnostic
{
    internal static string Capture()
    {
        var output = new StringBuilder();
        output.AppendLine($"Captured={DateTimeOffset.Now:O}");
        output.AppendLine($"UtilityVersion={typeof(Diagnostic).Assembly.GetName().Version}");
        output.AppendLine($"UILanguage={CultureInfo.CurrentUICulture.Name}");
        output.AppendLine($"StartWithWindows={StartupManager.IsEnabled()}");
        output.AppendLine($"ProcessDpiAwareness={Native.GetCurrentProcessDpiAwareness()}");
        output.AppendLine($"ForegroundHWND=0x{Native.GetForegroundWindow().ToInt64():X}");
        var matches = new List<IntPtr>();
        Native.EnumWindows((hwnd, _) =>
        {
            Native.GetWindowThreadProcessId(hwnd, out var pid);
            var className = Native.GetClassName(hwnd);
            if (Native.TryGetProcessName(pid).Equals("AppleMusic", StringComparison.OrdinalIgnoreCase) &&
                (className.Equals("WinUIDesktopWin32WindowClass", StringComparison.Ordinal) ||
                 className.Equals("Microsoft.UI.Content.PopupWindowSiteBridge", StringComparison.Ordinal)))
                matches.Add(hwnd);
            return true;
        }, IntPtr.Zero);

        output.AppendLine($"MatchingTopLevelWindows={matches.Count}");
        foreach (var hwnd in matches) AppendWindow(output, hwnd);
        return output.ToString();
    }

    private static void AppendWindow(StringBuilder output, IntPtr hwnd)
    {
        if (!WindowClassifier.TryCapture(hwnd, out var window)) return;
        var frameResult = Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS,
            out var frame, Marshal.SizeOf<Native.RECT>());
        var placement = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(hwnd, ref placement);
        var owner = Native.GetWindow(hwnd, Native.GW_OWNER);
        var root = Native.GetAncestor(hwnd, Native.GA_ROOT);
        var diagnosis = window.IsFramedFullscreenCandidate ? "FramedSecondaryFullscreen" :
            window.WindowMatchesMonitor && window.ClientMatchesMonitor && !window.HasFaultyFrame ? "BorderlessFullscreen" : "NotFullscreen";

        output.AppendLine();
        output.AppendLine($"HWND=0x{hwnd.ToInt64():X}");
        output.AppendLine($"PID={window.ProcessId}");
        output.AppendLine($"Process={Native.TryGetProcessName(window.ProcessId)}");
        output.AppendLine($"ProcessPath={Native.TryGetProcessPath(window.ProcessId)}");
        output.AppendLine($"Title={window.Title}");
        output.AppendLine($"PlayerTitleMatches={WindowClassifier.IsPlayerTitle(window.Title)} HasPlayerCompanions={window.HasPlayerCompanions}");
        output.AppendLine($"Class={window.ClassName}");
        output.AppendLine($"Visible={window.Visible} Cloaked={(window.Cloaked ? 1 : 0)} Iconic={window.Iconic} Zoomed={Native.IsZoomed(hwnd)}");
        output.AppendLine($"Foreground={Native.GetForegroundWindow() == hwnd} ShowCmd={placement.showCmd} NormalPosition={placement.rcNormalPosition}");
        output.AppendLine($"Owner=0x{owner.ToInt64():X} Root=0x{root.ToInt64():X}");
        output.AppendLine($"Style=0x{window.Style:X8} [{StyleNames(window.Style)}]");
        output.AppendLine($"ExStyle=0x{window.ExStyle:X8} [{ExStyleNames(window.ExStyle)}]");
        output.AppendLine($"WindowRect={window.WindowRect} Size={window.WindowRect.Width}x{window.WindowRect.Height}");
        output.AppendLine($"ClientRectScreen={window.ClientRectScreen} Size={window.ClientRectScreen.Width}x{window.ClientRectScreen.Height}");
        output.AppendLine($"ExtendedFrameBounds={(frameResult == 0 ? frame.ToString() : $"error:{frameResult}")}");
        output.AppendLine($"FrameInsets=L{frame.left - window.WindowRect.left},T{frame.top - window.WindowRect.top},R{window.WindowRect.right - frame.right},B{window.WindowRect.bottom - frame.bottom}");
        output.AppendLine($"Monitor=0x{window.Monitor.ToInt64():X} Device={window.MonitorInfo.szDevice} Primary={window.IsPrimary}");
        output.AppendLine($"MonitorRect={window.MonitorInfo.rcMonitor} Size={window.MonitorInfo.rcMonitor.Width}x{window.MonitorInfo.rcMonitor.Height}");
        output.AppendLine($"WorkArea={window.MonitorInfo.rcWork} Size={window.MonitorInfo.rcWork.Width}x{window.MonitorInfo.rcWork.Height}");
        var dpi = Native.GetDpiForWindow(hwnd);
        output.AppendLine($"DPI={dpi} Scale={(dpi / 96d):P0}");
        output.AppendLine($"WindowEqualsMonitor={window.WindowMatchesMonitor} ClientEqualsMonitor={window.ClientMatchesMonitor} FrameEqualsMonitor={frame.Equals(window.MonitorInfo.rcMonitor)}");
        output.AppendLine($"FullScreenPlayerDiagnosis={diagnosis}");
    }

    private static string StyleNames(uint style)
    {
        var names = new List<string>();
        Add(names, style, 0x00C00000, "WS_CAPTION");
        Add(names, style, 0x00800000, "WS_BORDER");
        Add(names, style, 0x00400000, "WS_DLGFRAME");
        Add(names, style, 0x00040000, "WS_THICKFRAME");
        Add(names, style, 0x00080000, "WS_SYSMENU");
        Add(names, style, 0x00020000, "WS_MINIMIZEBOX");
        Add(names, style, 0x00010000, "WS_MAXIMIZEBOX");
        Add(names, style, Native.WS_MAXIMIZE, "WS_MAXIMIZE");
        Add(names, style, 0x10000000, "WS_VISIBLE");
        Add(names, style, 0x08000000, "WS_DISABLED");
        Add(names, style, 0x04000000, "WS_CLIPSIBLINGS");
        Add(names, style, 0x40000000, "WS_CHILD");
        Add(names, style, 0x80000000, "WS_POPUP");
        return string.Join('|', names);
    }

    private static string ExStyleNames(uint style)
    {
        var names = new List<string>();
        Add(names, style, 0x00000100, "WS_EX_WINDOWEDGE");
        Add(names, style, 0x00000200, "WS_EX_CLIENTEDGE");
        Add(names, style, 0x00000001, "WS_EX_DLGMODALFRAME");
        Add(names, style, 0x00040000, "WS_EX_APPWINDOW");
        Add(names, style, 0x00000080, "WS_EX_TOOLWINDOW");
        Add(names, style, 0x00080000, "WS_EX_LAYERED");
        Add(names, style, 0x00200000, "WS_EX_NOREDIRECTIONBITMAP");
        Add(names, style, 0x00000008, "WS_EX_TOPMOST");
        return string.Join('|', names);
    }

    private static void Add(List<string> names, uint value, uint flag, string name)
    {
        if ((value & flag) == flag) names.Add(name);
    }
}
