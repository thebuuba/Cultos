using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Culto.Core;

namespace Culto.Desktop.Projection;

internal sealed class ObsLiveMoveClient : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stopGate = new();
    private NamedPipeServerStream? _pipe;
    private ObsMoveProtocol? _protocol;
    private Process? _worker;
    private SharedVideoFrame? _outputMap;
    private int _width, _height;
    private volatile bool _disposed;
    private string? _error;

    public void WarmUp(int width, int height)
    {
        if (_disposed || width <= 0 || height <= 0 || !ObsMoveTransitionClient.IsAvailable) return;
        _ = Task.Run(async () =>
        {
            if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
            try
            {
                if (_disposed) return;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await Connect(width, height, timeout.Token).ConfigureAwait(false);
            }
            catch { Stop(); }
            finally { _gate.Release(); }
        });
    }

    public Task RenderAsync(ObsLiveMoveCommand command, Action<byte[]> onFrame, CancellationToken cancellation)
    {
        byte[]? copy = null;
        return RenderToMailboxAsync(command, map =>
        {
            copy ??= new byte[map.ByteCount];
            if (map.TryRead(copy)) onFrame(copy);
        }, cancellation);
    }

    public async Task RenderToMailboxAsync(ObsLiveMoveCommand command, Action<SharedVideoFrame> onFrameReady, CancellationToken cancellation)
    {
        await _gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(30000L + command.DurationMilliseconds));
            var token = timeout.Token;
            await Connect(command.Width, command.Height, token).ConfigureAwait(false);
            var outputMap = _outputMap!;
            var wireCommand = command with { OutputMapName = outputMap.MapName };
            await _protocol!.WriteAsync(ObsMoveMessageType.Command, ObsLiveMoveCommand.Encode(wireCommand), token).ConfigureAwait(false);
            bool received = false;
            try
            {
                while (true)
                {
                    var message = await _protocol.ReadAsync(token).ConfigureAwait(false) ?? throw new IOException("El motor Move se cerró. " + _error);
                    if (message.Type == ObsMoveMessageType.FrameReady)
                    {
                        received = true;
                        onFrameReady(outputMap);
                    }
                    else if (message.Type == ObsMoveMessageType.Frame)
                    {
                        if (message.Payload.Length != ObsMoveProtocol.FrameByteCount(command.Width, command.Height))
                            throw new InvalidDataException("Fotograma Move incompleto.");
                        received = true;
                        outputMap.Write(message.Payload);
                        onFrameReady(outputMap);
                    }
                    else if (message.Type == ObsMoveMessageType.Complete && received) return;
                    else if (message.Type == ObsMoveMessageType.Error) throw new InvalidOperationException(Encoding.UTF8.GetString(message.Payload));
                    else throw new InvalidDataException("Respuesta inesperada del motor Move en vivo.");
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested && !_disposed)
            {
                // Abort cooperatively inside MoveHost so the warm D3D11/OBS process stays alive for the next scene.
                if (!await TryDrainCancellationAsync().ConfigureAwait(false)) Stop();
                throw;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
        catch { Stop(); throw; }
        finally { _gate.Release(); }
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

    private async Task Connect(int width, int height, CancellationToken token)
    {
        if (_worker is { HasExited: false } && _pipe?.IsConnected == true && _outputMap is not null && _width == width && _height == height) return;
        Stop();
        ObjectDisposedException.ThrowIf(_disposed, this);
        var worker = Path.Combine(AppContext.BaseDirectory, "MoveHost", "Culto.MoveHost.exe");
        var runtime = Path.Combine(AppContext.BaseDirectory, "Runtime", "ObsMove");
        if (!File.Exists(worker)) throw new FileNotFoundException("Falta el motor Move en vivo.", worker);
        var name = "CultoLiveMove-" + Guid.NewGuid().ToString("N");
        var outputMap = SharedVideoFrame.CreateOutputReader(width, height);
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(worker) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(worker)! };
        foreach (var argument in new[] { "--pipe", name, "--runtime", runtime, "--width", width.ToString(), "--height", height.ToString(), "--live-move" }) start.ArgumentList.Add(argument);
        Process process;
        lock (_stopGate)
        {
            if (_disposed) { pipe.Dispose(); outputMap.Dispose(); throw new ObjectDisposedException(nameof(ObsLiveMoveClient)); }
            _outputMap = outputMap;
            _pipe = pipe;
            process = _worker = Process.Start(start) ?? throw new IOException("No se pudo iniciar Move en vivo.");
            ChildProcessJob.Attach(process);
            _error = null;
        }
        _ = ReadErrors(process);
        await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
        var protocol = new ObsMoveProtocol(pipe);
        lock (_stopGate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ObsLiveMoveClient));
            _protocol = protocol;
        }
        var ready = await protocol.ReadAsync(token).ConfigureAwait(false);
        if (ready?.Type == ObsMoveMessageType.Error) throw new InvalidOperationException(Encoding.UTF8.GetString(ready.Payload));
        if (ready?.Type != ObsMoveMessageType.Ready) throw new IOException("Move en vivo no confirmó el inicio.");
        _width = width; _height = height;
    }

    private async Task ReadErrors(Process process)
    {
        try { while (await process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line) if (ReferenceEquals(process, _worker)) _error = line.Length <= 512 ? line : line[..512]; }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private void Stop()
    {
        NamedPipeServerStream? pipe;
        SharedVideoFrame? outputMap;
        Process? worker;
        lock (_stopGate)
        {
            _protocol = null;
            pipe = _pipe; _pipe = null;
            outputMap = _outputMap; _outputMap = null;
            worker = _worker; _worker = null;
        }
        pipe?.Dispose();
        outputMap?.Dispose();
        if (worker is null) return;
        try { if (!worker.HasExited) worker.Kill(); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { worker.Dispose(); }
    }

    public void Dispose() { _disposed = true; Stop(); }
}
