using AppleMusicFullscreenFix;
using System.Runtime.InteropServices;

internal static class RegressionTests
{
    private static int _checks;
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [STAThread]
    private static void Main()
    {
        Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        TestReportedSnapshot();
        var bounds = Rect(-1920, 0, 0, 1080);
        var repaired = Snapshot(bounds, bounds, Native.WS_VISIBLE, Native.WS_EX_TOPMOST);
        Check(!WindowRepair.Plan(repaired).NeedsUpdate, "An unchanged fullscreen window needs no native writes");

        var framed = repaired with { Style = Native.WS_VISIBLE | Native.FaultyFrameStyleMask, ExStyle = Native.WS_EX_WINDOWEDGE };
        var framePlan = WindowRepair.Plan(framed);
        Check(framePlan.NeedsUpdate && framePlan.Style == Native.WS_VISIBLE && framePlan.ExStyle == 0,
            "Entry removes the faulty frame styles");
        Check(Has(framePlan, Native.SWP_FRAMECHANGED) && !Has(framePlan, Native.SWP_NOZORDER),
            "Entry updates the frame and topmost state together");

        var topmostPlan = WindowRepair.Plan(repaired with { ExStyle = 0 });
        Check(topmostPlan.NeedsUpdate && !Has(topmostPlan, Native.SWP_FRAMECHANGED),
            "Restoring topmost alone never recalculates the frame");
        Check(Has(topmostPlan, Native.SWP_NOMOVE | Native.SWP_NOSIZE),
            "Restoring topmost alone never resizes or moves the player");

        var stylePlan = WindowRepair.Plan(repaired with { Style = Native.WS_VISIBLE | Native.WS_THICKFRAME });
        Check(Has(stylePlan, Native.SWP_FRAMECHANGED | Native.SWP_NOZORDER),
            "A reverted frame is repaired without raising the owner over its popup");

        foreach (var monitor in new[]
        {
            Rect(-1920, 0, 0, 1080), Rect(1920, 0, 3840, 1080), Rect(0, -1200, 1920, 0),
            Rect(0, 1200, 1920, 2280), Rect(-1080, -240, 0, 1680), Rect(-2560, 0, 0, 1600)
        })
        {
            Check(!WindowRepair.Plan(Snapshot(monitor, monitor, Native.WS_VISIBLE, Native.WS_EX_TOPMOST)).NeedsUpdate,
                $"Stable bounds are a no-op at {monitor}");
            var offset = monitor;
            offset.bottom--;
            var resizePlan = WindowRepair.Plan(Snapshot(offset, monitor, Native.WS_VISIBLE, Native.WS_EX_TOPMOST));
            Check(resizePlan.NeedsUpdate && Has(resizePlan, Native.SWP_NOZORDER) &&
                !Has(resizePlan, Native.SWP_FRAMECHANGED) && !Has(resizePlan, Native.SWP_NOSIZE),
                $"Only a real geometry difference is repaired at {monitor}");
        }

        TestNativeMessages();
        TestMaximizedPlayer();
        TestBusyWindow();
        TestWorkerIsolation();
        TestEmbeddedIcon();
        TestShutdown();
        Console.WriteLine($"Passed {_checks} regression checks.");
    }

