using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Culto.Core;

namespace Culto.Desktop.Projection;

// A private windowless worker holds OBS/WGC. No OBS installation or external
// projector window is needed, and only the explicitly selected HWND is captured.
internal sealed class ObsWindowCaptureClient : IDisposable
{
    private static string DefaultWorker => Path.Combine(AppContext.BaseDirectory, "MoveHost", "Culto.MoveHost.exe");
    private static string DefaultRuntime => Path.Combine(AppContext.BaseDirectory, "Runtime", "ObsMove");
    private readonly string _workerPath, _runtimePath;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _gate = new();
    private Process? _worker;
    private NamedPipeServerStream? _pipe;
    private ObsMoveProtocol? _protocol;
    private Action<byte[]>? _onFrame;
    private byte[]? _latestFrame;
    private long _lastFrameTick;
    private int _refreshCount;
    private string? _lastWorkerError;
    private bool _disposed, _running;
    internal int ActiveWidth { get; private set; }
    internal int ActiveHeight { get; private set; }
    internal WindowCaptureOptions? ActiveSource { get; private set; }
    internal bool IsRunning { get { lock (_gate) return _running && !_disposed; } }
    internal long LastFrameTick => Interlocked.Read(ref _lastFrameTick);

    private static readonly object StandbyGate = new();
    private static StandbyWorker? _standby;

    private sealed record ReadyWorker(Process Process, NamedPipeServerStream Pipe, ObsMoveProtocol Protocol, Task ErrorDrain);

    private sealed class StandbyWorker : IDisposable
    {
        public readonly string WorkerPath, RuntimePath;
        public readonly int Width, Height;
        public readonly CancellationTokenSource Lifetime = new();
        private readonly object _stateGate = new();
        private Process? _process;
        private NamedPipeServerStream? _pipe;
        private string? _lastError;
        private bool _claimed, _disposed;
        public Task<ReadyWorker> ReadyTask { get; }

        public StandbyWorker(string workerPath, string runtimePath, int width, int height)
        {
            WorkerPath = workerPath; RuntimePath = runtimePath; Width = width; Height = height;
            ReadyTask = StartAsync();
        }

        public bool TryClaim()
        {
            lock (_stateGate)
            {
                if (_claimed || _disposed) return false;
                if (ReadyTask.IsFaulted || ReadyTask.IsCanceled) return false;
                if (_process is { HasExited: true }) return false;
                _claimed = true;
                return true;
            }
        }

        public string? LastError => Volatile.Read(ref _lastError);

