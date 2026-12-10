using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop.Projection;

/// <summary>
/// Renders the Broadcast / TV-modern clock & countdown view (no logo, uniform hours/minutes/seconds,
/// smooth vertical digit roller, second progress bar, and fast-out broadcast transitions)
/// in both fullscreen and corner overlay modes.
/// </summary>
public sealed class ProjectionClockView : Viewbox, IDisposable
{
    private const double StageWidth = 1920;
    private const double StageHeight = 1080;

    private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-ES");
    private static readonly DropShadowEffect CardShadow = CreateFrozenShadow();
    private static readonly SolidColorBrush ExpiredDigitBrush = CreateFrozenBrush(Color.FromRgb(255, 130, 145));
    private static readonly SolidColorBrush ExpiredProgressBrush = CreateFrozenBrush(Color.FromRgb(239, 68, 68));
    private static readonly ExponentialEase EnterEase = CreateFrozenExponentialEase();
    private static readonly CubicEase ExitEase = CreateFrozenCubicEase(EasingMode.EaseIn);

    private static DropShadowEffect CreateFrozenShadow()
    {
        var fx = new DropShadowEffect { Color = Colors.Black, BlurRadius = 42, ShadowDepth = 10, Opacity = 0.5 };
        fx.Freeze();
        return fx;
    }

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static ExponentialEase CreateFrozenExponentialEase()
    {
        var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }

    private static CubicEase CreateFrozenCubicEase(EasingMode mode)
    {
        var ease = new CubicEase { EasingMode = mode };
        ease.Freeze();
        return ease;
    }

    private sealed record PaletteColors(
        Color AccentMain,
        Color AccentLight,
        Color CardBg,
        Color CardInk,
        Color DarkPanelBg,
        Color BgTop,
        Color BgMid,
        Color BgBottom,
        Color Glow1,
        Color Glow2);

    private readonly Grid _canvas;
    private readonly Border _fullscreenBg;
    private readonly Border _fullscreenGridLines;
    private readonly Grid _anchorHost;
    private readonly Border _cardShell;
    private readonly TranslateTransform _cardTranslate = new();
    private readonly ScaleTransform _cardScale = new(1, 1);

    // Hidden accessibility / compatibility readout holding the exact formatted string.
    private readonly TextBlock _digits = new()
    {
        Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false
    };