    private static void TestReportedSnapshot()
    {
        // Relevant fields transcribed from diagnostic-20261114-175107.txt.
        var monitor = Rect(-1920, 242, 0, 1322);
        var player = Snapshot(Rect(-1928, 234, 8, 1330), monitor, 0x15CF0000, 0x100) with
        {
            Hwnd = new IntPtr(0x4A097A), ProcessId = 4832, ProcessName = "AppleMusic",
            Title = "Apple\u00A0Music", ClientRectScreen = Rect(-1920, 265, 0, 1322),
            ExtendedFrameBounds = monitor,
            MonitorInfo = new Native.MONITORINFOEX { rcMonitor = monitor, rcWork = monitor }
        };
        var library = player with { Hwnd = new IntPtr(0x40D3C), Iconic = true };
        var mini = player with
        {
            Hwnd = new IntPtr(0x2808E2), Title = "Mini-lecteur", Cloaked = true,
            Style = 0x14CA0000, ExStyle = 0x180
        };
        Check(player.IsAppleMusicWindow && !player.WindowMatchesMonitor && player.FrameMatchesMonitor,
            "The reported NBSP title and invisible frame borders are recognized");
        Check(!player.IsSecondaryFullscreenCandidate, "Frame equality alone must not match a maximized library");
        Check(WindowClassifier.HasPlayerCompanions(player, new[] { player, library, mini }),
            "The reported minimized library and cloaked MiniPlayer identify the separate player");
        player = player with { HasPlayerCompanions = true };
        Check(player.IsFramedFullscreenCandidate, "The full reported snapshot is repairable");
        var workArea = Rect(-2560, -68, 0, 1460);
        var screen = Rect(-2560, -68, 0, 1532);
        var workAreaPlayer = player with
        {
            WindowRect = Rect(-2571, -79, 11, 1471),
            ExtendedFrameBounds = workArea,
            MonitorInfo = new Native.MONITORINFOEX { rcMonitor = screen, rcWork = workArea }
        };
        Check(workAreaPlayer.IsFramedFullscreenCandidate && !workAreaPlayer.FrameMatchesMonitor &&
            !Has(WindowRepair.Plan(workAreaPlayer), Native.SWP_NOSIZE),
            "Maximized fullscreen player extends from the work area to the entire monitor");
        Check(!(workAreaPlayer with { HasPlayerCompanions = false }).IsSecondaryFullscreenCandidate,
            "A maximized library without player companions is excluded");
        Check(!(workAreaPlayer with { Style = workAreaPlayer.Style & ~Native.WS_MAXIMIZE }).IsSecondaryFullscreenCandidate,
            "Matching the work area without being maximized is insufficient");
        var plan = WindowRepair.Plan(player);
        Check(plan.Style == 0x14000000 && plan.ExStyle == 0 && plan.NeedsUpdate,
            "Repair removes caption, resize frame and maximized state");
        Check(Has(plan, Native.SWP_FRAMECHANGED) && !Has(plan, Native.SWP_NOSIZE),
            "Repair recalculates the frame and sizes to monitor bounds");
        Check(!WindowClassifier.HasPlayerCompanions(player, new[] { mini }), "Missing library fails the guard");
        Check(!WindowClassifier.HasPlayerCompanions(player, new[] { library }), "Missing MiniPlayer fails the guard");
        Check(!WindowClassifier.HasPlayerCompanions(player, new[] { library, mini with { ProcessId = 99 } }),
            "An unrelated process cannot supply a MiniPlayer companion");
        foreach (var rejected in new[]
        {
            player with { HasPlayerCompanions = false }, player with { ExtendedFrameBounds = null },
            player with { ExtendedFrameBounds = default(Native.RECT) },
            player with { ExtendedFrameBounds = Rect(-1920, 242, 0, 1274) },
            player with { MonitorInfo = player.MonitorInfo with { dwFlags = 1 } },
            player with { Visible = false }, player with { Cloaked = true }, player with { Iconic = true },
            player with { ProcessName = "OtherApp" }, player with { ClassName = "OtherClass" },
            player with { Title = "Apple Music Settings" },
            player with { Title = "Mini-lecteur" }
        }) Check(!rejected.IsSecondaryFullscreenCandidate, "Non-player, inactive and ambiguous windows are excluded");
        Check(WindowClassifier.IsPlayerTitle("Apple Music") && WindowClassifier.IsPlayerTitle("APPLE\u00A0MUSIC"),
            "Both ordinary and NBSP captions work");
        Check(!WindowClassifier.IsPlayerTitle("AppleMusic") && !WindowClassifier.IsPlayerTitle("Apple  Music"),
            "Title matching is not broadened to unrelated captions");
        var repaired = player with
        {
            Style = plan.Style, ExStyle = Native.WS_EX_TOPMOST, WindowRect = monitor,
            ClientRectScreen = monitor, ExtendedFrameBounds = monitor, HasPlayerCompanions = false
        };
        Check(repaired.IsSecondaryFullscreenCandidate && !WindowRepair.Plan(repaired).NeedsUpdate,
            "Repaired player remains stable without repeating frame writes");
        Check(!player.Title.Equals("Apple Music", StringComparison.OrdinalIgnoreCase) && !player.WindowMatchesMonitor,
            "The original v1.1.2 predicate rejects the reporter snapshot for both independent reasons");
        Check((player with { WindowRect = monitor }).IsSecondaryFullscreenCandidate,
            "NBSP titles also work on the existing exact-outer-bounds path");
        foreach (var target in new[] { Rect(1920, 0, 3840, 1080), Rect(0, -1080, 1920, 0), Rect(0, 1080, 1920, 2160) })
        foreach (var padding in new[] { 8, 10, 12, 16 })
        {
            var moved = player with
            {
                WindowRect = Rect(target.left - padding, target.top - padding, target.right + padding, target.bottom + padding),
                ExtendedFrameBounds = target, MonitorInfo = player.MonitorInfo with { rcMonitor = target, rcWork = target }
            };
            Check(moved.IsSecondaryFullscreenCandidate && !Has(WindowRepair.Plan(moved), Native.SWP_NOSIZE),
                "Frame matching uses monitor bounds without a fixed position or DPI border width");
        }
    }

