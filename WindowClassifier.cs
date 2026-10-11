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
    internal bool IsAppleMusicWindow =>
        Native.TryGetProcessName(ProcessId).Equals("AppleMusic", StringComparison.OrdinalIgnoreCase) &&
        ClassName.Equals("WinUIDesktopWin32WindowClass", StringComparison.Ordinal) &&
        Title.Equals("Apple Music", StringComparison.OrdinalIgnoreCase);

    internal bool IsPrimary => (MonitorInfo.dwFlags & 1) != 0;
    internal bool WindowMatchesMonitor => WindowClassifier.RectNear(WindowRect, MonitorInfo.rcMonitor, 1);
    internal bool ClientMatchesMonitor => WindowClassifier.RectNear(ClientRectScreen, MonitorInfo.rcMonitor, 1);
    internal bool HasFaultyFrame =>
        (Style & Native.FaultyFrameStyleMask) != 0 || (ExStyle & Native.FaultyFrameExStyleMask) != 0;
    internal bool IsSecondaryFullscreenCandidate =>
        IsAppleMusicWindow && Visible && !Cloaked && !Iconic && !IsPrimary && WindowMatchesMonitor;
    internal bool IsFramedFullscreenCandidate =>
        IsSecondaryFullscreenCandidate && HasFaultyFrame;
}

internal static class WindowClassifier
{
    internal static bool IsAppleMusicTopLevel(IntPtr hwnd)
    {
        if (!Native.GetClassName(hwnd).Equals("WinUIDesktopWin32WindowClass", StringComparison.Ordinal)) return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        return Native.TryGetProcessName(pid).Equals("AppleMusic", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryCapture(IntPtr hwnd, out WindowSnapshot snapshot)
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
            Native.IsIconic(hwnd), Native.GetWindowText(hwnd), Native.GetClassName(hwnd));
        return true;
    }

    internal static bool RectNear(Native.RECT a, Native.RECT b, int tolerance) =>
        Math.Abs(a.left - b.left) <= tolerance && Math.Abs(a.top - b.top) <= tolerance &&
        Math.Abs(a.right - b.right) <= tolerance && Math.Abs(a.bottom - b.bottom) <= tolerance;
}
