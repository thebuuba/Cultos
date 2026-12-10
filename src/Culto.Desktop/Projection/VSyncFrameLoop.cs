using System;
using System.Windows.Media;

namespace Culto.Desktop.Projection;

/// <summary>
/// VSync-locked frame callback backed by WPF's CompositionTarget.Rendering.
/// Avoids Windows DispatcherTimer's 15.625 ms quantum (which degrades 16 ms timers to ~32 FPS),
/// delivering smooth, monitor-synchronized 60+ FPS ticks with zero work when stopped.
/// </summary>
internal sealed class VSyncFrameLoop
{
    private static readonly TimeSpan MinFrameInterval = TimeSpan.FromMilliseconds(11.5);
    private readonly Action _tick;
    private bool _running;
    private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
    private TimeSpan _lastTickTime = TimeSpan.MinValue;

    public bool IsRunning => _running;

    public VSyncFrameLoop(Action tick)
    {
        _tick = tick;
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _lastRenderingTime = TimeSpan.MinValue;
        _lastTickTime = TimeSpan.MinValue;
        CompositionTarget.Rendering += OnRendering;
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_running) return;
        if (e is RenderingEventArgs args)
        {
            if (args.RenderingTime == _lastRenderingTime) return;
            _lastRenderingTime = args.RenderingTime;
            if (_lastTickTime != TimeSpan.MinValue
                && args.RenderingTime > _lastTickTime
                && (args.RenderingTime - _lastTickTime) < MinFrameInterval)
                return;
            _lastTickTime = args.RenderingTime;
        }
        _tick();
    }
}
