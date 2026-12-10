using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop.Projection;

// Both source surfaces remain in the compositor. Only their live pixels cross
// the process boundary; audio remains with the existing overlapping decoders.
internal sealed class LiveMoveTransition : IDisposable
{
    private sealed record FrameSource(string Id, FrameworkElement Visual, SharedVideoFrame Map, int Width, int Height, bool Animated,
        CompositedVideo? Video, byte[]? Pixels, RenderTargetBitmap? ScratchBitmap, DrawingVisual? ScratchVisual, VisualBrush? ScratchBrush);
    private readonly Dictionary<string, FrameSource> _sources = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _cancel = new();
    private readonly ObsLiveMoveClient _client;
    private readonly VSyncFrameLoop _capture;
    private readonly Stopwatch _clock = new();
    private readonly Action<string> _error;
    private readonly WriteableBitmap[] _surfaces;
    private readonly int _width, _height;
    private int _surfaceIndex;
    private bool _disposed;
    private int _frameQueued;
    private int _deliveredFrames;
    private int _presentedFrames;
    private SharedVideoFrame? _latestOutput;
    public Image Overlay { get; } = new() { Stretch = Stretch.Fill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    public bool Started { get; private set; }
    public bool Complete { get; private set; }
    public bool Failed { get; private set; }
    public int DeliveredFrames => Volatile.Read(ref _deliveredFrames);
    public int PresentedFrames => Volatile.Read(ref _presentedFrames);
    public double ElapsedMilliseconds => _clock.Elapsed.TotalMilliseconds;

    public LiveMoveTransition(ObsLiveMoveClient client, ProjectionSurface outgoing, ProjectionSurface incoming,
        Cue? outgoingCue, Cue? incomingCue, TransitionOptions options, int width, int height, Action<string> error)
    {
        _client = client; _error = error; _width = width; _height = height;
        _surfaces =
        [
            new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null),
            new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null)
        ];
        RenderOptions.SetBitmapScalingMode(Overlay, BitmapScalingMode.Linear);
        _capture = new VSyncFrameLoop(() => Capture(false));
        _ = Start(outgoing, incoming, outgoingCue, incomingCue, options.Normalize(), width, height);
    }

    private void StartCapture()
    {
        if (_disposed) return;
        if (Overlay.Dispatcher.CheckAccess()) { if (!_disposed) _capture.Start(); }
        else Overlay.Dispatcher.BeginInvoke(() => { if (!_disposed) _capture.Start(); });
    }

    private void StopCapture()
    {
        if (Overlay.Dispatcher.CheckAccess()) _capture.Stop();
        else Overlay.Dispatcher.BeginInvoke(_capture.Stop);
    }
    private async Task Start(ProjectionSurface outgoing, ProjectionSurface incoming, Cue? from, Cue? to, TransitionOptions options, int width, int height)
    {
        try
        {
            await Overlay.Dispatcher.InvokeAsync(() => { outgoing.UpdateLayout(); incoming.UpdateLayout(); }, DispatcherPriority.Loaded, _cancel.Token);
            if (_disposed) return;
            var before = Describe(outgoing, from, width, height);
            var after = Describe(incoming, to, width, height);
            Capture(true); if (Failed) return;
            if (_sources.Values.Any(s => s.Animated)) StartCapture();
            var command = new ObsLiveMoveCommand(width, height, options.DurationMilliseconds, options.Move, before, after);
            SharedVideoFrame? finalMap = null;
            await _client.RenderToMailboxAsync(command, map =>
            {
                if (_disposed || _cancel.IsCancellationRequested) return;
                Interlocked.Increment(ref _deliveredFrames);
                finalMap = map;
                Volatile.Write(ref _latestOutput, map);
                if (Interlocked.Exchange(ref _frameQueued, 1) != 0) return;
                Overlay.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                {
                    var pending = Interlocked.Exchange(ref _latestOutput, null);
                    Interlocked.Exchange(ref _frameQueued, 0);
                    if (_disposed || pending is null || Complete) return;
                    PresentFrame(pending);
                }));
            }, _cancel.Token);
            // Present the final settled frame synchronously before signalling Complete so
            // the mixer never tears down the overlay while still showing a mid-motion frame.
            await Overlay.Dispatcher.InvokeAsync(() =>
            {
                if (_disposed) return;
                if (finalMap is not null) PresentFrame(finalMap);
            }, DispatcherPriority.Render);
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (!_disposed) { if (!Started) { Started = true; _clock.Restart(); } Complete = true; StopCapture(); }
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!_disposed) { Failed = Complete = true; StopCapture(); Overlay.Visibility = Visibility.Collapsed;
                _error("Move en vivo: " + error.Message + " El contenido continúa sin el efecto."); }
        }
    }
    private void PresentFrame(SharedVideoFrame map)
    {
        var nextIndex = _surfaceIndex ^ 1;
        var target = _surfaces[nextIndex];
        bool copied;
        target.Lock();
        try
        {
            copied = map.TryReadToPointer(target.BackBuffer, target.BackBufferStride, _width, _height);
            if (copied) target.AddDirtyRect(new Int32Rect(0, 0, _width, _height));
        }
        finally { target.Unlock(); }
        if (!copied) return;
        _surfaceIndex = nextIndex;
        Interlocked.Increment(ref _presentedFrames);
        if (!Started) { Started = true; _clock.Restart(); }
        Overlay.Source = target;
        Overlay.Visibility = Visibility.Visible;
    }
    private List<ObsLiveLayer> Describe(ProjectionSurface surface, Cue? cue, int width, int height)
    {
        // Animated layer transforms belong to the live canvas clock. Send that
        // moving composite to Move rather than a static description of its layers.
        var animatedScene = surface.SceneCanvas?.HasAnimations == true;
        var layers = surface.DisplayedBlackout || surface.DisplayedHidden || animatedScene
            ? Array.Empty<LiveSceneLayer>() : surface.GetLiveLayers();
        if (layers.Count == 0)
        {
            // A suppressed surface must be independent of its hidden media key.
            var key = animatedScene ? "animated-scene-" + Guid.NewGuid().ToString("N") : surface.DisplayedBlackout || surface.DisplayedHidden ? "backdrop-" + Guid.NewGuid().ToString("N") : cue?.Id.ToString("N") ?? Guid.NewGuid().ToString("N");
            var frame = Add(key, surface, width, height, animatedScene || cue?.Clock is not null || cue?.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource);
            return [new(key, frame.Map.MapName, frame.Width, frame.Height, 0, 0, width, height, Premultiplied: true)];
        }
        var scene = cue?.Scene;
        var scale = Math.Min(width / (double)(scene?.Width ?? 1920), height / (double)(scene?.Height ?? 1080));
        var offsetX = (width - (scene?.Width ?? 1920) * scale) / 2;
        var offsetY = (height - (scene?.Height ?? 1080) * scale) / 2;
        var result = new List<ObsLiveLayer>();
        if (scene is not null)
        {
            var paper = new Border { Background = new SolidColorBrush(Color.FromRgb(16, 23, 34)), Width = 4, Height = 4 };
            paper.Measure(new Size(4, 4)); paper.Arrange(new Rect(0, 0, 4, 4));
            var baseFrame = Add("canvas-base", paper, 4, 4, false);
            result.Add(new(baseFrame.Id, baseFrame.Map.MapName, 4, 4, 0, 0, width, height, Premultiplied: true));
            var color = (Color)ColorConverter.ConvertFromString(scene.Background);
            var solid = new Border { Background = new SolidColorBrush(color), Width = 4, Height = 4 };
            solid.Measure(new Size(4, 4)); solid.Arrange(new Rect(0, 0, 4, 4));
            var background = Add("background-" + scene.Background, solid, 4, 4, false);
            result.Add(new(background.Id, background.Map.MapName, 4, 4, offsetX, offsetY, scene.Width * scale, scene.Height * scale, Premultiplied: true));
        }
        var instances = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in layers.Where(l => l.Layer.Visible))
        {
            var frame = Add(item.SourceId, item.Surface, Math.Min(1280, width), Math.Min(720, height),
                item.Cue.Clock is not null || item.Cue.Kind is CueKind.Video or CueKind.WindowCapture or CueKind.BrowserSource);
            var identity = instances.Add(item.SourceId) ? item.SourceId : item.SourceId + ":" + item.Layer.Id;
            result.Add(new(identity, frame.Map.MapName, frame.Width, frame.Height,
                offsetX + item.Layer.X * scale, offsetY + item.Layer.Y * scale, item.Layer.Width * scale, item.Layer.Height * scale, item.Layer.Rotation, item.Layer.Opacity, Premultiplied: true));
        }
        return result;
    }
    private FrameSource Add(string id, FrameworkElement visual, int width, int height, bool animated)
    {
        if (_sources.TryGetValue(id, out var existing)) return existing;
        var video = (visual as ProjectionSurface)?.LiveVideoPixels;
        byte[]? pixels = null;
        if (video is not null)
        {
            var size = video.FrameSize;
            // Preserve the source surface's letterboxing, including a shared layer's
            // aspect ratio before the scene stretches/rotates that layer.
            var aspect = visual.ActualWidth > 0 && visual.ActualHeight > 0 ? visual.ActualWidth / visual.ActualHeight : width / (double)height;
            var canvasWidth = Math.Max(size.Width, (int)Math.Ceiling(size.Height * aspect));
            var canvasHeight = Math.Max(size.Height, (int)Math.Ceiling(size.Width / aspect));
            if ((long)canvasWidth * canvasHeight <= ObsMoveProtocol.MaximumPayloadBytes / 4)
            {
                width = canvasWidth; height = canvasHeight;
                pixels = new byte[width * height * 4];
                for (var alpha = 3; alpha < pixels.Length; alpha += 4) pixels[alpha] = 255;
            }
            else video = null; // Unusual, extreme aspect ratios retain the existing compositor path.
        }
        RenderTargetBitmap? scratchBitmap = null;
        DrawingVisual? scratchVisual = null;
        VisualBrush? scratchBrush = null;
        if (video is null)
        {
            pixels = new byte[checked(width * height * 4)];
            scratchBitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            scratchVisual = new DrawingVisual();
            scratchBrush = new VisualBrush(visual) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(scratchBrush, BitmapScalingMode.Linear);
        }
        var frame = new FrameSource(id, visual, SharedVideoFrame.Create(width, height), width, height, animated, video, pixels, scratchBitmap, scratchVisual, scratchBrush);
        _sources.Add(id, frame); return frame;
    }
    private void Capture(bool all)
    {
        if (_disposed) return;
        try
        {
        foreach (var source in _sources.Values)
        {
            if (!all && !source.Animated) continue;
            if (source.Video is not null && ReferenceEquals((source.Visual as ProjectionSurface)?.LiveVideoPixels, source.Video)
                && source.Video.CopyFrame(source.Pixels!, source.Width, source.Height, all))
            {
                source.Map.Write(source.Pixels!);
                continue;
            }
            // Render directly as premultiplied Pbgra32 reusing buffers: zero per-frame allocations
            // and zero FormatConvertedBitmap + CPU premultiply overhead on the OBS graphics thread.
            var visual = source.ScratchVisual ?? new DrawingVisual();
            var brush = source.ScratchBrush ?? new VisualBrush(source.Visual) { Stretch = Stretch.Fill };
            using (var drawing = visual.RenderOpen())
                drawing.DrawRectangle(brush, null, new Rect(0, 0, source.Width, source.Height));
            var bitmap = source.ScratchBitmap ?? new RenderTargetBitmap(source.Width, source.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Clear();
            bitmap.Render(visual);
            var pixels = source.Pixels ?? new byte[checked(source.Width * source.Height * 4)];
            bitmap.CopyPixels(pixels, source.Width * 4, 0);
            source.Map.Write(pixels);
        }
        }
        catch (Exception error)
        {
            Failed = Complete = true; StopCapture(); _cancel.Cancel(); Overlay.Visibility = Visibility.Collapsed;
            _error("No se pudo actualizar una fuente Move. " + error.Message);
        }
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; StopCapture(); _cancel.Cancel(); Overlay.Source = null;
        foreach (var source in _sources.Values) source.Map.Dispose(); _sources.Clear();
        // The async operation owns the cancellation token until it observes cancellation.
    }
}