    private static void TestMaximizedPlayer()
    {
        using var window = new ObservedForm { ShowInTaskbar = false };
        window.Show();
        window.WindowState = FormWindowState.Maximized;
        Application.DoEvents();
        Check(WindowClassifier.TryCapture(window.Handle, out var original) && Native.IsZoomed(window.Handle),
            "Create a real maximized native window");
        var placement = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(window.Handle, ref placement);
        var bounds = original.ExtendedFrameBounds ?? original.WindowRect;
        Check(WindowRepair.Apply(original with { MonitorInfo = original.MonitorInfo with { rcMonitor = bounds } }),
            "Apply fullscreen repair to a maximized native window");
        Application.DoEvents();
        Check(WindowClassifier.TryCapture(window.Handle, out var repaired) && !Native.IsZoomed(window.Handle) &&
            repaired.WindowRect.Equals(bounds) && repaired.ClientRectScreen.Equals(bounds) && !repaired.HasFaultyFrame,
            "Repair clears maximization and makes client and outer bounds exact");
        // Exercise the production restoration path, not a copy of its native calls.
        var savedType = typeof(FixApplicationContext).GetNestedType("SavedWindowState",
            System.Reflection.BindingFlags.NonPublic)!;
        var saved = Activator.CreateInstance(savedType,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
            null, new object[] { original.Hwnd, original.ProcessId, original.Style, original.ExStyle,
                original.WindowRect, placement, true }, null);
        typeof(FixApplicationContext).GetMethod("Restore", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static)!.Invoke(null, new[] { saved, (object)true });
        Application.DoEvents();
        Check(Native.IsZoomed(window.Handle) && Native.GetStyle(window.Handle) == original.Style &&
            Native.GetExStyle(window.Handle) == original.ExStyle &&
            WindowClassifier.TryCapture(window.Handle, out var restored) && restored.WindowRect.Equals(original.WindowRect),
            "Saved maximized state and styles can be restored exactly");
        window.Close();
    }

    private static void TestNativeMessages()
    {
        using var window = new ObservedForm { Text = "Fullscreen repair regression test", ShowInTaskbar = false };
        window.Show();
        Application.DoEvents();
        Check(WindowClassifier.TryCapture(window.Handle, out var captured), "Capture the native test window");
        var state = captured with { MonitorInfo = captured.MonitorInfo with { rcMonitor = captured.WindowRect } };
        Check(WindowRepair.Apply(state), "Initial repair succeeds");
        Check(WindowClassifier.TryCapture(window.Handle, out captured), "Capture the repaired test window");
        Check((captured.ExStyle & Native.WS_EX_TOPMOST) != 0 && !captured.HasFaultyFrame,
            "Initial native repair removes the frame and keeps taskbar protection");
        state = captured with { MonitorInfo = captured.MonitorInfo with { rcMonitor = captured.WindowRect } };
        using var menu = new ContextMenuStrip();
        menu.Items.Add("Keep this popup open");
        menu.Show(window, new Point(20, 20));
        Application.DoEvents();
        window.WindowPositionMessages = 0;
        window.FrameCalculationMessages = 0;
        for (var i = 0; i < 50; i++) Check(WindowRepair.Apply(state), "Repeated check succeeds");
        Application.DoEvents();
        Check(window.WindowPositionMessages == 0 && window.FrameCalculationMessages == 0,
            "Fifty checks send no WM_WINDOWPOSCHANGED or WM_NCCALCSIZE");
        Check(menu.Visible, "The owned popup survives repeated checks");
        menu.Close();

        Native.SetStyle(window.Handle, captured.Style | Native.WS_THICKFRAME);
        Check(WindowClassifier.TryCapture(window.Handle, out var reverted), "Capture a frame reverted by the app");
        reverted = reverted with { MonitorInfo = reverted.MonitorInfo with { rcMonitor = reverted.WindowRect } };
        Check(WindowRepair.Apply(reverted) && (Native.GetStyle(window.Handle) & Native.WS_THICKFRAME) == 0,
            "A genuine style regression is repaired");
        window.Close();
    }

