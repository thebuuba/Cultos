using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Culto.Core;

namespace Culto.Desktop.Projection;

// The native plugin runs in an isolated, windowless process. It never attaches
// to an installed/running OBS, changes its scenes, or opens a projector window.
internal sealed class ObsMoveTransitionClient : IDisposable
{
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private readonly object _stopGate = new();
    private NamedPipeServerStream? _pipe;
    private ObsMoveProtocol? _protocol;
    private Process? _worker;
    private SharedVideoFrame? _outputMap;
    private int _width, _height;
    private volatile bool _disposed;
    private string? _lastWorkerError;
    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "MoveHost", "Culto.MoveHost.exe");
    private static string RuntimePath => Path.Combine(AppContext.BaseDirectory, "Runtime", "ObsMove");
    public static bool IsAvailable => File.Exists(WorkerPath)
        && File.Exists(Path.Combine(RuntimePath, "bin", "64bit", "obs.dll"))
        && File.Exists(Path.Combine(RuntimePath, "obs-plugins", "64bit", "move-transition.dll"));

    public Task RenderAsync(string outgoing, string incoming, int width, int height, int milliseconds,
        Action<byte[]> onFrame, CancellationToken cancellationToken, MoveOptions? move = null)
    {
        byte[]? copy = null;
        return RenderToMailboxAsync(outgoing, incoming, width, height, milliseconds, map =>
        {
            copy ??= new byte[map.ByteCount];
            if (map.TryRead(copy)) onFrame(copy);
        }, cancellationToken, move);
    }

    public async Task RenderToMailboxAsync(string outgoing, string incoming, int width, int height, int milliseconds,
        Action<SharedVideoFrame> onFrameReady, CancellationToken cancellationToken, MoveOptions? move = null)
    {
        await _requestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(30_000L + milliseconds));
            var token = timeout.Token;
            await EnsureConnected(width, height, token).ConfigureAwait(false);
            var outputMap = _outputMap!;
            var command = new ObsMoveCommand(outgoing, incoming, milliseconds, move?.Normalize(), outputMap.MapName);
            await _protocol!.WriteAsync(ObsMoveMessageType.Command, ObsMoveProtocol.EncodeCommand(command), token).ConfigureAwait(false);
            var frameLength = ObsMoveProtocol.FrameByteCount(width, height);
            var receivedFrame = false;
            try
            {
                while (true)
                {
                    var message = await _protocol.ReadAsync(token).ConfigureAwait(false)
                        ?? throw new IOException("El motor Move se cerró. " + _lastWorkerError);
                    switch (message.Type)
                    {
                        case ObsMoveMessageType.FrameReady:
                            receivedFrame = true;
                            onFrameReady(outputMap);
                            break;
                        case ObsMoveMessageType.Frame:
                            if (message.Payload.Length != frameLength) throw new InvalidDataException("Move entregó un fotograma de tamaño incorrecto.");
                            receivedFrame = true;
                            outputMap.Write(message.Payload);
                            onFrameReady(outputMap);
                            break;
                        case ObsMoveMessageType.Complete:
                            if (!receivedFrame) throw new InvalidDataException("Move terminó sin entregar imagen.");
                            return;
                        case ObsMoveMessageType.Error:
                            throw new InvalidOperationException(Encoding.UTF8.GetString(message.Payload));
                        default: throw new InvalidDataException("Respuesta inesperada del motor Move.");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !_disposed)
            {
                if (!await TryDrainCancellationAsync().ConfigureAwait(false)) StopWorker();
                throw;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { StopWorker(); throw; }
        finally { _requestLock.Release(); }
    }

    private async Task<bool> TryDrainCancellationAsync()
    {
        if (_protocol is null || _pipe?.IsConnected != true || _worker is not { HasExited: false }) return false;
        try
        {
            using var drainTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
            await _protocol.WriteAsync(ObsMoveMessageType.Cancel, ReadOnlyMemory<byte>.Empty, drainTimeout.Token).ConfigureAwait(false);
            while (true)
            {
                var message = await _protocol.ReadAsync(drainTimeout.Token).ConfigureAwait(false);
                if (message is null) return false;
                if (message.Type is ObsMoveMessageType.Cancel or ObsMoveMessageType.Complete or ObsMoveMessageType.Error) return true;
            }
        }
        catch { return false; }
    }

    private async Task EnsureConnected(int width, int height, CancellationToken token)
    {
        if (_worker is { HasExited: false } && _pipe?.IsConnected == true && _outputMap is not null && _width == width && _height == height) return;
        StopWorker();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsAvailable) throw new FileNotFoundException("Falta el motor OBS/Move incluido en la distribución del programa.");
        _ = ObsMoveProtocol.FrameByteCount(width, height);
        var outputMap = SharedVideoFrame.CreateOutputReader(width, height);
        var pipeName = "CultoMove-" + Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(WorkerPath)
        {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(WorkerPath)!
        };
        foreach (var argument in new[] { "--pipe", pipeName, "--runtime", RuntimePath, "--width", width.ToString(), "--height", height.ToString() })
            start.ArgumentList.Add(argument);
        Process process;
        lock (_stopGate)
        {
            if (_disposed) { pipe.Dispose(); outputMap.Dispose(); throw new ObjectDisposedException(nameof(ObsMoveTransitionClient)); }
            _lastWorkerError = null;
            _outputMap = outputMap;
            _pipe = pipe;
            process = _worker = Process.Start(start) ?? throw new IOException("No se pudo iniciar el motor Move.");
            ChildProcessJob.Attach(process);
        }
        _ = DrainErrors(process);
        await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
        var protocol = new ObsMoveProtocol(pipe);
        lock (_stopGate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ObsMoveTransitionClient));
            _protocol = protocol;
        }
        var ready = await protocol.ReadAsync(token).ConfigureAwait(false);
        if (ready?.Type == ObsMoveMessageType.Error) throw new InvalidOperationException(Encoding.UTF8.GetString(ready.Payload));
        if (ready?.Type != ObsMoveMessageType.Ready) throw new IOException("El complemento Move no confirmó su inicio.");
        _width = width; _height = height;
    }

    private async Task DrainErrors(Process process)
    {
        try
        {
            while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
                if (ReferenceEquals(_worker, process)) _lastWorkerError = line.Length <= 512 ? line : line[..512];
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private void StopWorker()
    {
        NamedPipeServerStream? pipe;
        SharedVideoFrame? outputMap;
        Process? process;
        lock (_stopGate)
        {
            _protocol = null;
            pipe = _pipe; _pipe = null;
            outputMap = _outputMap; _outputMap = null;
            process = _worker; _worker = null;
        }
        pipe?.Dispose();
        outputMap?.Dispose();
        if (process is null) return;
        try { if (!process.HasExited) process.Kill(entireProcessTree: false); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { process.Dispose(); }
    }
    public void Dispose() { _disposed = true; StopWorker(); }
}
