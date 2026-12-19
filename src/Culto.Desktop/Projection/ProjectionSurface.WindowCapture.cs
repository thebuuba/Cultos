using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Services;

namespace Culto.Desktop.Projection;

public sealed partial class ProjectionSurface
{
    private ObsWindowCaptureClient? _captureClient;
    private Task? _captureRunTask;
    private WindowCaptureOptions? _captureSource;
    private CancellationTokenSource? _captureCancellation;
    private CapturedApplicationAudio.Lease? _captureAudio;
    private string? _captureKey;
    private bool _captureReady;
    private bool _captureContentAllowed = true;
    private int _captureGeneration, _captureFrameQueued;
    private sealed record CaptureFrame(int Generation, ObsWindowCaptureClient Client, byte[] Pixels);
    private CaptureFrame? _captureLatest;
    private WriteableBitmap? _captureBitmap;
    private string? _captureAudioError;
    internal bool IsCaptureThumbnail { get; init; }
    private int CaptureWidth => IsCaptureThumbnail ? 320 : 1920;
    private int CaptureHeight => IsCaptureThumbnail ? 180 : 1080;

    internal bool IsCaptureHealthy => _captureClient is { IsRunning: true } client
        && (!_captureReady || client.LastFrameTick == 0 || Environment.TickCount64 - client.LastFrameTick < 5000);

    internal sealed record WindowCaptureHandoff(
        ObsWindowCaptureClient Client,
        Task RunTask,
        WindowCaptureOptions Source,
        byte[]? InitialPixels,
        int Width,
        int Height,
        long StagedTickMs);

    private static readonly object HandoffGate = new();
    private static WindowCaptureHandoff? _stagedHandoff;

    private static bool SameVideoCaptureTarget(WindowCaptureOptions? first, WindowCaptureOptions? second) =>
        first is not null && second is not null
        && first.WindowHandle == second.WindowHandle
        && first.ProcessId == second.ProcessId
        && first.ProcessStartTimeUtcTicks == second.ProcessStartTimeUtcTicks
        && first.CropLeft == second.CropLeft && first.CropTop == second.CropTop
        && first.CropRight == second.CropRight && first.CropBottom == second.CropBottom
        && first.CaptureCursor == second.CaptureCursor
        && first.YouTubeOnly == second.YouTubeOnly
        && Equals(first.Transform, second.Transform)
        && string.Equals(first.WindowClass, second.WindowClass, StringComparison.Ordinal)
        && string.Equals(first.Executable, second.Executable, StringComparison.OrdinalIgnoreCase);

    internal static void ClearStagedWindowCaptureHandoff()
    {
        WindowCaptureHandoff? existing;
        lock (HandoffGate) { existing = _stagedHandoff; _stagedHandoff = null; }
        existing?.Client.Dispose();
    }

    internal bool HasWarmWindowCaptureFor(WindowCaptureOptions? target)
    {
        if (target is null || _disposed || IsCaptureThumbnail) return false;
        return _captureClient is { IsRunning: true } && _captureReady && IsCaptureHealthy
            && SameVideoCaptureTarget(_captureSource, target);
    }

    internal bool StageWindowCaptureForHandoff(WindowCaptureOptions target)
    {
        if (_disposed || IsCaptureThumbnail || target is null) return false;
        if (_captureClient is not { IsRunning: true } client || _captureRunTask is not { } runTask
            || !IsCaptureHealthy || !SameVideoCaptureTarget(_captureSource, target))
            return false;
        int expectedBytes = ObsMoveProtocol.FrameByteCount(CaptureWidth, CaptureHeight);
        var pixels = _captureReady ? client.TryCopyLatestFrame(expectedBytes) : null;

        var source = _captureSource!;
        // Detach ownership cleanly WITHOUT disposing the running MoveHost worker.
        _captureGeneration++;
        _captureClient = null;
        _captureRunTask = null;
        _captureSource = null;
        _captureCancellation?.Cancel();
        _captureCancellation?.Dispose(); _captureCancellation = null;
        _captureAudio?.Dispose(); _captureAudio = null;
        _captureKey = null;
        _captureReady = false;
        _captureBitmap = null;
        _image.Source = null;
        Interlocked.Exchange(ref _captureLatest, null);

        var handoff = new WindowCaptureHandoff(client, runTask, source, pixels, CaptureWidth, CaptureHeight, Environment.TickCount64);
        WindowCaptureHandoff? previous;
        lock (HandoffGate)
        {
            previous = _stagedHandoff;
            _stagedHandoff = handoff;
        }
        previous?.Client.Dispose();
        return true;
    }

