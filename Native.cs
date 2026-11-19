using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AppleMusicFullscreenFix;

internal static class Native
{
    internal const int GWL_STYLE = -16;
    internal const int GWL_EXSTYLE = -20;
    internal const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    internal const int DWMWA_CLOAKED = 14;
    internal const uint MONITOR_DEFAULTTONEAREST = 2;
    internal const uint GW_OWNER = 4;
    internal const uint GA_ROOT = 2;
    internal const uint WS_VISIBLE = 0x10000000;
    internal const uint WS_MAXIMIZE = 0x01000000;
    internal const uint WS_CAPTION = 0x00C00000;
    internal const uint WS_THICKFRAME = 0x00040000;
    internal const uint WS_SYSMENU = 0x00080000;
    internal const uint WS_MINIMIZEBOX = 0x00020000;
    internal const uint WS_MAXIMIZEBOX = 0x00010000;
    internal const uint WS_EX_WINDOWEDGE = 0x00000100;
    internal const uint WS_EX_TOPMOST = 0x00000008;
    internal const uint WS_EX_TOOLWINDOW = 0x00000080;
    internal const uint FaultyFrameStyleMask = WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
    internal const uint FaultyFrameExStyleMask = WS_EX_WINDOWEDGE;
    internal const uint SWP_NOSIZE = 0x0001;
    internal const uint SWP_NOMOVE = 0x0002;
    internal const uint SWP_NOZORDER = 0x0004;
    internal const uint SWP_NOACTIVATE = 0x0010;
    internal const uint SWP_FRAMECHANGED = 0x0020;
    internal const uint SWP_SHOWWINDOW = 0x0040;
    internal const uint SWP_NOOWNERZORDER = 0x0200;
    internal const uint SWP_ASYNCWINDOWPOS = 0x4000;
    internal static readonly IntPtr HWND_TOPMOST = new(-1);
    internal static readonly IntPtr HWND_NOTOPMOST = new(-2);
    internal const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    internal const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    internal const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    internal const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    internal const uint EVENT_OBJECT_DESTROY = 0x8001;
    internal const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    internal const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    internal const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    internal const int OBJID_WINDOW = 0;
    internal const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFF;
    internal static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);

    [ComImport]
    [Guid("602D4995-B13A-429B-A66E-1935E44F4317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList2
    {
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr hwnd);
        [PreserveSig] int DeleteTab(IntPtr hwnd);
        [PreserveSig] int ActivateTab(IntPtr hwnd);
        [PreserveSig] int SetActiveAlt(IntPtr hwnd);
        [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarListComObject { }

    private static ITaskbarList2? _taskbarList;
    private static bool _taskbarListUnavailable;

    internal delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    internal delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint eventThread, uint eventTime);

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT : IEquatable<RECT>
    {
        internal int left, top, right, bottom;
        internal int Width => right - left;
        internal int Height => bottom - top;
        public bool Equals(RECT other) => left == other.left && top == other.top && right == other.right && bottom == other.bottom;
        public override bool Equals(object? obj) => obj is RECT rect && Equals(rect);
        public override int GetHashCode() => HashCode.Combine(left, top, right, bottom);
        public override string ToString() => $"({left},{top})-({right},{bottom})";
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT { internal int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWPLACEMENT
    {
        internal int length;
        internal int flags;
        internal int showCmd;
        internal POINT ptMinPosition;
        internal POINT ptMaxPosition;
        internal RECT rcNormalPosition;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MONITORINFOEX
    {
        internal int cbSize;
        internal RECT rcMonitor;
        internal RECT rcWork;
        internal uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string szDevice;
    }

    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] internal static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] internal static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool AttachConsole(uint processId);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] private static extern int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr value);

    internal static uint GetStyle(IntPtr hwnd) => unchecked((uint)GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64());
    internal static uint GetExStyle(IntPtr hwnd) => unchecked((uint)GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64());
    internal static void SetStyle(IntPtr hwnd, uint value) => SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(unchecked((int)value)));
    internal static void SetExStyle(IntPtr hwnd, uint value) => SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(unchecked((int)value)));

    internal static string GetWindowText(IntPtr hwnd)
    {
        var value = new StringBuilder(1024);
        GetWindowTextW(hwnd, value, value.Capacity);
        return value.ToString();
    }

    internal static string GetClassName(IntPtr hwnd)
    {
        var value = new StringBuilder(256);
        GetClassNameW(hwnd, value, value.Capacity);
        return value.ToString();
    }

    internal static int IsCloaked(IntPtr hwnd) =>
        DwmGetWindowAttributeInt(hwnd, DWMWA_CLOAKED, out var value, sizeof(int)) == 0 ? value : -1;

    internal static bool MarkFullscreenWindow(IntPtr hwnd, bool fullscreen)
    {
        if (_taskbarListUnavailable) return false;
        try
        {
            if (_taskbarList == null)
            {
                _taskbarList = (ITaskbarList2)new TaskbarListComObject();
                if (_taskbarList.HrInit() < 0)
                {
                    _taskbarList = null;
                    _taskbarListUnavailable = true;
                    return false;
                }
            }
            return _taskbarList.MarkFullscreenWindow(hwnd, fullscreen) >= 0;
        }
        catch
        {
            _taskbarList = null;
            _taskbarListUnavailable = true;
            return false;
        }
    }

    internal static string TryGetProcessName(uint pid)
    {
        try { return Process.GetProcessById((int)pid).ProcessName; } catch { return "?"; }
    }

    internal static string TryGetProcessPath(uint pid)
    {
        try { return Process.GetProcessById((int)pid).MainModule?.FileName ?? "?"; } catch { return "?"; }
    }

    internal static string GetCurrentProcessDpiAwareness()
    {
        try
        {
            return GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) switch
            {
                0 => "Unaware",
                1 => "SystemAware",
                2 => "PerMonitorAware",
                _ => "Invalid"
            };
        }
        catch { return "Unknown"; }
    }
}
