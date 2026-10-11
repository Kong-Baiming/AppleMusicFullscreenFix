using System.Runtime.InteropServices;

namespace AppleMusicFullscreenFix;

internal sealed class FixApplicationContext : ApplicationContext
{
    private sealed record SavedWindowState(
        IntPtr Hwnd,
        uint ProcessId,
        uint Style,
        uint ExStyle,
        Native.RECT WindowRect,
        Native.WINDOWPLACEMENT Placement,
        bool RestoreOriginalWindowState)
    {
        internal bool ShellMarkedFullscreen { get; set; }
    }

    private readonly Dictionary<IntPtr, SavedWindowState> _fixedWindows = new();
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _startupMenuItem;
    private readonly UiText _text;
    private System.Windows.Forms.Timer? _eventTimer;
    private System.Windows.Forms.Timer? _safetyTimer;
    private readonly WindowWorker _worker;
    private readonly Native.WinEventProc _winEventCallback;
    private readonly List<IntPtr> _eventHooks = new();
    private int _eventPending = 1;
    private volatile bool _shuttingDown;
    private bool _exitRequested;

    internal FixApplicationContext()
    {
        _text = UiText.Current;
        var menu = new ContextMenuStrip();
        menu.Items.Add(_text.SaveDiagnosticSnapshot, null, (_, _) => SaveDiagnosticSnapshot());
        _startupMenuItem = new ToolStripMenuItem(_text.StartWithWindows)
        {
            Checked = StartupManager.IsEnabled()
        };
        _startupMenuItem.Click += (_, _) => ToggleStartup();
        menu.Items.Add(_startupMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_text.ExitAndRestore, null, async (_, _) => await RequestExitAsync());
        menu.Opening += (_, _) => _startupMenuItem.Checked = StartupManager.IsEnabled();
        _trayIcon = new NotifyIcon
        {
            Icon = LoadApplicationIcon(),
            Text = _text.TrayTitle,
            ContextMenuStrip = menu,
            Visible = true
        };

        _winEventCallback = OnWinEvent;
        _worker = new WindowWorker(StartMonitoring, StopMonitoring);
    }

