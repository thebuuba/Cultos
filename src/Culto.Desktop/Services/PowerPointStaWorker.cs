using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Culto.Desktop.Services;

/// <summary>
/// Hosts a persistent, message-pumping STA thread for out-of-process PowerPoint COM automation.
/// Keeping this STA apartment alive ensures COM proxies remain valid for cross-apartment callers
/// while keeping slow PowerPoint startup/open/start/export calls completely off the WPF UI thread.
/// </summary>
internal static class PowerPointStaWorker
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;
    private static Thread? _thread;
    private static bool _shuttingDown;

    private static Dispatcher EnsureDispatcher()
    {
        lock (Gate)
        {
            if (_dispatcher is { HasShutdownStarted: false, HasShutdownFinished: false } && _thread is { IsAlive: true })
                return _dispatcher;

            _shuttingDown = false;
            using var ready = new ManualResetEventSlim(false);
            Dispatcher? created = null;

            var thread = new Thread(() =>
            {
                created = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            })
            {
                IsBackground = true,
                Name = "Luxon PowerPoint COM STA"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();

            _thread = thread;
            _dispatcher = created!;
            return _dispatcher;
        }
    }

    public static Task RunAsync(Action action, CancellationToken cancellationToken = default) =>
        RunAsync(() => { action(); return true; }, cancellationToken);

    public static Task<T> RunAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        var dispatcher = EnsureDispatcher();
        if (dispatcher.CheckAccess())
        {
            try { return Task.FromResult(func()); }
            catch (Exception ex) { return Task.FromException<T>(ex); }
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
        {
            if (cancellationToken.IsCancellationRequested || _shuttingDown)
            {
                tcs.TrySetCanceled(cancellationToken);
                return;
            }
            try { tcs.TrySetResult(func()); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        }));
        return tcs.Task;
    }

    public static void Shutdown()
    {
        Dispatcher? dispatcher;
        Thread? thread;
        lock (Gate)
        {
            _shuttingDown = true;
            dispatcher = _dispatcher;
            thread = _thread;
            _dispatcher = null;
            _thread = null;
        }
        if (dispatcher is { HasShutdownStarted: false })
        {
            try { dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); } catch { }
        }
        if (thread is { IsAlive: true } && thread != Thread.CurrentThread)
        {
            try { thread.Join(500); } catch { }
        }
    }
}
