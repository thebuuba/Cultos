using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AvalonDock.Layout;

namespace Culto.Desktop;

public partial class MainWindow
{
    private enum TourPlacement { Right, Left, Bottom, Top }

    private sealed record GuidedTourStep(
        string Title,
        string Body,
        string Tip,
        Func<FrameworkElement?> ResolveTarget,
        TourPlacement PreferredPlacement,
        string? ActivatePanelId = null,
        double Padding = 8);

    private GuidedTourStep[]? _guidedTourSteps;
    private int _guidedTourIndex;
    private bool _guidedTourActive;
    private bool _guidedTourMarkCompleted;

    private void StartGuidedTourClick(object sender, RoutedEventArgs e) => StartGuidedTour(markCompletedOnClose: false);

    public void StartGuidedTour(bool markCompletedOnClose = false)
    {
        if (!_ready || _closing) return;
        _guidedTourSteps ??= BuildGuidedTourSteps();
        _guidedTourMarkCompleted = markCompletedOnClose;
        _guidedTourIndex = 0;
        _guidedTourActive = true;
        GuidedTourOverlay.Visibility = Visibility.Visible;
        ShowGuidedTourStep(0);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!_guidedTourActive) return;
            PositionGuidedTourSpotlight();
            GuidedTourNextButton.Focus();
        }));
    }

    private GuidedTourStep[] BuildGuidedTourSteps() =>
    [
        new(
            "Escenas rápidas",
            "Aquí tienes tus pantallas fijas: Logo, Logos variados, Fondo negro, Video, YouTube, Navegador y PowerPoint.",
            "Un clic prepara en Vista previa · Doble clic proyecta al instante · Clic derecho para editar o agregar escenas.",
            () => ScenesPanel,
            TourPlacement.Right,
            ActivatePanelId: "scenes",
            Padding: 6),
        new(
            "Vista previa y En pantalla",
            "A la izquierda preparas el siguiente canto, versículo o video sin interrumpir el culto; a la derecha ves exactamente lo que sale al proyector.",
            "Haz doble clic sobre cualquiera de los dos monitores para abrirlo en pantalla grande.",
            () => ProductionPanel,
            TourPlacement.Bottom,
            Padding: 4),
        new(
            "Proyectar y transiciones",
            "Cuando tengas listo el contenido en Vista previa, pulsa Proyectar para enviarlo a pantalla con la transición elegida.",
            "Atajo rápido: la tecla F5 proyecta al instante. Usa el ícono de engranaje para ajustar la duración y reglas.",
            () => TransitionCenter,
            TourPlacement.Bottom,
            Padding: 8),
        new(
            "Conectar el proyector (HDMI)",
            "Elige aquí la pantalla del proyector y activa este interruptor en azul para encender la salida real.",
            "Mientras esté apagado puedes ensayar todo en esta PC sin mostrar nada en el proyector.",
            () => OutputSelectorPill,
            TourPlacement.Top,
            Padding: 8),
        new(
            "Orden del culto",
            "Arma aquí la secuencia completa del servicio: himnos, citas bíblicas, videos, presentaciones y notas privadas.",
            "Puedes arrastrar los elementos para reordenarlos o usar + Nota para recordatorios que solo ves tú.",
            () => OrderPanel,
            TourPlacement.Right,
            ActivatePanelId: "order",
            Padding: 6),
        new(
            "Medios, Himnario, Biblia y PowerPoint",
            "En los paneles de contenido encuentras tus videos e imágenes, himnos, la Biblia completa, presentaciones de PowerPoint y notas.",
            "En Biblia usa ← y → para moverte entre libro, capítulo y versículo, y Enter para proyectar sin soltar el teclado.",
            () => FindFirstVisibleElement(MediaPanel, BiblePanel, SourcesPanel, PowerPointPanel),
            TourPlacement.Top,
            ActivatePanelId: "media",
            Padding: 6),
        new(
            "Todo se guarda automáticamente",
            "Cambia el nombre del culto arriba si deseas, organiza los paneles desde Vista y repite esta guía cuando quieras en Configuración → Guía rápida interactiva.",
            "¡Listo! Ya conoces lo esencial para dirigir tu culto con tranquilidad.",
            () => PlanNameBox.Parent as FrameworkElement ?? PlanNameBox,
            TourPlacement.Bottom,
            Padding: 10)
    ];

    private static FrameworkElement? FindFirstVisibleElement(params FrameworkElement?[] candidates) =>
        candidates.FirstOrDefault(e => e is not null && e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0);

    private void ShowGuidedTourStep(int index)
    {
        if (_guidedTourSteps is null || _guidedTourSteps.Length == 0) return;
        _guidedTourIndex = Math.Clamp(index, 0, _guidedTourSteps.Length - 1);
        var step = _guidedTourSteps[_guidedTourIndex];

        if (!string.IsNullOrWhiteSpace(step.ActivatePanelId))
            TryActivateTourPanel(step.ActivatePanelId);

        GuidedTourStepLabel.Text = $"Paso {_guidedTourIndex + 1} de {_guidedTourSteps.Length}";
        GuidedTourTitle.Text = step.Title;
        GuidedTourBody.Text = step.Body;
        GuidedTourTip.Text = step.Tip;
        GuidedTourTipBox.Visibility = string.IsNullOrWhiteSpace(step.Tip) ? Visibility.Collapsed : Visibility.Visible;
        GuidedTourPrevButton.Visibility = _guidedTourIndex == 0 ? Visibility.Collapsed : Visibility.Visible;
        GuidedTourNextButton.Content = _guidedTourIndex == _guidedTourSteps.Length - 1 ? "¡Listo!" : "Siguiente";
        GuidedTourSkipButton.Visibility = _guidedTourIndex == _guidedTourSteps.Length - 1 ? Visibility.Collapsed : Visibility.Visible;

        RebuildGuidedTourDots();
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(PositionGuidedTourSpotlight));
    }

    private void TryActivateTourPanel(string panelId)
    {
        try
        {
            var anchor = WorkspaceDock.Layout.Descendents()
                .OfType<AvalonDock.Layout.LayoutAnchorable>()
                .FirstOrDefault(p => p.ContentId == panelId);
            if (anchor is not null && !anchor.IsHidden)
                anchor.IsSelected = true;
        }
        catch { /* Keep tour resilient even if user customized/hid a panel. */ }
    }

    private void RebuildGuidedTourDots()
    {
        GuidedTourDots.Children.Clear();
        if (_guidedTourSteps is null) return;
        var activeBrush = (Brush)FindResource("AccentBrush");
        var inactiveBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
        var focusBrush = (Brush)FindResource("FocusSurfaceBrush");
        for (var i = 0; i < _guidedTourSteps.Length; i++)
        {
            var stepIndex = i;
            var active = i == _guidedTourIndex;
            var pill = new FrameworkElementFactory(typeof(Border));
            pill.SetValue(Border.WidthProperty, active ? 18.0 : 6.0);
            pill.SetValue(Border.HeightProperty, 6.0);
            pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            pill.SetValue(Border.BackgroundProperty, active ? activeBrush : inactiveBrush);

            var frame = new FrameworkElementFactory(typeof(Border), "DotFrame");
            frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            frame.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            frame.SetValue(Border.PaddingProperty, new Thickness(1.5, 4, 1.5, 4));
            frame.AppendChild(pill);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            var focusTrigger = new Trigger { Property = KeyboardFocusCue.IsVisibleProperty, Value = true };
            focusTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, focusBrush, "DotFrame"));
            template.Triggers.Add(focusTrigger);
            var focusRing = new Style(typeof(Button));
            focusRing.Setters.Add(new Setter(Control.TemplateProperty, template));
            focusRing.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var dot = new Button
            {
                Style = focusRing,
                Focusable = true,
                MinWidth = 0,
                MinHeight = 0,
                Margin = new Thickness(1, 0, 1, 0),
                Cursor = Cursors.Hand,
                ToolTip = $"Paso {stepIndex + 1}",
                Background = active ? activeBrush : inactiveBrush
            };
            dot.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space)
                {
                    e.Handled = true;
                    ShowGuidedTourStep(stepIndex);
                }
            };
            AutomationProperties.SetName(dot, $"Ir al paso {stepIndex + 1} de {_guidedTourSteps.Length}");
            dot.Click += (_, _) => ShowGuidedTourStep(stepIndex);
            GuidedTourDots.Children.Add(dot);
        }
    }

    private void PositionGuidedTourSpotlight()
    {
        if (!_guidedTourActive || _guidedTourSteps is null) return;
        var hostWidth = WindowRoot.ActualWidth;
        var hostHeight = WindowRoot.ActualHeight;
        if (hostWidth <= 0 || hostHeight <= 0) return;

        var step = _guidedTourSteps[_guidedTourIndex];
        var target = step.ResolveTarget();
        Rect? hole = null;

        if (target is not null && target.IsVisible && target.ActualWidth > 0 && target.ActualHeight > 0
            && target.IsDescendantOf(WindowRoot))
        {
            try
            {
                var topLeft = target.TransformToAncestor(WindowRoot).Transform(new Point(0, 0));
                var pad = step.Padding;
                var x = Math.Max(4, topLeft.X - pad);
                var y = Math.Max(4, topLeft.Y - pad);
                var w = Math.Min(hostWidth - x - 4, target.ActualWidth + pad * 2);
                var h = Math.Min(hostHeight - y - 4, target.ActualHeight + pad * 2);
                if (w > 8 && h > 8) hole = new Rect(x, y, w, h);
            }
            catch { hole = null; }
        }

        var full = new RectangleGeometry(new Rect(0, 0, hostWidth, hostHeight));
        if (hole is { } rect)
        {
            var cutout = new RectangleGeometry(rect, 12, 12);
            GuidedTourBackdrop.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, cutout);
            GuidedTourRing.Visibility = Visibility.Visible;
            Canvas.SetLeft(GuidedTourRing, rect.X);
            Canvas.SetTop(GuidedTourRing, rect.Y);
            GuidedTourRing.Width = rect.Width;
            GuidedTourRing.Height = rect.Height;
        }
        else
        {
            GuidedTourBackdrop.Data = full;
            GuidedTourRing.Visibility = Visibility.Collapsed;
        }

        GuidedTourCard.Measure(new Size(GuidedTourCard.Width, hostHeight));
        var cardWidth = GuidedTourCard.Width;
        var cardHeight = GuidedTourCard.DesiredSize.Height > 0 ? GuidedTourCard.DesiredSize.Height : 230;
        const double margin = 16;
        const double gap = 14;

        double left, top;
        if (hole is not { } targetRect)
        {
            left = (hostWidth - cardWidth) / 2;
            top = (hostHeight - cardHeight) / 2;
        }
        else
        {
            var placements = step.PreferredPlacement switch
            {
                TourPlacement.Right => new[] { TourPlacement.Right, TourPlacement.Left, TourPlacement.Bottom, TourPlacement.Top },
                TourPlacement.Left => new[] { TourPlacement.Left, TourPlacement.Right, TourPlacement.Bottom, TourPlacement.Top },
                TourPlacement.Top => new[] { TourPlacement.Top, TourPlacement.Bottom, TourPlacement.Right, TourPlacement.Left },
                _ => new[] { TourPlacement.Bottom, TourPlacement.Top, TourPlacement.Right, TourPlacement.Left }
            };

            TourPlacement chosen = placements[0];
            foreach (var p in placements)
            {
                var fits = p switch
                {
                    TourPlacement.Right => targetRect.Right + gap + cardWidth + margin <= hostWidth,
                    TourPlacement.Left => targetRect.Left - gap - cardWidth >= margin,
                    TourPlacement.Bottom => targetRect.Bottom + gap + cardHeight + margin <= hostHeight,
                    TourPlacement.Top => targetRect.Top - gap - cardHeight >= margin,
                    _ => false
                };
                if (fits) { chosen = p; break; }
            }

            (left, top) = chosen switch
            {
                TourPlacement.Right => (targetRect.Right + gap, targetRect.Top + (targetRect.Height - cardHeight) / 2),
                TourPlacement.Left => (targetRect.Left - gap - cardWidth, targetRect.Top + (targetRect.Height - cardHeight) / 2),
                TourPlacement.Top => (targetRect.Left + (targetRect.Width - cardWidth) / 2, targetRect.Top - gap - cardHeight),
                _ => (targetRect.Left + (targetRect.Width - cardWidth) / 2, targetRect.Bottom + gap)
            };
        }

        left = Math.Clamp(left, margin, Math.Max(margin, hostWidth - cardWidth - margin));
        top = Math.Clamp(top, margin, Math.Max(margin, hostHeight - cardHeight - margin));
        Canvas.SetLeft(GuidedTourCard, left);
        Canvas.SetTop(GuidedTourCard, top);
    }

    private void CloseGuidedTour()
    {
        if (!_guidedTourActive) return;
        _guidedTourActive = false;
        GuidedTourOverlay.Visibility = Visibility.Collapsed;
        if (_guidedTourMarkCompleted && !_workspace.GuidedTourCompleted)
        {
            _workspace.GuidedTourCompleted = true;
            SaveWorkspace();
        }
    }

    private void GuidedTourPrevClick(object sender, RoutedEventArgs e) => ShowGuidedTourStep(_guidedTourIndex - 1);

    private void GuidedTourNextClick(object sender, RoutedEventArgs e)
    {
        if (_guidedTourSteps is null || _guidedTourIndex >= _guidedTourSteps.Length - 1)
            CloseGuidedTour();
        else
            ShowGuidedTourStep(_guidedTourIndex + 1);
    }

    private void GuidedTourCloseClick(object sender, RoutedEventArgs e) => CloseGuidedTour();

    private void GuidedTourSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_guidedTourActive) PositionGuidedTourSpotlight();
    }

    private void GuidedTourKeyDown(object sender, KeyEventArgs e)
    {
        if (!_guidedTourActive) return;
        if (e.Key == Key.Escape) { CloseGuidedTour(); e.Handled = true; }
        else if (e.Key is Key.Right or Key.Enter) { GuidedTourNextClick(sender, e); e.Handled = true; }
        else if (e.Key == Key.Left && _guidedTourIndex > 0) { ShowGuidedTourStep(_guidedTourIndex - 1); e.Handled = true; }
    }
}