        private async Task<ReadyWorker> StartAsync()
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(20));
            string pipeName = "CultoCapture-" + Guid.NewGuid().ToString("N");
            var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var start = new ProcessStartInfo(WorkerPath)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(WorkerPath)!
            };
            foreach (var argument in new[] { "--pipe", pipeName, "--runtime", RuntimePath,
                "--width", Width.ToString(), "--height", Height.ToString(), "--capture-window" })
                start.ArgumentList.Add(argument);
            Process process;
            lock (_stateGate)
            {
                if (_disposed) { pipe.Dispose(); throw new OperationCanceledException(Lifetime.Token); }
                _pipe = pipe;
                process = _process = Process.Start(start) ?? throw new IOException("No se pudo iniciar la captura de ventana.");
                ChildProcessJob.Attach(process);
            }
            var drain = DrainAsync(process);
            try
            {
                await pipe.WaitForConnectionAsync(startup.Token).ConfigureAwait(false);
                var protocol = new ObsMoveProtocol(pipe);
                var ready = await protocol.ReadAsync(startup.Token).ConfigureAwait(false);
                ThrowWorkerError(ready);
                if (ready?.Type != ObsMoveMessageType.Ready) throw new IOException("El motor de captura no confirmó su inicio.");
                return new ReadyWorker(process, pipe, protocol, drain);
            }
            catch
            {
                KillUnclaimed();
                throw;
            }
        }

        private async Task DrainAsync(Process process)
        {
            try
            {
                while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
                    Volatile.Write(ref _lastError, line.Length <= 512 ? line : line[..512]);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { }
        }

        private void KillUnclaimed()
        {
            Process? process;
            NamedPipeServerStream? pipe;
            lock (_stateGate)
            {
                if (_claimed) return;
                pipe = _pipe; _pipe = null;
                process = _process; _process = null;
            }
            try { pipe?.Dispose(); } catch { }
            if (process is null) return;
            try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }

        public void ForceDispose()
        {
            Process? process;
            NamedPipeServerStream? pipe;
            lock (_stateGate)
            {
                _disposed = true;
                pipe = _pipe; _pipe = null;
                process = _process; _process = null;
            }
            Lifetime.Cancel();
            try { pipe?.Dispose(); } catch { }
            if (process is null) return;
            try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }

        public void Dispose()
        {
            lock (_stateGate)
            {
                if (_disposed) return;
                _disposed = true;
                if (_claimed) return;
            }
            Lifetime.Cancel();
            KillUnclaimed();
        }
    }

    public static void WarmStandby(int width = 1920, int height = 1080)
    {
        if (!IsAvailable) return;
        StandbyWorker? stale = null;
        lock (StandbyGate)
        {
            if (_standby is { } existing && existing.Width == width && existing.Height == height
                && !existing.ReadyTask.IsFaulted && !existing.ReadyTask.IsCanceled)
                return;
            stale = _standby;
            _standby = new StandbyWorker(DefaultWorker, DefaultRuntime, width, height);
        }
        stale?.Dispose();
    }

    public static void DisposeStandby()
    {
        StandbyWorker? existing;
        lock (StandbyGate) { existing = _standby; _standby = null; }
        existing?.Dispose();
    }

    private static StandbyWorker? TryTakeStandby(string workerPath, string runtimePath, int width, int height)
    {
        lock (StandbyGate)
        {
            if (_standby is not { } candidate) return null;
            if (!string.Equals(candidate.WorkerPath, workerPath, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(candidate.RuntimePath, runtimePath, StringComparison.OrdinalIgnoreCase)
                || candidate.Width != width || candidate.Height != height)
                return null;
            if (!candidate.TryClaim())
            {
                _standby = null;
                candidate.Dispose();
                return null;
            }
            _standby = null;
            return candidate;
        }
    }

    public ObsWindowCaptureClient(string? workerPath = null, string? runtimePath = null)
    { _workerPath = workerPath ?? DefaultWorker; _runtimePath = runtimePath ?? DefaultRuntime; }
    public static bool IsAvailable => Available(DefaultWorker, DefaultRuntime);
    private static bool Available(string worker, string runtime) => File.Exists(worker)
        && File.Exists(Path.Combine(runtime, "bin", "64bit", "obs.dll"))
        && File.Exists(Path.Combine(runtime, "bin", "64bit", "libobs-winrt.dll"));

    internal void SetFrameCallback(Action<byte[]> onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        Volatile.Write(ref _onFrame, onFrame);
    }

    internal byte[]? TryCopyLatestFrame(int expectedBytes)
    {
        var current = Volatile.Read(ref _latestFrame);
        if (current is null || current.Length != expectedBytes) return null;
        var copy = new byte[expectedBytes];
        Buffer.BlockCopy(current, 0, copy, 0, expectedBytes);
        return copy;
    }

    public async Task CaptureAsync(WindowCaptureOptions source, int width, int height,
        Action<byte[]> onFrame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onFrame);
        source.ValidateTarget();
        int frameBytes = ObsMoveProtocol.FrameByteCount(width, height);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_running) throw new InvalidOperationException("Esta captura ya está activa.");
            _running = true;
            ActiveWidth = width;
            ActiveHeight = height;
            ActiveSource = source;
        }
        Volatile.Write(ref _onFrame, onFrame);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        try
        {
            if (!Available(_workerPath, _runtimePath))
                throw new FileNotFoundException("Falta el motor de captura incluido en la distribución del programa.");
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(20));

            ObsMoveProtocol protocol;
            StandbyWorker? standby = TryTakeStandby(_workerPath, _runtimePath, width, height);
            if (standby is not null)
            {
                ReadyWorker? readyWorker = null;
                try
                {
                    readyWorker = await standby.ReadyTask.WaitAsync(startup.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Standby failed or caller cancelled before adoption; clean up worker cleanly.
                    standby.ForceDispose();
                    if (lifetime.IsCancellationRequested) throw;
                    standby = null;
                }
                if (readyWorker is not null)
                {
                    lock (_gate)
                    {
                        if (_disposed)
                        {
                            try { readyWorker.Pipe.Dispose(); } catch { }
                            try { if (!readyWorker.Process.HasExited) readyWorker.Process.Kill(entireProcessTree: false); } catch { }
                            readyWorker.Process.Dispose();
                            throw new OperationCanceledException(lifetime.Token);
                        }
                        _pipe = readyWorker.Pipe;
                        _worker = readyWorker.Process;
                        _lastWorkerError = standby?.LastError;
                    }
                    protocol = readyWorker.Protocol;
                }
                else
                {
                    protocol = await StartFreshWorkerAsync(width, height, startup.Token).ConfigureAwait(false);
                }
            }
            else
            {
                protocol = await StartFreshWorkerAsync(width, height, startup.Token).ConfigureAwait(false);
            }

            await protocol.WriteAsync(ObsMoveMessageType.Command, ObsCaptureCommand.Encode(new(source)), startup.Token).ConfigureAwait(false);
            lock(_gate)_protocol=protocol;
            // 3-slot ring buffer eliminates ~250 MB/s of LOH allocations while keeping producer, pending slot, and UI consumer isolated.
            var ring = new[] { new byte[frameBytes], new byte[frameBytes], new byte[frameBytes] };
            var slot = 0;
            while (true)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var buffer = ring[slot];
                var message = await protocol.ReadAsync(buffer, deadline.Token).ConfigureAwait(false);
                ThrowWorkerError(message);
                if(message?.Type==ObsMoveMessageType.CaptureRefreshed){Interlocked.Increment(ref _refreshCount);continue;}
                if (message is null) throw new IOException("La captura se cerró. " + _lastWorkerError);
                if (message.Type != ObsMoveMessageType.Frame || message.Payload.Length != frameBytes)
                    throw new InvalidDataException("El motor de captura entregó una imagen incorrecta.");
                lifetime.Token.ThrowIfCancellationRequested();
                Volatile.Write(ref _latestFrame, message.Payload);
                Interlocked.Exchange(ref _lastFrameTick, Environment.TickCount64);
                slot = (slot + 1) % ring.Length;
                Volatile.Read(ref _onFrame)?.Invoke(message.Payload);
            }
        }
        catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
        { throw new TimeoutException("La captura no entregó imagen a tiempo. Comprueba que la ventana esté abierta y sin minimizar."); }
        finally { StopWorker(); lock (_gate) _running = false; }
    }

    private async Task<ObsMoveProtocol> StartFreshWorkerAsync(int width, int height, CancellationToken startupToken)
    {
        string pipeName = "CultoCapture-" + Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(_workerPath)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(_workerPath)!
        };
        foreach (var argument in new[] { "--pipe", pipeName, "--runtime", _runtimePath,
            "--width", width.ToString(), "--height", height.ToString(), "--capture-window" })
            start.ArgumentList.Add(argument);
        Process process;
        lock (_gate)
        {
            if (_disposed) { pipe.Dispose(); throw new OperationCanceledException(startupToken); }
            _pipe = pipe;
            process = _worker = Process.Start(start) ?? throw new IOException("No se pudo iniciar la captura de ventana.");
            ChildProcessJob.Attach(process);
        }
        _ = DrainErrors(process);
        await pipe.WaitForConnectionAsync(startupToken).ConfigureAwait(false);
        var protocol = new ObsMoveProtocol(pipe);
        var ready = await protocol.ReadAsync(startupToken).ConfigureAwait(false);
        ThrowWorkerError(ready);
        if (ready?.Type != ObsMoveMessageType.Ready) throw new IOException("El motor de captura no confirmó su inicio.");
        return protocol;
    }

    private static void ThrowWorkerError(ObsMoveMessage? message)
    {
        if (message?.Type == ObsMoveMessageType.Error)
            throw new InvalidOperationException(Encoding.UTF8.GetString(message.Payload));
    }

    public async Task RefreshAsync()
    {
        ObsMoveProtocol? protocol;
        lock(_gate)protocol=_disposed ? null : _protocol;
        if(protocol is null)return;
        try { await protocol.WriteAsync(ObsMoveMessageType.RefreshCapture,ReadOnlyMemory<byte>.Empty,_lifetime.Token).ConfigureAwait(false); }
        catch(Exception error) when(error is IOException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task DrainErrors(Process process)
    {
        try
        {
            while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
                _lastWorkerError = line.Length <= 512 ? line : line[..512];
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private void StopWorker()
    {
        Process? process;
        lock (_gate) { _protocol=null; _pipe?.Dispose(); _pipe = null; process = _worker; _worker = null; }
        if (process is null) return;
        try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { process.Dispose(); }
    }

    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _lifetime.Cancel(); StopWorker();
    }
}