    private void StartMonitoring()
    {
        AddHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND);
        AddHook(Native.EVENT_SYSTEM_MOVESIZEEND, Native.EVENT_SYSTEM_MOVESIZEEND);
        AddHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND);
        AddHook(Native.EVENT_OBJECT_DESTROY, Native.EVENT_OBJECT_LOCATIONCHANGE);

        _eventTimer = new System.Windows.Forms.Timer { Interval = 200, Enabled = true };
        _eventTimer.Tick += (_, _) =>
        {
            if (Interlocked.Exchange(ref _eventPending, 0) != 0) EvaluateWindows();
        };
        _safetyTimer = new System.Windows.Forms.Timer { Interval = 1500, Enabled = true };
        _safetyTimer.Tick += (_, _) => EvaluateWindows();
    }

    private static Icon LoadApplicationIcon()
    {
        using var stream = typeof(FixApplicationContext).Assembly
            .GetManifestResourceStream("AppleMusicFullscreenFix.app-icon.ico");
        if (stream != null) return new Icon(stream);
        var path = Environment.ProcessPath;
        return string.IsNullOrWhiteSpace(path) ? (Icon)SystemIcons.Application.Clone()
            : Icon.ExtractAssociatedIcon(path) ?? (Icon)SystemIcons.Application.Clone();
    }

    private void AddHook(uint eventMin, uint eventMax)
    {
        var hook = Native.SetWinEventHook(eventMin, eventMax, IntPtr.Zero, _winEventCallback, 0, 0,
            Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        if (hook != IntPtr.Zero) _eventHooks.Add(hook);
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint eventThread, uint eventTime)
    {
        if (_shuttingDown) return;
        if (eventType < Native.EVENT_OBJECT_DESTROY || idObject == Native.OBJID_WINDOW)
            Interlocked.Exchange(ref _eventPending, 1);
    }

    private void EvaluateWindows()
    {
        if (_shuttingDown) return;

        foreach (var saved in _fixedWindows.Values.ToArray())
        {
            if (!WindowClassifier.TryCapture(saved.Hwnd, out var current) || current.ProcessId != saved.ProcessId)
            {
                _fixedWindows.Remove(saved.Hwnd);
                continue;
            }

            if (current.IsSecondaryFullscreenCandidate)
            {
                ApplyFix(current, saved);
            }
            else
            {
                Restore(saved, restoreOriginalRect: false);
                _fixedWindows.Remove(saved.Hwnd);
            }
        }

        var candidates = new List<WindowSnapshot>();
        Native.EnumWindows((hwnd, _) =>
        {
            // Do not query the tray, GDI+, or SystemEvents windows belonging to us.
            // GetWindowText on another thread in our own process sends WM_GETTEXT.
            if (WindowClassifier.IsAppleMusicTopLevel(hwnd) &&
                WindowClassifier.TryCapture(hwnd, out var candidate) && candidate.IsSecondaryFullscreenCandidate)
                candidates.Add(candidate);
            return true;
        }, IntPtr.Zero);

        foreach (var candidate in candidates)
        {
            if (_fixedWindows.ContainsKey(candidate.Hwnd)) continue;
            var placement = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
            Native.GetWindowPlacement(candidate.Hwnd, ref placement);
            var saved = new SavedWindowState(candidate.Hwnd, candidate.ProcessId, candidate.Style,
                candidate.ExStyle, candidate.WindowRect, placement, candidate.HasFaultyFrame);
            _fixedWindows.Add(candidate.Hwnd, saved);
            ApplyFix(candidate, saved);
        }
    }

    private static void ApplyFix(WindowSnapshot current, SavedWindowState saved)
    {
        if (!WindowRepair.Apply(current)) return;
        if (!saved.ShellMarkedFullscreen)
            saved.ShellMarkedFullscreen = Native.MarkFullscreenWindow(current.Hwnd, true);
    }

    private static void Restore(SavedWindowState saved, bool restoreOriginalRect)
    {
        if (!Native.IsWindow(saved.Hwnd)) return;
        Native.GetWindowThreadProcessId(saved.Hwnd, out var pid);
        if (pid != saved.ProcessId) return;

        Native.MarkFullscreenWindow(saved.Hwnd, false);
        if (!saved.RestoreOriginalWindowState)
        {
            var adoptedInsertAfter = (saved.ExStyle & Native.WS_EX_TOPMOST) != 0
                ? Native.HWND_TOPMOST
                : Native.HWND_NOTOPMOST;
            Native.SetWindowPos(saved.Hwnd, adoptedInsertAfter, 0, 0, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOOWNERZORDER |
                Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED | Native.SWP_ASYNCWINDOWPOS);
            return;
        }

        Native.SetStyle(saved.Hwnd, saved.Style);
        Native.SetExStyle(saved.Hwnd, saved.ExStyle);
        var rect = saved.WindowRect;
        if (!restoreOriginalRect && Native.GetWindowRect(saved.Hwnd, out var currentRect)) rect = currentRect;
        if (restoreOriginalRect)
        {
            var placement = saved.Placement;
            placement.length = Marshal.SizeOf<Native.WINDOWPLACEMENT>();
            Native.SetWindowPlacement(saved.Hwnd, ref placement);
        }
        var insertAfter = (saved.ExStyle & Native.WS_EX_TOPMOST) != 0
            ? Native.HWND_TOPMOST
            : Native.HWND_NOTOPMOST;
        var flags = Native.SWP_NOOWNERZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED | Native.SWP_ASYNCWINDOWPOS;
        if (restoreOriginalRect) flags |= Native.SWP_SHOWWINDOW;
        Native.SetWindowPos(saved.Hwnd, insertAfter, rect.left, rect.top, rect.Width, rect.Height, flags);
    }

    private async void SaveDiagnosticSnapshot()
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AppleMusicFullscreenFix", "Diagnostics");
            var path = Path.Combine(directory, $"diagnostic-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            await _worker.InvokeAsync(() =>
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path, Diagnostic.Capture());
                return path;
            });
            if (!_shuttingDown) _trayIcon.ShowBalloonTip(3000, _text.DiagnosticSaved, path, ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            if (!_shuttingDown) _trayIcon.ShowBalloonTip(3000, _text.DiagnosticSaveFailed, ex.Message, ToolTipIcon.Error);
        }
    }

    private void ToggleStartup()
    {
        try
        {
            StartupManager.SetEnabled(!StartupManager.IsEnabled());
            _startupMenuItem.Checked = StartupManager.IsEnabled();
        }
        catch (Exception ex)
        {
            _startupMenuItem.Checked = StartupManager.IsEnabled();
            _trayIcon.ShowBalloonTip(3000, _text.StartupSettingFailed, ex.Message, ToolTipIcon.Error);
        }
    }

    private async Task RequestExitAsync()
    {
        if (_exitRequested) return;
        _exitRequested = true;
        _shuttingDown = true;
        _worker.RequestStop();
        try { await _worker.Completion; }
        catch (Exception ex)
        {
            _trayIcon.ShowBalloonTip(3000, _text.DiagnosticSaveFailed, ex.Message, ToolTipIcon.Error);
        }
        ExitThread();
    }

    private void StopMonitoring()
    {
        _shuttingDown = true;
        _eventTimer?.Stop();
        _safetyTimer?.Stop();
        foreach (var hook in _eventHooks) Native.UnhookWinEvent(hook);
        foreach (var saved in _fixedWindows.Values.ToArray()) Restore(saved, restoreOriginalRect: true);
        _fixedWindows.Clear();
        _eventTimer?.Dispose();
        _safetyTimer?.Dispose();
    }

    protected override void ExitThreadCore()
    {
        if (_trayIcon.ContextMenuStrip == null) return;
        _shuttingDown = true;
        _worker.RequestStop();
        _trayIcon.Visible = false;
        var icon = _trayIcon.Icon;
        _trayIcon.ContextMenuStrip.Dispose();
        _trayIcon.ContextMenuStrip = null;
        _trayIcon.Dispose();
        icon?.Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ExitThreadCore();
        base.Dispose(disposing);
    }
}