    private sealed class ObservedForm : Form
    {
        internal int WindowPositionMessages;
        internal int FrameCalculationMessages;
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x47) WindowPositionMessages++;
            if (message.Msg == 0x83) FrameCalculationMessages++;
            base.WndProc(ref message);
        }
    }

    private static void TestBusyWindow()
    {
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        WindowSnapshot snapshot = default;
        var thread = new Thread(() =>
        {
            using var window = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false };
            window.Show();
            Native.SetStyle(window.Handle, Native.GetStyle(window.Handle) & ~Native.FaultyFrameStyleMask);
            Native.SetExStyle(window.Handle, Native.GetExStyle(window.Handle) & ~Native.FaultyFrameExStyleMask);
            if (!WindowClassifier.TryCapture(window.Handle, out snapshot)) throw new InvalidOperationException("Capture failed");
            ready.Set();
            // Managed STA waits can dispatch sent messages. Use a native wait to
            // genuinely stop processing WM_STYLECHANGING and WM_WINDOWPOSCHANGING.
            WaitForSingleObject(release.WaitHandle.SafeWaitHandle.DangerousGetHandle(), uint.MaxValue);
            Application.DoEvents();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(5000)) throw new InvalidOperationException("Busy test window did not start");
        try
        {
            // The target UI thread deliberately does not pump messages. A synchronous
            // SetWindowPos would block the caller and make a tray menu unresponsive.
            snapshot = snapshot with { MonitorInfo = snapshot.MonitorInfo with { rcMonitor = snapshot.WindowRect } };
            var call = Task.Run(() => WindowRepair.Apply(snapshot));
            Check(call.Wait(2000) && call.Result, "A busy target cannot block a topmost repair");
        }
        finally
        {
            release.Set();
            thread.Join(5000);
        }
    }

    private static void TestWorkerIsolation()
    {
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        WindowSnapshot snapshot = default;
        var target = new Thread(() =>
        {
            using var window = new Form { ShowInTaskbar = false };
            window.Show();
            WindowClassifier.TryCapture(window.Handle, out snapshot);
            ready.Set();
            WaitForSingleObject(release.WaitHandle.SafeWaitHandle.DangerousGetHandle(), uint.MaxValue);
            Application.DoEvents();
        }) { IsBackground = true };
        target.SetApartmentState(ApartmentState.STA);
        target.Start();
        if (!ready.Wait(5000)) throw new InvalidOperationException("Blocked target did not start");
        var restored = false;
        var worker = new WindowWorker(() => { }, () => restored = true);
        try
        {
            snapshot = snapshot with { MonitorInfo = snapshot.MonitorInfo with { rcMonitor = snapshot.WindowRect } };
            var repair = worker.InvokeAsync(() => WindowRepair.Apply(snapshot));
            Check(!repair.Wait(300), "A truly unresponsive target blocks style repair, even with asynchronous positioning");
            using var trayOwner = new Form { ShowInTaskbar = false };
            trayOwner.Show();
            using var menu = new ContextMenuStrip();
            var clicked = false;
            var item = menu.Items.Add("Exit");
            item.Click += (_, _) => clicked = true;
            menu.Show(trayOwner, new Point(20, 20));
            var ticks = 0;
            using var timer = new System.Windows.Forms.Timer { Interval = 20 };
            timer.Tick += (_, _) => ticks++;
            timer.Start();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 300) { Application.DoEvents(); Thread.Sleep(5); }
            var visibleBeforeClick = menu.Visible;
            item.PerformClick();
            Check(visibleBeforeClick && clicked && ticks > 0, "The tray paints, receives clicks and pumps timers while repair is blocked");
            Check(!WindowClassifier.IsAppleMusicTopLevel(trayOwner.Handle), "Monitoring excludes the utility's own windows before reading captions");
            worker.RequestStop();
            Check(!worker.Completion.IsCompleted, "Shutdown does not abandon pending restoration");
            menu.Close();
        }
        finally
        {
            release.Set();
            worker.RequestStop();
            Check(worker.Completion.Wait(5000) && restored, "Worker shutdown restores state after the target resumes");
            target.Join(5000);
        }
    }

    private static void TestEmbeddedIcon()
    {
        using var stream = typeof(FixApplicationContext).Assembly.GetManifestResourceStream("AppleMusicFullscreenFix.app-icon.ico");
        Check(stream != null, "The tray icon is embedded rather than extracted from a dotnet host");
        using var icon = new Icon(stream!);
        Check(icon.Width > 0 && icon.Height > 0, "The embedded tray icon can be loaded");
    }

    private static WindowSnapshot Snapshot(Native.RECT window, Native.RECT monitor, uint style, uint exStyle) =>
        new(IntPtr.Zero, 0, style, exStyle, window, window, IntPtr.Zero,
            new Native.MONITORINFOEX { rcMonitor = monitor }, true, false, false, "Apple Music", "WinUIDesktopWin32WindowClass");

    private static void TestShutdown()
    {
        using var context = new FixApplicationContext();
        var exitCount = 0;
        context.ThreadExit += (_, _) => exitCount++;
        ((IDisposable)context).Dispose();
        Check(exitCount == 1, "IDisposable shutdown runs the window restoration path");
        ((IDisposable)context).Dispose();
        Check(exitCount == 1, "Repeated disposal does not repeat restoration");
    }

    private static Native.RECT Rect(int left, int top, int right, int bottom) => new() { left = left, top = top, right = right, bottom = bottom };
    private static bool Has(WindowRepairPlan plan, uint flags) => (plan.PositionFlags & flags) == flags;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }
}
