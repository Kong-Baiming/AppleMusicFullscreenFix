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
        TestBusyWindow();
        TestWorkerIsolation();
        TestEmbeddedIcon();
        TestShutdown();
        Console.WriteLine($"Passed {_checks} regression checks.");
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
