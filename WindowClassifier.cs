using System.Runtime.InteropServices;

namespace AppleMusicFullscreenFix;

internal readonly record struct WindowSnapshot(
    IntPtr Hwnd,
    uint ProcessId,
    uint Style,
    uint ExStyle,
    Native.RECT WindowRect,
    Native.RECT ClientRectScreen,
    IntPtr Monitor,
    Native.MONITORINFOEX MonitorInfo,
    bool Visible,
    bool Cloaked,
    bool Iconic,
    string Title,
    string ClassName)
{
    internal Native.RECT? ExtendedFrameBounds { get; init; }
    internal bool HasPlayerCompanions { get; init; }
    internal string? ProcessName { get; init; }
    internal bool IsAppleMusicWindow =>
        (ProcessName ?? Native.TryGetProcessName(ProcessId)).Equals("AppleMusic", StringComparison.OrdinalIgnoreCase) &&
        ClassName.Equals("WinUIDesktopWin32WindowClass", StringComparison.Ordinal) &&
        WindowClassifier.IsPlayerTitle(Title);

    internal bool IsPrimary => (MonitorInfo.dwFlags & 1) != 0;
    internal bool WindowMatchesMonitor => WindowClassifier.RectNear(WindowRect, MonitorInfo.rcMonitor, 1);
    internal bool ClientMatchesMonitor => WindowClassifier.RectNear(ClientRectScreen, MonitorInfo.rcMonitor, 1);
    internal bool FrameMatchesMonitor => ExtendedFrameBounds is { Width: > 0, Height: > 0 } frame &&
        WindowClassifier.RectNear(frame, MonitorInfo.rcMonitor, 1);
    internal bool MaximizedFrameMatchesWorkArea =>
        (Style & Native.WS_MAXIMIZE) != 0 &&
        ExtendedFrameBounds is { Width: > 0, Height: > 0 } frame &&
        WindowClassifier.RectNear(frame, MonitorInfo.rcWork, 1);
    internal bool HasFramedPlayerBounds => HasFaultyFrame &&
        (FrameMatchesMonitor || MaximizedFrameMatchesWorkArea);
    internal bool HasFaultyFrame =>
        (Style & Native.FaultyFrameStyleMask) != 0 || (ExStyle & Native.FaultyFrameExStyleMask) != 0;
    internal bool IsSecondaryFullscreenCandidate =>
        IsAppleMusicWindow && Visible && !Cloaked && !Iconic && !IsPrimary &&
        (WindowMatchesMonitor || (HasFramedPlayerBounds && HasPlayerCompanions));
    internal bool IsFramedFullscreenCandidate =>
        IsSecondaryFullscreenCandidate && HasFaultyFrame;
}

internal static class WindowClassifier
{
    // Apple Music uses U+00A0 in some locales. Keep the rest of the title exact.
    internal static bool IsPlayerTitle(string title) =>
        title.Replace('\u00A0', ' ').Equals("Apple Music", StringComparison.OrdinalIgnoreCase);

    internal static bool HasPlayerCompanions(WindowSnapshot player, IEnumerable<WindowSnapshot> windows)
    {
        var siblings = windows.Where(w => w.Hwnd != player.Hwnd && w.ProcessId == player.ProcessId &&
            w.ClassName == "WinUIDesktopWin32WindowClass").ToArray();
        return siblings.Any(w => w.IsAppleMusicWindow && w.Iconic) &&
            siblings.Any(w => w.Cloaked && !w.Iconic && (w.ExStyle & Native.WS_EX_TOOLWINDOW) != 0);
    }

    internal static bool IsAppleMusicTopLevel(IntPtr hwnd)
    {
        if (!Native.GetClassName(hwnd).Equals("WinUIDesktopWin32WindowClass", StringComparison.Ordinal)) return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        return Native.TryGetProcessName(pid).Equals("AppleMusic", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryCapture(IntPtr hwnd, out WindowSnapshot snapshot) => TryCapture(hwnd, out snapshot, true);

    private static bool TryCapture(IntPtr hwnd, out WindowSnapshot snapshot, bool captureCompanions)
    {
        snapshot = default;
        if (!Native.IsWindow(hwnd)) return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (!Native.GetWindowRect(hwnd, out var windowRect)) return false;
        if (!Native.GetClientRect(hwnd, out var clientRect)) return false;
        var origin = new Native.POINT();
        if (!Native.ClientToScreen(hwnd, ref origin)) return false;
        var clientScreen = new Native.RECT
        {
            left = origin.x,
            top = origin.y,
            right = origin.x + clientRect.Width,
            bottom = origin.y + clientRect.Height
        };
        var monitor = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
        var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (monitor == IntPtr.Zero || !Native.GetMonitorInfo(monitor, ref info)) return false;
        snapshot = new WindowSnapshot(
            hwnd, pid, Native.GetStyle(hwnd), Native.GetExStyle(hwnd), windowRect, clientScreen,
            monitor, info, Native.IsWindowVisible(hwnd), Native.IsCloaked(hwnd) == 1,
            Native.IsIconic(hwnd), Native.GetWindowText(hwnd), Native.GetClassName(hwnd))
            { ProcessName = Native.TryGetProcessName(pid) };
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS,
                out var frame, Marshal.SizeOf<Native.RECT>()) == 0)
            snapshot = snapshot with { ExtendedFrameBounds = frame };
        if (captureCompanions && snapshot.IsAppleMusicWindow && snapshot.Visible && !snapshot.Cloaked &&
            !snapshot.Iconic && !snapshot.IsPrimary && !snapshot.WindowMatchesMonitor && snapshot.HasFramedPlayerBounds)
        {
            var siblings = new List<WindowSnapshot>();
            Native.EnumWindows((other, _) =>
            {
                Native.GetWindowThreadProcessId(other, out var otherPid);
                if (other != hwnd && otherPid == pid && Native.GetClassName(other) == "WinUIDesktopWin32WindowClass" &&
                    TryCapture(other, out var sibling, false)) siblings.Add(sibling);
                return true;
            }, IntPtr.Zero);
            snapshot = snapshot with { HasPlayerCompanions = HasPlayerCompanions(snapshot, siblings) };
        }
        return true;
    }

    internal static bool RectNear(Native.RECT a, Native.RECT b, int tolerance) =>
        Math.Abs(a.left - b.left) <= tolerance && Math.Abs(a.top - b.top) <= tolerance &&
        Math.Abs(a.right - b.right) <= tolerance && Math.Abs(a.bottom - b.bottom) <= tolerance;
}