    private readonly StackPanel _digitsRow = new()
    {
        Orientation = Orientation.Horizontal,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly List<DigitSlot> _slots = [];
    private readonly Border _ampmBadge = new() { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _ampmText = new() { FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold };
    private readonly TextBlock _headerText = new() { FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold };
    private readonly TextBlock _statusBadgeText = new() { FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold };
    private readonly TextBlock _dateText = new() { FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold };
    private readonly Border _progressTrack = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Border _progressFill = new() { HorizontalAlignment = HorizontalAlignment.Stretch, RenderTransformOrigin = new Point(0, 0.5) };
    private readonly ScaleTransform _progressScale = new(0.5, 1);
    private readonly Ellipse _liveDot = new() { VerticalAlignment = VerticalAlignment.Center };

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private ProjectionClockOptions? _options;
    private bool _overlay;
    private bool _disposed;
    private bool _pendingEnterTransition;
    private string _lastTimeDigits = "";
    private double _currentDigitSize = 160;
    private Brush _currentDigitBrush = Brushes.White;
    private FontWeight _currentDigitWeight = FontWeights.Bold;
    private SolidColorBrush? _accentProgressBrush;
    private int _lastDateDayKey = -1;
    private string _lastHeaderText = "";
    private string _lastStatusText = "";
    private string _lastAmpmText = "";
    private string _lastDateText = "";
    private int _transitionGeneration;

    public string DisplayText => _digits.Text;

    public ProjectionClockView()
    {
        IsHitTestVisible = false;
        Stretch = Stretch.Uniform;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);

        _canvas = new Grid { Width = StageWidth, Height = StageHeight, ClipToBounds = true };

        _fullscreenBg = new Border { IsHitTestVisible = false, CacheMode = new BitmapCache() };
        _fullscreenGridLines = new Border
        {
            IsHitTestVisible = false,
            Background = CreateStudioLinesBrush(),
            Opacity = 0.85,
            CacheMode = new BitmapCache()
        };

        var cardTransforms = new TransformGroup();
        cardTransforms.Children.Add(_cardScale);
        cardTransforms.Children.Add(_cardTranslate);

        _cardShell = new Border
        {
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = cardTransforms,
            Effect = CardShadow
        };

        _anchorHost = new Grid { Width = StageWidth, Height = StageHeight };
        _anchorHost.Children.Add(_cardShell);

        _ampmBadge.Child = _ampmText;
        _progressFill.RenderTransform = _progressScale;
        _progressTrack.Child = _progressFill;

        _canvas.Children.Add(_fullscreenBg);
        _canvas.Children.Add(_fullscreenGridLines);
        _canvas.Children.Add(_anchorHost);
        _canvas.Children.Add(_digits);
        Child = _canvas;

        _tick.Tick += (_, _) => Refresh(animateDigits: true);
        Loaded += (_, _) =>
        {
            if (_disposed) return;
            Refresh(animateDigits: false);
            _tick.Start();
            if (_pendingEnterTransition)
            {
                _pendingEnterTransition = false;
                PlayEnterTransition();
            }
        };
        Unloaded += (_, _) => _tick.Stop();
    }

    public void Configure(ProjectionClockOptions options, bool overlay)
    {
        options.Validate();
        _options = options;
        _overlay = overlay;
        _lastTimeDigits = "";
        _lastDateDayKey = -1;

        var palette = ResolvePalette(options.Palette);
        _accentProgressBrush = CreateFrozenBrush(palette.AccentMain);

        // Fullscreen broadcast background vs transparent corner overlay
        if (overlay)
        {
            _fullscreenBg.Visibility = Visibility.Collapsed;
            _fullscreenGridLines.Visibility = Visibility.Collapsed;
        }
        else
        {
            _fullscreenBg.Background = CreateFullscreenBackground(palette);
            _fullscreenBg.Visibility = Visibility.Visible;
            _fullscreenGridLines.Visibility = Visibility.Visible;
        }

        // Anchor alignment
        _cardShell.HorizontalAlignment = !overlay ? HorizontalAlignment.Center
            : options.Position is ClockPosition.TopLeft or ClockPosition.BottomLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _cardShell.VerticalAlignment = !overlay ? VerticalAlignment.Center
            : options.Position is ClockPosition.TopLeft or ClockPosition.TopRight ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        _cardShell.Margin = overlay ? new Thickness(56, 48, 56, 48) : new Thickness(0);

        BuildDesignLayout(options, palette, overlay);
        Refresh(animateDigits: false);
    }

    public void RequestEnterTransition()
    {
        if (_disposed || _options is null) return;
        if (IsLoaded) PlayEnterTransition();
        else _pendingEnterTransition = true;
    }

    public void PlayEnterTransition()
    {
        _pendingEnterTransition = false;
        if (_disposed || _options is null) return;
        CancelTransitions();
        var transition = _options.Transition;
        if (transition == ClockTransition.None)
        {
            _cardShell.Opacity = 1;
            _cardTranslate.X = 0;
            _cardTranslate.Y = 0;
            _cardScale.ScaleX = _cardScale.ScaleY = 1;
            return;
        }

        var generation = _transitionGeneration;
        _cardShell.CacheMode ??= new BitmapCache { EnableClearType = true };

        switch (transition)
        {
            case ClockTransition.BroadcastSlide:
            {
                double startX = _overlay && _options.Position is ClockPosition.TopLeft or ClockPosition.BottomLeft ? -84 : 84;
                _cardShell.Opacity = 0;
                _cardTranslate.X = startX;
                _cardTranslate.Y = 0;
                _cardScale.ScaleX = _cardScale.ScaleY = 1;
                var slideAnim = new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(540)) { EasingFunction = EnterEase };
                slideAnim.Completed += (_, _) =>
                {
                    if (generation == _transitionGeneration) _cardShell.CacheMode = null;
                };
                _cardShell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
                _cardTranslate.BeginAnimation(TranslateTransform.XProperty, slideAnim);
                break;
            }
            case ClockTransition.StaggerDigits:
            {
                _cardShell.Opacity = 0;
                _cardTranslate.X = 0;
                _cardTranslate.Y = 28;
                _cardScale.ScaleX = _cardScale.ScaleY = 0.97;
                var scaleXAnim = new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = EnterEase };
                scaleXAnim.Completed += (_, _) =>
                {
                    if (generation == _transitionGeneration) _cardShell.CacheMode = null;
                };
                _cardShell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
                _cardTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(480)) { EasingFunction = EnterEase });
                _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleXAnim);
                _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(480)) { EasingFunction = EnterEase });
                for (int i = 0; i < _slots.Count; i++)
                {
                    _slots[i].AnimateStaggerIn(TimeSpan.FromMilliseconds(i * 34), _currentDigitSize * 0.65);
                }
                break;
            }
            case ClockTransition.SmoothFocus:
            {
                var blur = new BlurEffect { Radius = 12, RenderingBias = RenderingBias.Performance };
                _cardShell.Effect = blur;
                _cardShell.Opacity = 0;
                _cardTranslate.X = 0;
                _cardTranslate.Y = 12;
                _cardScale.ScaleX = _cardScale.ScaleY = 1.09;

                var blurAnim = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = EnterEase };
                blurAnim.Completed += (_, _) =>
                {
                    if (generation == _transitionGeneration)
                    {
                        _cardShell.Effect = CardShadow;
                        _cardShell.CacheMode = null;
                    }
                };
                blur.BeginAnimation(BlurEffect.RadiusProperty, blurAnim);
                _cardShell.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
                _cardTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = EnterEase });
                _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.09, 1, TimeSpan.FromMilliseconds(520)) { EasingFunction = EnterEase });
                _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.09, 1, TimeSpan.FromMilliseconds(520)) { EasingFunction = EnterEase });
                break;
            }
        }
    }

    public void PlayExitTransition(Action? onCompleted = null)
    {
        if (_disposed || _options is null || _options.Transition == ClockTransition.None)
        {
            onCompleted?.Invoke();
            return;
        }

        CancelTransitions();
        var generation = _transitionGeneration;
        var duration = TimeSpan.FromMilliseconds(300);
        _cardShell.CacheMode ??= new BitmapCache { EnableClearType = true };

        var fadeOut = new DoubleAnimation(_cardShell.Opacity, 0, duration) { EasingFunction = ExitEase };
        fadeOut.Completed += (_, _) =>
        {
            if (generation != _transitionGeneration) return;
            CancelTransitions();
            onCompleted?.Invoke();
        };

        if (_options.Transition == ClockTransition.BroadcastSlide)
        {
            double endX = _overlay && _options.Position is ClockPosition.TopLeft or ClockPosition.BottomLeft ? -68 : 68;
            _cardTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, endX, duration) { EasingFunction = ExitEase });
        }
        else if (_options.Transition == ClockTransition.StaggerDigits)
        {
            _cardTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -22, duration) { EasingFunction = ExitEase });
        }
        else if (_options.Transition == ClockTransition.SmoothFocus)
        {
            _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.94, duration) { EasingFunction = ExitEase });
            _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.94, duration) { EasingFunction = ExitEase });
        }

        _cardShell.BeginAnimation(OpacityProperty, fadeOut);
    }

    public void CancelTransitions()
    {
        _transitionGeneration++;
        _cardShell.BeginAnimation(OpacityProperty, null);
        _cardTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        _cardTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        _cardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _cardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _cardShell.Opacity = 1;
        _cardTranslate.X = 0;
        _cardTranslate.Y = 0;
        _cardScale.ScaleX = _cardScale.ScaleY = 1;
        _cardShell.CacheMode = null;
        if (_cardShell.Effect is BlurEffect)
            _cardShell.Effect = CardShadow;
    }

    public void Refresh() => Refresh(animateDigits: true);

    private void Refresh(bool animateDigits)
    {
        if (_disposed || _options is null) return;

        var now = DateTime.Now;
        var fullText = _options.Format(now);
        _digits.Text = fullText;

        // Split digits and optional AM/PM suffix while keeping hours, minutes, and seconds 100% uniform!
        string coreDigits;
        string ampm = "";
        if (_options.Mode == ProjectionClockMode.CurrentTime && !_options.Use24Hour)
        {
            if (fullText.EndsWith(" a. m.", StringComparison.Ordinal))
            {
                coreDigits = fullText[..^6];
                ampm = "AM";
            }
            else if (fullText.EndsWith(" p. m.", StringComparison.Ordinal))
            {
                coreDigits = fullText[..^6];
                ampm = "PM";
            }
            else coreDigits = fullText;
        }
        else
        {
            coreDigits = fullText;
        }

        bool expiredCountdown = _options.Mode == ProjectionClockMode.Countdown && _options.Timer.Remaining == TimeSpan.Zero;
        var digitBrush = expiredCountdown ? ExpiredDigitBrush : _currentDigitBrush;

        bool canRoll = animateDigits && IsLoaded && Visibility == Visibility.Visible && _lastTimeDigits.Length == coreDigits.Length;
        UpdateDigitSlots(coreDigits, digitBrush, canRoll);
        _lastTimeDigits = coreDigits;

        if (!string.IsNullOrEmpty(ampm))
        {
            if (_lastAmpmText != ampm) { _ampmText.Text = ampm; _lastAmpmText = ampm; }
            if (_ampmBadge.Visibility != Visibility.Visible) _ampmBadge.Visibility = Visibility.Visible;
        }
        else if (_ampmBadge.Visibility != Visibility.Collapsed)
        {
            _ampmBadge.Visibility = Visibility.Collapsed;
        }

        // Date & status metadata
        if (_options.Mode == ProjectionClockMode.CurrentTime)
        {
            const string header = "HORA ACTUAL";
            const string status = "EN VIVO";
            if (_lastHeaderText != header) { _headerText.Text = header; _lastHeaderText = header; }
            if (_lastStatusText != status) { _statusBadgeText.Text = status; _lastStatusText = status; }
            if (_options.ShowDate)
            {
                int dayKey = now.Year * 1000 + now.DayOfYear;
                if (_lastDateDayKey != dayKey)
                {
                    _lastDateDayKey = dayKey;
                    var date = now.ToString("dddd, d 'de' MMMM", SpanishCulture);
                    _lastDateText = char.ToUpper(date[0], SpanishCulture) + date[1..];
                    _dateText.Text = _lastDateText;
                }
                if (_dateText.Visibility != Visibility.Visible) _dateText.Visibility = Visibility.Visible;
            }
            else if (_dateText.Visibility != Visibility.Collapsed)
            {
                _dateText.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            const string header = "TIEMPO RESTANTE";
            var status = expiredCountdown ? "FINALIZADO" : _options.Timer.IsRunning ? "EN CURSO" : "EN PAUSA";
            var date = expiredCountdown ? "Tiempo cumplido" : "Cuenta regresiva";
            if (_lastHeaderText != header) { _headerText.Text = header; _lastHeaderText = header; }
            if (_lastStatusText != status) { _statusBadgeText.Text = status; _lastStatusText = status; }
            if (_lastDateText != date) { _dateText.Text = date; _lastDateText = date; }
            var expectedDateVis = _overlay ? Visibility.Collapsed : Visibility.Visible;
            if (_dateText.Visibility != expectedDateVis) _dateText.Visibility = expectedDateVis;
        }

        // Smooth seconds / countdown progress bar (ScaleTransform avoids ever widening Auto-sized cards)
        double fraction = _options.Mode == ProjectionClockMode.CurrentTime
            ? (now.Second + now.Millisecond / 1000.0) / 60.0
            : Math.Clamp(_options.Timer.Remaining.TotalSeconds / Math.Max(1.0, _options.DurationSeconds), 0, 1);
        _progressScale.ScaleX = Math.Clamp(fraction, 0.015, 1.0);
        var targetFill = expiredCountdown
            ? ExpiredProgressBrush
            : (_accentProgressBrush ??= CreateFrozenBrush(ResolvePalette(_options.Palette).AccentMain));
        if (!ReferenceEquals(_progressFill.Background, targetFill))
            _progressFill.Background = targetFill;
    }

    private void UpdateDigitSlots(string text, Brush foreground, bool animateChanges)
    {
        if (_slots.Count != text.Length)
        {
            _slots.Clear();
            _digitsRow.Children.Clear();
            for (int i = 0; i < text.Length; i++)
            {
                bool isColon = text[i] == ':';
                var slot = new DigitSlot(_currentDigitSize, _currentDigitWeight, foreground, isColon);
                slot.SetChar(text[i], animate: false);
                _slots.Add(slot);
                _digitsRow.Children.Add(slot);
            }
            return;
        }

        for (int i = 0; i < text.Length; i++)
        {
            _slots[i].SetForeground(foreground);
            _slots[i].SetChar(text[i], animateChanges && text[i] != ':');
        }
    }

    private void BuildDesignLayout(ProjectionClockOptions options, PaletteColors palette, bool overlay)
    {
        // Detach shared controls cleanly before re-parenting into the active design layout
        DetachFromParent(_digitsRow);
        DetachFromParent(_ampmBadge);
        DetachFromParent(_headerText);
        DetachFromParent(_statusBadgeText);
        DetachFromParent(_dateText);
        DetachFromParent(_progressTrack);
        DetachFromParent(_liveDot);
        _slots.Clear();
        _digitsRow.Children.Clear();

        var accentBrush = new SolidColorBrush(palette.AccentMain);
        var accentLightBrush = new SolidColorBrush(palette.AccentLight);
        var cardBgBrush = new SolidColorBrush(palette.CardBg);
        var cardInkBrush = new SolidColorBrush(palette.CardInk);
        var darkPanelBrush = new SolidColorBrush(palette.DarkPanelBg);
        var subtleBorder = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));

        var timeComposite = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        timeComposite.Children.Add(_digitsRow);
        timeComposite.Children.Add(_ampmBadge);

        switch (options.Design)
        {
            case ClockDesign.BroadcastDual:
            {
                _currentDigitSize = overlay ? 68 : 196;
                _currentDigitWeight = FontWeights.Bold;
                _currentDigitBrush = cardInkBrush;

                _cardShell.CornerRadius = new CornerRadius(overlay ? 10 : 16);
                _cardShell.BorderThickness = new Thickness(0);
                _cardShell.Background = cardBgBrush;
                _cardShell.ClipToBounds = true;

                var outer = new Grid();
                outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // Clean typographic brand strip (no logo)
                var strip = new Border
                {
                    Background = accentBrush,
                    Padding = overlay ? new Thickness(16, 14, 16, 14) : new Thickness(34, 30, 34, 30),
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                var stripLabel = new TextBlock
                {
                    Text = options.Mode == ProjectionClockMode.CurrentTime ? "HORA" : "TIEMPO",
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = overlay ? 18 : 26,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                if (!overlay)
                    stripLabel.LayoutTransform = new RotateTransform(-90);
                strip.Child = stripLabel;
                Grid.SetColumn(strip, 0);
                outer.Children.Add(strip);

                // Right high-contrast clock block
                var mainHost = new Grid();
                var content = new StackPanel
                {
                    Margin = overlay ? new Thickness(24, 14, 26, 18) : new Thickness(64, 42, 68, 52),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var metaRow = new DockPanel { Margin = new Thickness(0, 0, 0, overlay ? 4 : 12) };
                _statusBadgeText.FontSize = overlay ? 14 : 22;
                _statusBadgeText.Foreground = accentBrush;
                _statusBadgeText.Margin = new Thickness(overlay ? 16 : 36, 0, 0, 0);
                DockPanel.SetDock(_statusBadgeText, Dock.Right);
                metaRow.Children.Add(_statusBadgeText);

                _dateText.FontSize = overlay ? 15 : 24;
                _dateText.Foreground = new SolidColorBrush(Color.FromArgb(190, palette.CardInk.R, palette.CardInk.G, palette.CardInk.B));
                metaRow.Children.Add(_dateText);
                content.Children.Add(metaRow);

                _ampmBadge.Background = accentBrush;
                _ampmBadge.CornerRadius = new CornerRadius(overlay ? 5 : 9);
                _ampmBadge.Padding = overlay ? new Thickness(9, 4, 9, 4) : new Thickness(18, 9, 18, 9);
                _ampmBadge.Margin = new Thickness(overlay ? 12 : 26, 0, 0, 0);
                _ampmText.FontSize = overlay ? 18 : 38;
                _ampmText.Foreground = Brushes.White;

                content.Children.Add(timeComposite);
                mainHost.Children.Add(content);

                _progressTrack.Height = overlay ? 4 : 7;
                _progressTrack.Background = new SolidColorBrush(Color.FromArgb(26, palette.CardInk.R, palette.CardInk.G, palette.CardInk.B));
                _progressFill.Height = _progressTrack.Height;
                mainHost.Children.Add(_progressTrack);

                Grid.SetColumn(mainHost, 1);
                outer.Children.Add(mainHost);
                _cardShell.Child = outer;
                break;
            }

            case ClockDesign.StudioStripe:
            {
                _currentDigitSize = overlay ? 70 : 204;
                _currentDigitWeight = FontWeights.SemiBold;
                _currentDigitBrush = Brushes.White;

                _cardShell.CornerRadius = new CornerRadius(overlay ? 8 : 12);
                _cardShell.Background = darkPanelBrush;
                _cardShell.BorderBrush = subtleBorder;
                _cardShell.BorderThickness = new Thickness(1.5);
                _cardShell.ClipToBounds = true;

                var outer = new Grid();
                outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var stripe = new Border
                {
                    Width = overlay ? 7 : 13,
                    Background = new LinearGradientBrush(palette.AccentLight, palette.AccentMain, new Point(0.5, 0), new Point(0.5, 1))
                };
                Grid.SetColumn(stripe, 0);
                outer.Children.Add(stripe);

                var body = new StackPanel
                {
                    Margin = overlay ? new Thickness(24, 14, 28, 16) : new Thickness(62, 42, 72, 46)
                };

                _headerText.FontSize = overlay ? 15 : 24;
                _headerText.Foreground = accentLightBrush;
                _headerText.Margin = new Thickness(0, 0, 0, overlay ? 4 : 10);
                body.Children.Add(_headerText);

                _ampmBadge.Background = new SolidColorBrush(Color.FromArgb(42, palette.AccentLight.R, palette.AccentLight.G, palette.AccentLight.B));
                _ampmBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(120, palette.AccentLight.R, palette.AccentLight.G, palette.AccentLight.B));
                _ampmBadge.BorderThickness = new Thickness(1.5);
                _ampmBadge.CornerRadius = new CornerRadius(overlay ? 5 : 9);
                _ampmBadge.Padding = overlay ? new Thickness(9, 4, 9, 4) : new Thickness(18, 8, 18, 8);
                _ampmBadge.Margin = new Thickness(overlay ? 12 : 24, 0, 0, 0);
                _ampmText.FontSize = overlay ? 18 : 36;
                _ampmText.Foreground = accentLightBrush;

                body.Children.Add(timeComposite);

                if (!overlay)
                {
                    body.Children.Add(new Border
                    {
                        Height = 1.5,
                        Background = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255)),
                        Margin = new Thickness(0, 22, 0, 16)
                    });
                    var foot = new DockPanel();
                    _statusBadgeText.FontSize = 22;
                    _statusBadgeText.Foreground = accentLightBrush;
                    DockPanel.SetDock(_statusBadgeText, Dock.Right);
                    foot.Children.Add(_statusBadgeText);
                    _dateText.FontSize = 24;
                    _dateText.Foreground = new SolidColorBrush(Color.FromRgb(215, 224, 236));
                    foot.Children.Add(_dateText);
                    body.Children.Add(foot);
                }

                Grid.SetColumn(body, 1);
                outer.Children.Add(body);
                _cardShell.Child = outer;
                break;
            }

            default: // LiveCapsule
            {
                _currentDigitSize = overlay ? 66 : 194;
                _currentDigitWeight = FontWeights.Bold;
                _currentDigitBrush = Brushes.White;

                _cardShell.CornerRadius = new CornerRadius(overlay ? 14 : 20);
                _cardShell.Background = darkPanelBrush;
                _cardShell.BorderBrush = new SolidColorBrush(Color.FromArgb(115, palette.AccentLight.R, palette.AccentLight.G, palette.AccentLight.B));
                _cardShell.BorderThickness = new Thickness(overlay ? 1.5 : 2);
                _cardShell.ClipToBounds = true;

                var body = new StackPanel
                {
                    Margin = overlay ? new Thickness(24, 14, 26, 16) : new Thickness(68, 44, 72, 48)
                };

                var topBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, overlay ? 4 : 12) };
                _liveDot.Width = _liveDot.Height = overlay ? 10 : 14;
                _liveDot.Fill = accentLightBrush;
                _liveDot.Margin = new Thickness(0, 0, overlay ? 8 : 14, 0);
                topBar.Children.Add(_liveDot);

                _dateText.FontSize = overlay ? 15 : 24;
                _dateText.Foreground = new SolidColorBrush(Color.FromRgb(210, 224, 240));
                topBar.Children.Add(_dateText);
                body.Children.Add(topBar);

                _ampmBadge.Background = accentBrush;
                _ampmBadge.CornerRadius = new CornerRadius(overlay ? 6 : 10);
                _ampmBadge.Padding = overlay ? new Thickness(9, 4, 9, 4) : new Thickness(18, 9, 18, 9);
                _ampmBadge.Margin = new Thickness(overlay ? 12 : 26, 0, 0, 0);
                _ampmText.FontSize = overlay ? 18 : 36;
                _ampmText.Foreground = Brushes.White;

                body.Children.Add(timeComposite);
                _cardShell.Child = body;
                break;
            }
        }
    }

    private static void DetachFromParent(UIElement element)
    {
        if (VisualTreeHelper.GetParent(element) is Panel panel) panel.Children.Remove(element);
        else if (VisualTreeHelper.GetParent(element) is Decorator decorator) decorator.Child = null;
    }

    private static PaletteColors ResolvePalette(ClockPalette palette) => palette switch
    {
        ClockPalette.StudioDark => new(
            AccentMain: Color.FromRgb(14, 165, 233),
            AccentLight: Color.FromRgb(125, 211, 252),
            CardBg: Color.FromRgb(15, 23, 42),
            CardInk: Color.FromRgb(248, 250, 252),
            DarkPanelBg: Color.FromArgb(236, 12, 16, 26),
            BgTop: Color.FromRgb(7, 10, 16),
            BgMid: Color.FromRgb(17, 24, 39),
            BgBottom: Color.FromRgb(7, 9, 15),
            Glow1: Color.FromArgb(64, 56, 189, 248),
            Glow2: Color.FromArgb(36, 148, 163, 184)),
        ClockPalette.Teal => new(
            AccentMain: Color.FromRgb(13, 148, 136),
            AccentLight: Color.FromRgb(45, 212, 191),
            CardBg: Colors.White,
            CardInk: Color.FromRgb(6, 38, 38),
            DarkPanelBg: Color.FromArgb(234, 7, 25, 28),
            BgTop: Color.FromRgb(4, 23, 26),
            BgMid: Color.FromRgb(10, 44, 50),
            BgBottom: Color.FromRgb(4, 18, 20),
            Glow1: Color.FromArgb(88, 20, 184, 166),
            Glow2: Color.FromArgb(48, 56, 189, 248)),
        ClockPalette.RoyalBlue => new(
            AccentMain: Color.FromRgb(37, 99, 235),
            AccentLight: Color.FromRgb(96, 165, 250),
            CardBg: Colors.White,
            CardInk: Color.FromRgb(11, 22, 53),
            DarkPanelBg: Color.FromArgb(236, 10, 18, 42),
            BgTop: Color.FromRgb(6, 13, 36),
            BgMid: Color.FromRgb(15, 31, 77),
            BgBottom: Color.FromRgb(6, 12, 31),
            Glow1: Color.FromArgb(95, 37, 99, 235),
            Glow2: Color.FromArgb(56, 96, 165, 250)),
        _ => new( // BroadcastBlue
            AccentMain: Color.FromRgb(0, 149, 217),
            AccentLight: Color.FromRgb(56, 189, 248),
            CardBg: Colors.White,
            CardInk: Color.FromRgb(9, 27, 51),
            DarkPanelBg: Color.FromArgb(234, 8, 20, 38),
            BgTop: Color.FromRgb(5, 21, 41),
            BgMid: Color.FromRgb(10, 39, 73),
            BgBottom: Color.FromRgb(6, 18, 33),
            Glow1: Color.FromArgb(96, 0, 149, 217),
            Glow2: Color.FromArgb(56, 56, 189, 248))
    };

    private static Brush CreateFullscreenBackground(PaletteColors palette)
    {
        var group = new DrawingGroup();
        var baseGrad = new LinearGradientBrush(palette.BgTop, palette.BgBottom, new Point(0, 0), new Point(1, 1));
        baseGrad.GradientStops.Add(new GradientStop(palette.BgMid, 0.52));
        group.Children.Add(new GeometryDrawing(baseGrad, null, new RectangleGeometry(new Rect(0, 0, StageWidth, StageHeight))));

        var glow1 = new RadialGradientBrush(palette.Glow1, Color.FromArgb(0, palette.Glow1.R, palette.Glow1.G, palette.Glow1.B))
        {
            Center = new Point(0.24, 0.28), GradientOrigin = new Point(0.24, 0.28), RadiusX = 0.48, RadiusY = 0.56
        };
        group.Children.Add(new GeometryDrawing(glow1, null, new RectangleGeometry(new Rect(0, 0, StageWidth, StageHeight))));

        var glow2 = new RadialGradientBrush(palette.Glow2, Color.FromArgb(0, palette.Glow2.R, palette.Glow2.G, palette.Glow2.B))
        {
            Center = new Point(0.78, 0.74), GradientOrigin = new Point(0.78, 0.74), RadiusX = 0.50, RadiusY = 0.58
        };
        group.Children.Add(new GeometryDrawing(glow2, null, new RectangleGeometry(new Rect(0, 0, StageWidth, StageHeight))));

        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    private static Brush CreateStudioLinesBrush()
    {
        var group = new DrawingGroup();
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), 1.2);
        group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(0, 64), new Point(64, 0))));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 64, 64),
            ViewportUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    public void Dispose()
    {
        _disposed = true;
        _tick.Stop();
        CancelTransitions();
        _options = null;
    }

    private sealed class DigitSlot : Border
    {
        private static readonly CubicEase SlotEase = CreateFrozenCubicEase(EasingMode.EaseOut);
        private readonly TextBlock _text;
        private readonly TranslateTransform _translate = new();
        private readonly double _fontSize;
        private char _current;

        public DigitSlot(double fontSize, FontWeight weight, Brush foreground, bool isColon)
        {
            _fontSize = fontSize;
            ClipToBounds = true;
            VerticalAlignment = VerticalAlignment.Center;
            _text = new TextBlock
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = fontSize,
                FontWeight = weight,
                Foreground = foreground,
                TextAlignment = TextAlignment.Center,
                RenderTransform = _translate,
                LineHeight = fontSize * 1.04,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Opacity = isColon ? 0.76 : 1.0
            };
            Width = isColon ? fontSize * 0.30 : fontSize * 0.58;
            Child = _text;
        }

        public void SetForeground(Brush brush)
        {
            if (ReferenceEquals(_text.Foreground, brush)) return;
            _text.Foreground = brush;
        }

        public void SetChar(char value, bool animate)
        {
            if (_current == value && !string.IsNullOrEmpty(_text.Text)) return;
            _current = value;
            _text.Text = value.ToString();
            if (!animate) return;

            _translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(_fontSize * 0.48, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = SlotEase });
            _text.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0.18, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = SlotEase });
        }

        public void AnimateStaggerIn(TimeSpan delay, double offsetY)
        {
            _translate.Y = offsetY;
            _text.Opacity = 0;
            _translate.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(offsetY, 0, TimeSpan.FromMilliseconds(480)) { BeginTime = delay, EasingFunction = EnterEase });
            _text.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, _current == ':' ? 0.76 : 1.0, TimeSpan.FromMilliseconds(320)) { BeginTime = delay, EasingFunction = EnterEase });
        }
    }
}