    private static WindowCaptureHandoff? TryTakeStagedHandoff(WindowCaptureOptions source, int width, int height)
    {
        WindowCaptureHandoff? expired = null;
        WindowCaptureHandoff? matched = null;
        lock (HandoffGate)
        {
            if (_stagedHandoff is { } candidate)
            {
                if (!candidate.Client.IsRunning || Environment.TickCount64 - candidate.StagedTickMs > 4000)
                {
                    expired = candidate;
                    _stagedHandoff = null;
                }
                else if (candidate.Width == width && candidate.Height == height && SameVideoCaptureTarget(candidate.Source, source))
                {
                    matched = candidate;
                    _stagedHandoff = null;
                }
            }
        }
        expired?.Client.Dispose();
        return matched;
    }

    public void RefreshWindowCapture()
    {
        if(_disposed)return;
        if(_mixer is not null)_mixer.RefreshWindowCapture();
        else if(_captureClient is {} client)_=client.RefreshAsync();
    }

    private void ShowWindowCapture(Cue cue, bool paused)
    {
        if (cue.Capture is null) throw new ArgumentException("La captura no tiene una ventana seleccionada.");
        WindowCaptureOptions source;
        try { source = WindowCaptureCatalog.Resolve(cue.Capture); }
        catch { StopWindowCapture(); throw; }
        var key = cue.Id + "|" + source;
        bool sameActiveSource = _captureClient is not null
            && IsCaptureHealthy
            && SameVideoCaptureTarget(_captureSource, source)
            && _captureSource?.ControlAudio == source.ControlAudio;
        if (!sameActiveSource)
        {
            StopWindowCapture();
            _pauseRequested = paused || _suppressed;
            if (!ObsWindowCaptureClient.IsAvailable)
                throw new NotSupportedException("No se encuentra el motor de captura de ventanas.");
            _captureKey = key;
            _captureSource = source;
            var cancellation = _captureCancellation = new CancellationTokenSource();
            var generation = ++_captureGeneration;
            if (source.ControlAudio)
                _captureAudio = CapturedApplicationAudio.Shared.Acquire(source.ProcessId);
            _audioGain = 1; _awaitingAudioStart = false;
            ApplyAudioVolume();

            if (!IsCaptureThumbnail && TryTakeStagedHandoff(source, CaptureWidth, CaptureHeight) is { } handoff)
            {
                _captureClient = handoff.Client;
                _captureRunTask = handoff.RunTask;
                if (handoff.InitialPixels is { } initialPixels)
                    RenderCapturedPixels(initialPixels, source);
                _ = CaptureWindowAsync(handoff.Client, source, generation, cancellation, handoff.RunTask);
            }
            else
            {
                var client = _captureClient = new ObsWindowCaptureClient();
                _ = CaptureWindowAsync(client, source, generation, cancellation, initialRunTask: null);
            }
        }
        else
        {
            var wasPaused = _pauseRequested;
            _captureKey = key;
            _captureSource = source;
            _pauseRequested = paused || _suppressed;
            if (!_pauseRequested)
            {
                // Renew WGC session when returning from Logo/Blackout or re-projecting YouTube
                // so a stale/occluded D3D11 frame pool wakes cleanly without cold-starting MoveHost.
                if (wasPaused || _captureClient is not null) _ = _captureClient!.RefreshAsync();
                ApplyAudioVolume();
            }
        }
        _root.Background = Brushes.Black;
        _image.Visibility = Visibility.Visible;
    }

    private void RenderCapturedPixels(byte[] pixels, WindowCaptureOptions source)
    {
        _captureContentAllowed = WindowCaptureCatalog.IsContentSelected(source);
        if (!_captureContentAllowed) Array.Clear(pixels);
        // Keep one frame available for a paused restore, then freeze image only.
        if (_captureReady && (_pauseRequested || _suppressed)) return;
        _captureBitmap ??= new WriteableBitmap(CaptureWidth, CaptureHeight, 96, 96, PixelFormats.Bgra32, null);
        _captureBitmap.WritePixels(new Int32Rect(0, 0, CaptureWidth, CaptureHeight), pixels, CaptureWidth * 4, 0);
        _image.Source = _captureBitmap;
        _captureReady = true;
        ApplyAudioVolume();
    }

