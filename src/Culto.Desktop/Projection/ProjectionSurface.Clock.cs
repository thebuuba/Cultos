using System.Windows;
using System.Windows.Controls;
using Culto.Core;

namespace Culto.Desktop.Projection;

public sealed partial class ProjectionSurface
{
    private ProjectionClockView? _clockContentView, _clockOverlayView;
    private Grid? _clockOverlayLayer;
    private ProjectionClockOptions? _clockOverlayOptions;
    private bool _clockOverlaySuppressed;
    public ProjectionClockOptions? ClockOverlayOptions => _clockOverlayOptions;

    private void ShowClock(ProjectionClockOptions options)
    {
        if (_clockContentView is null)
        {
            _clockContentView = new ProjectionClockView();
            Panel.SetZIndex(_clockContentView, 20); _root.Children.Add(_clockContentView);
        }
        _clockContentView.Configure(options, overlay: _preview && options.Overlay);
        _clockContentView.Visibility = Visibility.Visible;
    }

    public void SetClockOverlay(ProjectionClockOptions? options)
    {
        if (_disposed) return;
        options?.Validate();
        if (_clockOverlayView is null && options is not null)
        {
            _clockOverlayView = new ProjectionClockView();
            // Keep the compositor attached: native media and scene animations
            // must not receive Unloaded/Loaded when an overlay is added.
            (_clockOverlayLayer ?? _composition).Children.Add(_clockOverlayView);
            Panel.SetZIndex(_clockOverlayView, 2000);
        }
        _clockOverlayOptions = options;
        if (options is not null) _clockOverlayView!.Configure(options, overlay: true);
        SuppressClockOverlay(_clockOverlaySuppressed);
    }

    private void SuppressClockOverlay(bool blackout)
    {
        _clockOverlaySuppressed = blackout;
        if (_clockOverlayView is not null)
            _clockOverlayView.Visibility = blackout || _clockOverlayOptions is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void DisposeClocks() { _clockContentView?.Dispose(); _clockOverlayView?.Dispose(); }
}
