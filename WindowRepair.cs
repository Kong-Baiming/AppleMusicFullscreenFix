namespace AppleMusicFullscreenFix;

internal readonly record struct WindowRepairPlan(uint Style, uint ExStyle, uint PositionFlags, bool NeedsUpdate);

internal static class WindowRepair
{
    internal static WindowRepairPlan Plan(WindowSnapshot current)
    {
        var style = current.Style & ~(Native.FaultyFrameStyleMask | Native.WS_MAXIMIZE);
        var exStyle = current.ExStyle & ~Native.FaultyFrameExStyleMask;
        var frameChanged = style != current.Style || exStyle != current.ExStyle;
        var boundsChanged = !current.WindowRect.Equals(current.MonitorInfo.rcMonitor);
        var needsTopmost = (current.ExStyle & Native.WS_EX_TOPMOST) == 0;

        var flags = Native.SWP_NOOWNERZORDER | Native.SWP_NOACTIVATE | Native.SWP_ASYNCWINDOWPOS;
        if (frameChanged) flags |= Native.SWP_FRAMECHANGED;
        if (!boundsChanged) flags |= Native.SWP_NOMOVE | Native.SWP_NOSIZE;
        if (!needsTopmost) flags |= Native.SWP_NOZORDER;

        return new WindowRepairPlan(style, exStyle, flags, frameChanged || boundsChanged || needsTopmost);
    }

    internal static bool Apply(WindowSnapshot current)
    {
        var plan = Plan(current);
        // Repositioning an unchanged WinUI owner can cover its flyouts. A check must be a no-op
        // once the frame, monitor bounds and topmost state are already correct.
        if (!plan.NeedsUpdate) return true;

        if (current.Style != plan.Style) Native.SetStyle(current.Hwnd, plan.Style);
        if (current.ExStyle != plan.ExStyle) Native.SetExStyle(current.Hwnd, plan.ExStyle);
        var monitor = current.MonitorInfo.rcMonitor;
        return Native.SetWindowPos(current.Hwnd, Native.HWND_TOPMOST,
            monitor.left, monitor.top, monitor.Width, monitor.Height, plan.PositionFlags);
    }
}