    private async Task CaptureWindowAsync(ObsWindowCaptureClient client, WindowCaptureOptions source,
        int generation, CancellationTokenSource cancellation, Task? initialRunTask)
    {
        int failures = 0;
        void HandleFrame(ObsWindowCaptureClient attempt, byte[] pixels)
        {
            if (cancellation.IsCancellationRequested || !ReferenceEquals(attempt, _captureClient)) return;
            Interlocked.Exchange(ref _captureLatest, new CaptureFrame(generation, attempt, pixels));
            if (Interlocked.Exchange(ref _captureFrameQueued, 1) != 0) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                var frame = Interlocked.Exchange(ref _captureLatest, null);
                Interlocked.Exchange(ref _captureFrameQueued, 0);
                if (_disposed || frame?.Generation != _captureGeneration || !ReferenceEquals(frame.Client, _captureClient)) return;
                failures = 0;
                RenderCapturedPixels(frame.Pixels, source);
            }));
        }

        try
        {
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                try
                {
                    Task runTask;
                    var attempt = client;
                    if (initialRunTask is not null)
                    {
                        runTask = initialRunTask;
                        initialRunTask = null;
                        attempt.SetFrameCallback(pixels => HandleFrame(attempt, pixels));
                    }
                    else
                    {
                        // Keep waiting for this exact window during a long minimize.
                        // No new worker or application-audio lease is needed while it is hidden.
                        var available = WindowCaptureCatalog.ResolveForReconnect(source);
                        if (available is null)
                        {
                            await Task.Delay(1000, cancellation.Token);
                            continue;
                        }
                        source = available;
                        _captureSource = source;
                        runTask = attempt.CaptureAsync(source, CaptureWidth, CaptureHeight, pixels => HandleFrame(attempt, pixels), CancellationToken.None);
                        _captureRunTask = runTask;
                    }

                    using var cancelReg = cancellation.Token.Register(() =>
                    {
                        // Only dispose the worker if this surface still owns it (handoff clears _captureClient first).
                        if (ReferenceEquals(attempt, _captureClient)) attempt.Dispose();
                    });
                    await runTask.WaitAsync(cancellation.Token);
                    throw new IOException("La captura se cerró antes de recibir la siguiente imagen.");
                }
                catch (Exception error) when (!cancellation.IsCancellationRequested
                    && ReferenceEquals(client, _captureClient)
                    && error is IOException and not FileNotFoundException
                        or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    client.Dispose();
                    if (_disposed || generation != _captureGeneration) return;
                    // Identity loss is terminal; never substitute another browser window.
                    var available = WindowCaptureCatalog.ResolveForReconnect(source);
                    // Initial preparation still reports unsupported/protected windows immediately,
                    // while allowing up to 2 fast retries on transient WGC startup/occlusion timeouts.
                    bool transientStartup = error is TimeoutException or IOException;
                    if (!_captureReady && available is not null && (!transientStartup || failures >= 2)) throw;
                    Interlocked.Exchange(ref _captureLatest, null);
                    await Task.Delay(Math.Min(2000, 500 * ++failures), cancellation.Token);
                    client = new ObsWindowCaptureClient();
                    _captureClient = client;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!_disposed && !cancellation.IsCancellationRequested && generation == _captureGeneration && ReferenceEquals(client, _captureClient))
            {
                _pauseRequested = true;
                _captureAudio?.SetGain(0);
                _captureClient = null;
                _captureRunTask = null;
                PlaybackError?.Invoke("Captura de ventana: " + error.Message);
            }
        }
        finally
        {
            // Never dispose a client that was cleanly handed off to another surface.
            if (ReferenceEquals(client, _captureClient) || (!cancellation.IsCancellationRequested && _captureClient is null))
                client.Dispose();
        }
    }

    private void ApplyCapturedAudioVolume()
    {
        if (_captureAudio is null) return;
        var silent = _disposed || _preview || !_captureReady || !_captureContentAllowed || _suppressed || _pauseRequested;
        // The mixer supplies VLC's native percentage so video and capture share
        // the same master volume. Session volume itself is linear amplitude.
        _captureAudio.SetGain(silent ? 0 : Math.Pow(_volume / 100d, 3) * _audioGain);
        if (_captureAudio.LastError is { } error && error != _captureAudioError)
        {
            _captureAudioError = error;
            var generation = _captureGeneration;
            Dispatcher.BeginInvoke(new Action(() => { if (!_disposed && generation == _captureGeneration) PlaybackError?.Invoke("Audio de captura: " + error); }));
        }
    }

    private void StopWindowCapture()
    {
        if (_captureKey is not null) _image.Source = null;
        _captureGeneration++;
        _captureCancellation?.Cancel();
        _captureCancellation?.Dispose(); _captureCancellation = null;
        _captureClient?.Dispose(); _captureClient = null;
        _captureRunTask = null;
        _captureSource = null;
        _captureAudio?.Dispose(); _captureAudio = null;
        _captureKey = null; _captureReady = false; _captureBitmap = null;
        _captureContentAllowed = true;
        _captureAudioError = null;
        Interlocked.Exchange(ref _captureLatest, null);
    }
}
