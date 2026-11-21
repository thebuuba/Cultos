using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop.Projection;

public sealed class ProjectionClockView : Viewbox, IDisposable
{
    private readonly Border _card;
    private readonly TextBlock _label, _digits;
    private readonly Viewbox _numberBox;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private ProjectionClockOptions? _options;
    private bool _disposed;
    public string DisplayText => _digits.Text;

    public ProjectionClockView()
    {
        IsHitTestVisible = false; Stretch = Stretch.Uniform;
        var canvas = new Grid { Width = 1920, Height = 1080 };
        _label = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 36,
            Foreground = new SolidColorBrush(Color.FromRgb(190, 242, 100)), HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8) };
        _digits = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 256, FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White, TextWrapping = TextWrapping.NoWrap };
        _numberBox = new Viewbox { Child = _digits, Stretch = Stretch.Uniform, Height = 270 };
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(_label); content.Children.Add(_numberBox);
        _card = new Border { Child = content, Padding = new Thickness(24), CornerRadius = new CornerRadius(20) };
        canvas.Children.Add(_card); Child = canvas;
        _tick.Tick += (_, _) => Refresh();
        Loaded += (_, _) => { if (!_disposed) { Refresh(); _tick.Start(); } };
        Unloaded += (_, _) => _tick.Stop();
    }

    public void Configure(ProjectionClockOptions options, bool overlay)
    {
        options.Validate(); _options = options;
        _card.Width = overlay ? 640 : 1600; _card.Height = overlay ? 200 : 440;
        _card.Margin = overlay ? new Thickness(48) : new Thickness(0);
        _card.Background = overlay ? new SolidColorBrush(Color.FromArgb(225, 25, 25, 25)) : Brushes.Transparent;
        _card.HorizontalAlignment = !overlay ? HorizontalAlignment.Center
            : options.Position is ClockPosition.TopLeft or ClockPosition.BottomLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _card.VerticalAlignment = !overlay ? VerticalAlignment.Center
            : options.Position is ClockPosition.TopLeft or ClockPosition.TopRight ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        _label.FontSize = overlay ? 26 : 42; _numberBox.Height = overlay ? 110 : 285;
        Refresh();
    }

    public void Refresh()
    {
        if (_disposed || _options is null) return;
        _label.Text = _options.Mode == ProjectionClockMode.CurrentTime ? "HORA ACTUAL" : "TIEMPO RESTANTE";
        _digits.Text = _options.Format(DateTime.Now);
        _digits.Foreground = _options.Mode == ProjectionClockMode.Countdown && _options.Timer.Remaining == TimeSpan.Zero
            ? new SolidColorBrush(Color.FromRgb(255, 180, 186)) : Brushes.White;
    }

    public void Dispose() { _disposed = true; _tick.Stop(); _options = null; }
}
