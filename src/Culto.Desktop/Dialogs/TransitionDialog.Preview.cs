using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed partial class TransitionDialog
{
    private ProjectionSurface? _transitionPreview;
    private readonly TransitionVisualEngine _previewEngine = new();
    private readonly Image _previewIncoming = new() { Stretch = Stretch.UniformToFill };
    private readonly Image _previewOutgoing = new() { Stretch = Stretch.UniformToFill };
    private readonly Grid _previewStage = new() { ClipToBounds = true, Background = Brushes.Black };
    private Border _previewHost = null!;
    private Slider _previewScrubber = null!;
    private TextBlock _previewScrubberValue = null!;
    private TextBlock _previewStatus = null!;
    private Button _previewPlayButton = null!;
    private string? _previewFolder;
    private bool _previewPlaying;
    private bool _scrubberUpdating;
    private DispatcherTimer? _previewAnimTimer;
    private readonly Stopwatch _previewClock = new();
    private BitmapSource _previewBitmapA = null!;
    private BitmapSource _previewBitmapB = null!;

    private void BuildTransitionPreview(Panel parent)
    {
        _previewBitmapA = PreviewImage("BIENVENIDOS", "Un nuevo comienzo", Color.FromRgb(37, 76, 73));
        _previewBitmapB = PreviewImage("ALABANZA", "Cantemos juntos", Color.FromRgb(73, 53, 102));

        _previewIncoming.Source = _previewBitmapB;
        _previewOutgoing.Source = _previewBitmapA;
        _previewStage.Children.Add(_previewIncoming);
        _previewStage.Children.Add(_previewOutgoing);
        Panel.SetZIndex(_previewEngine.OverlayRoot, 950);
        _previewStage.Children.Add(_previewEngine.OverlayRoot);

        _previewHost = new Border
        {
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(16),
            ClipToBounds = true,
            Child = _previewStage
        };
        parent.Children.Add(new AspectRatioBox { Child = _previewHost, MaxHeight = 235, Margin = new Thickness(0, 8, 0, 0) });

        // Interactive 0% - 100% scrubber bar directly below the live preview canvas.
        var scrubHeader = new DockPanel { Margin = new Thickness(0, 12, 0, 4) };
        _previewScrubberValue = Text("0%", 12, PrimaryText, bold: true);
        _previewScrubberValue.Name = "PreviewScrubberValue";
        DockPanel.SetDock(_previewScrubberValue, Dock.Right);
        scrubHeader.Children.Add(_previewScrubberValue);
        scrubHeader.Children.Add(Text("Recorrer transición manualmente", 12, Muted, bold: true));
        parent.Children.Add(scrubHeader);

        _previewScrubber = new Slider
        {
            Name = "PreviewScrubber",
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Foreground = Primary
        };
        _previewScrubber.SetResourceReference(StyleProperty, "EditorSlider");
        _previewScrubber.ValueChanged += (_, e) =>
        {
            if (_scrubberUpdating) return;
            StopPreviewAnimation();
            RenderScrubPreview(e.NewValue / 100.0);
        };
        parent.Children.Add(_previewScrubber);

        _previewStatus = Text("Listo · Arrastra la barra o pulsa Probar", 12, Muted);
        _previewStatus.Margin = new Thickness(0, 8, 0, 10);
        _previewPlayButton = Button("▶  Probar transición", "PreviewTransition", () => { }, primary: true);
        _previewPlayButton.Height = 38;
        _previewPlayButton.Margin = new Thickness(0, 8, 0, 0);
        parent.Children.Add(_previewPlayButton);
        parent.Children.Add(_previewStatus);

        _previewStage.SizeChanged += (_, _) =>
        {
            if (!_previewPlaying && _previewScrubber.Value > 0)
                RenderScrubPreview(_previewScrubber.Value / 100.0);
        };

        _previewPlayButton.Click += async (_, _) => await PlayPreviewAsync();

        Closed += (_, _) =>
        {
            StopPreviewAnimation();
            _previewEngine.Dispose();
            _transitionPreview?.Dispose();
            if (_previewFolder is null) return;
            try
            {
                foreach (var name in new[] { "Escena A.png", "Escena B.png" }) File.Delete(Path.Combine(_previewFolder, name));
                Directory.Delete(_previewFolder);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
    }

    private void RefreshLiveScrubPreview(bool revealAtMidpointIfIdle = false)
    {
        if (_previewScrubber is null || _previewPlaying) return;
        if (revealAtMidpointIfIdle && _previewScrubber.Value < 1 && _draft.Kind is not ("Cut" or "Dissolve"))
        {
            _scrubberUpdating = true;
            try { _previewScrubber.Value = 50; }
            finally { _scrubberUpdating = false; }
        }
        if (_previewScrubber.Value > 0.5)
            RenderScrubPreview(_previewScrubber.Value / 100.0);
        else
            ResetScrubPreview();
    }

    private void RenderScrubPreview(double progress)
    {
        if (!ReferenceEquals(_previewHost.Child, _previewStage))
            _previewHost.Child = _previewStage;

        progress = Math.Clamp(progress, 0, 1);
        _previewScrubberValue.Text = $"{(int)Math.Round(progress * 100)}%";
        var opt = Options;
        var w = _previewStage.ActualWidth > 1 ? _previewStage.ActualWidth : 520;
        var h = _previewStage.ActualHeight > 1 ? _previewStage.ActualHeight : 292;

        // For Move in manual scrubber, show a directional slide glide so scrubbing stays immediate;
        // full native libobs Move plays when clicking "Probar transición".
        var previewOpt = opt.Kind == "Move" ? opt with { Kind = "Slide" } : opt;
        _previewEngine.Apply(_previewOutgoing, _previewIncoming, progress, w, h, previewOpt, _logoPath);
        _previewStatus.Text = opt.Kind == "Move"
            ? $"Vista rápida {(int)Math.Round(progress * 100)}% · Pulsa Probar para motor OBS Move completo"
            : $"Cuadro en {(int)Math.Round(progress * 100)}% · {TransitionCatalog.DisplayName(opt.Kind)}";
    }

    private void ResetScrubPreview()
    {
        _previewEngine.Reset(_previewOutgoing, _previewIncoming);
        _previewOutgoing.Opacity = 1;
        _previewIncoming.Opacity = 1;
        if (_previewScrubberValue is not null) _previewScrubberValue.Text = "0%";
        if (_previewStatus is not null) _previewStatus.Text = "Listo · Arrastra la barra o pulsa Probar";
    }

    private void StopPreviewAnimation()
    {
        if (_previewAnimTimer is not null)
        {
            _previewAnimTimer.Stop();
            _previewAnimTimer = null;
        }
        _previewPlaying = false;
        if (_previewPlayButton is not null) _previewPlayButton.IsEnabled = true;
    }

    private async Task PlayPreviewAsync()
    {
        if (_previewPlaying) return;
        var opt = Options;
        if (opt.Kind == "Move")
        {
            await PlayNativeMovePreviewAsync(opt);
            return;
        }

        _previewPlaying = true;
        _previewPlayButton.IsEnabled = false;
        if (!ReferenceEquals(_previewHost.Child, _previewStage))
            _previewHost.Child = _previewStage;

        var durationMs = opt.Kind == "Cut" ? 180 : Math.Max(100, opt.DurationMilliseconds);
        _previewStatus.Text = $"Reproduciendo {TransitionCatalog.DisplayName(opt.Kind)}…";
        _previewClock.Restart();

        _previewAnimTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            if (!IsVisible) { StopPreviewAnimation(); return; }
            var progress = Math.Clamp(_previewClock.Elapsed.TotalMilliseconds / durationMs, 0, 1);
            _scrubberUpdating = true;
            try { _previewScrubber.Value = progress * 100.0; }
            finally { _scrubberUpdating = false; }

            var w = _previewStage.ActualWidth > 1 ? _previewStage.ActualWidth : 520;
            var h = _previewStage.ActualHeight > 1 ? _previewStage.ActualHeight : 292;
            _previewEngine.Apply(_previewOutgoing, _previewIncoming, progress, w, h, opt, _logoPath);
            _previewScrubberValue.Text = $"{(int)Math.Round(progress * 100)}%";

            if (progress >= 1.0)
            {
                StopPreviewAnimation();
                _previewStatus.Text = "Vista previa terminada";
            }
        }, Dispatcher);
        _previewAnimTimer.Start();
    }

    private async Task PlayNativeMovePreviewAsync(TransitionOptions opt)
    {
        _previewPlaying = true;
        _previewPlayButton.IsEnabled = false;
        try
        {
            if (_transitionPreview is null)
            {
                _transitionPreview = new ProjectionSurface { Volume = 0 };
                _transitionPreview.PlaybackError += message => _previewStatus.Text = message;
            }
            _previewHost.Child = _transitionPreview;
            _previewFolder ??= Path.Combine(Path.GetTempPath(), "CultoTransitionPreview-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_previewFolder);
            Cue Sample(string name, BitmapSource bitmap)
            {
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                var path = Path.Combine(_previewFolder!, name + ".png"); using (var stream = File.Create(path)) encoder.Save(stream);
                return new Cue { Kind = CueKind.Image, Title = name, FilePath = path };
            }
            var from = Sample("Escena A", _previewBitmapA); var to = Sample("Escena B", _previewBitmapB);
            _transitionPreview.Transitions = opt with { AudioFadeInMilliseconds = 0, AudioFadeOutMilliseconds = 0 };
            _transitionPreview.ShowCue(from); UpdateLayout(); await Task.Delay(80);
            if (!IsVisible) return;
            _previewStatus.Text = "Reproduciendo vista previa OBS Move…";
            _transitionPreview.TransitionTo(to);
            var deadline = DateTime.UtcNow.AddSeconds(35);
            while (_transitionPreview.IsTransitioning && IsVisible && DateTime.UtcNow < deadline) await Task.Delay(25);
            if (_previewStatus.Text == "Reproduciendo vista previa OBS Move…")
                _previewStatus.Text = _transitionPreview.IsTransitioning ? "El motor no terminó la vista previa." : "Vista previa terminada";
        }
        catch (Exception error) { _previewStatus.Text = "No se pudo mostrar la vista previa: " + error.Message; }
        finally { _previewPlaying = false; _previewPlayButton.IsEnabled = true; }
    }

    private static BitmapSource PreviewImage(string kicker, string title, Color color)
    {
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(color, Color.FromRgb(13, 20, 29), 90), null, new Rect(0, 0, 960, 540));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), null, new Point(760, 120), 75, 75);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(65, 132, 174, 166)), null, Geometry.Parse("M0,430 L190,190 400,410 630,200 960,455 960,540 0,540 Z"));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(110, 13, 28, 33)), null, Geometry.Parse("M0,470 L300,330 530,480 810,280 960,400 960,540 0,540 Z"));
            void Label(string text, double size, Brush brush, double y)
            {
                var formatted = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, 1);
                dc.DrawText(formatted, new Point((960 - formatted.Width) / 2, y));
            }
            Label(kicker, 18, JadeText, 210); Label(title, 48, Brushes.White, 247);
        }
        var bitmap = new RenderTargetBitmap(960, 540, 96, 96, PixelFormats.Pbgra32); bitmap.Render(drawing); bitmap.Freeze(); return bitmap;
    }
}
