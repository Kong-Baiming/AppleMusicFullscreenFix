namespace AppleMusicFullscreenFix;

// Owns a separate STA and message loop. No cross-process window operation runs
// on the notification-area thread, including restoration and diagnostics.
internal sealed class WindowWorker
{
    private readonly TaskCompletionSource<Control> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _stopRequested;

    internal WindowWorker(Action initialize, Action restore)
    {
        var thread = new Thread(() => Run(initialize, restore))
        {
            Name = "Apple Music window monitor",
            // Keep restoration alive even if WM_QUIT closes the tray message loop.
            IsBackground = false
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    internal Task Completion => _stopped.Task;

    internal async Task<T> InvokeAsync<T>(Func<T> action)
    {
        var dispatcher = await _ready.Task.ConfigureAwait(false);
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Volatile.Read(ref _stopRequested) != 0) throw new ObjectDisposedException(nameof(WindowWorker));
        dispatcher.BeginInvoke((Action)(() =>
        {
            try { result.TrySetResult(action()); }
            catch (Exception ex) { result.TrySetException(ex); }
        }));
        var completed = await Task.WhenAny(result.Task, _stopped.Task).ConfigureAwait(false);
        if (completed != result.Task && !result.Task.IsCompleted)
            throw new ObjectDisposedException(nameof(WindowWorker));
        return await result.Task.ConfigureAwait(false);
    }

    internal void RequestStop()
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) != 0) return;
        _ = PostStopAsync();
    }

    private async Task PostStopAsync()
    {
        try
        {
            var dispatcher = await _ready.Task.ConfigureAwait(false);
            if (!_stopped.Task.IsCompleted)
                dispatcher.BeginInvoke((Action)Application.ExitThread);
        }
        catch (Exception ex) { _stopped.TrySetException(ex); }
    }

    private void Run(Action initialize, Action restore)
    {
        Exception? failure = null;
        try
        {
            using var dispatcher = new Control();
            _ = dispatcher.Handle;
            initialize();
            _ready.TrySetResult(dispatcher);
            Application.Run();
        }
        catch (Exception ex)
        {
            failure = ex;
            _ready.TrySetException(ex);
        }
        finally
        {
            try { restore(); }
            catch (Exception ex) { failure ??= ex; }
            if (failure == null) _stopped.TrySetResult();
            else _stopped.TrySetException(failure);
        }
    }
}
