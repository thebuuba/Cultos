using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private Window? _clockPanelWindow;
    private ClockPanel? _clockPanel;
    private Cue? _lastClockCue, _activeClockOverlayCue;
    private (Guid CueId, Guid? BaseCueId)? _clockOverlayOrderCursor;

    private void OpenClockPanelClick(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        if (_clockPanelWindow is { IsVisible: true }) { _clockPanelWindow.Activate(); return; }
        var panel = new ClockPanel();
        if ((_session.Prepared?.Clock is not null ? _session.Prepared : _lastClockCue) is { } cue) panel.SelectCue(cue);
        var window = new Window { Owner = this, Title = "Reloj y temporizador", Content = panel,
            Width = 540, Height = Math.Min(790, SystemParameters.WorkArea.Height - 40), MinWidth = 460, MinHeight = 600,
            Background = (Brush)FindResource("PanelBrush"), WindowStartupLocation = WindowStartupLocation.CenterOwner };
        window.InputBindings.Add(new KeyBinding(new ActionCommand(panel.ProjectSelected), Key.F5, ModifierKeys.None));
        _clockPanel = panel; _clockPanelWindow = window;
        panel.PrepareRequested += selected => { PrepareCue(selected); SaveWorkspace(); };
        panel.ProjectRequested += selected => { PrepareCue(selected); ProjectPrepared(); SaveWorkspace(); };
        panel.AddToOrderRequested += AddToPlan;
        panel.HideOverlayRequested += HideClockOverlay;
        panel.OptionsChanged += () =>
        {
            _lastClockCue = panel.SelectedCue;
            if (ReferenceEquals(_activeClockOverlayCue?.Clock, panel.SelectedCue.Clock))
                _output?.SetClockOverlay(panel.SelectedCue.Clock);
            if (_plan.Any(item => ReferenceEquals(item.Clock, panel.SelectedCue.Clock))) SaveWorkspace();
        };
        window.Closed += (_, _) =>
        {
            _lastClockCue = panel.SelectedCue;
            panel.Dispose(); _clockPanel = null; _clockPanelWindow = null;
        };
        window.Show();
    }

    private void SelectClockForPanel(Cue cue)
    {
        if (cue.Clock is null) return;
        _lastClockCue = cue;
        if (_clockPanel is not null && !ReferenceEquals(_clockPanel.SelectedCue, cue)) _clockPanel.SelectCue(cue);
    }

    private void ProjectClockOverlay(Cue cue)
    {
        _output!.SetClockOverlay(cue.Clock);
        _activeClockOverlayCue = cue;
        _clockOverlayOrderCursor = (cue.Id, _session.Live?.Id);
        _preparedScene = null; _independentScenePreview = true;
        RenderPreparedPreview();
        SetStatus(_session.IsBlackout ? "Reloj añadido, oculto mientras Negro esté activo."
            : "Reloj superpuesto en Programa. La escena y su audio continúan.");
    }

    private bool ClockOverlayBlockedByPowerPoint => _session.Live?.Kind == CueKind.PowerPoint && !_session.IsTextHidden;

    private bool IsCueOnAir(Cue cue) => _output is not null && (cue.Clock?.Overlay == true
        ? _activeClockOverlayCue?.Id == cue.Id && !_session.IsBlackout && !ClockOverlayBlockedByPowerPoint
        : _session.Live?.Id == cue.Id);

    private void HideClockOverlay()
    {
        _output?.SetClockOverlay(null); _activeClockOverlayCue = null;
        SetStatus("Reloj superpuesto oculto.");
    }
}
