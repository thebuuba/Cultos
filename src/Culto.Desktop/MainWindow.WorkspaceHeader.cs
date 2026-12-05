using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;

namespace Culto.Desktop;

public partial class MainWindow
{
    private bool? _workspaceSaveOkay;
    private bool _remotePulseActive;

    private void InitializeWorkspaceHeader()
    {
        Loaded += (_, _) => UpdateWorkspaceHeader();
        _timer.Tick += (_, _) => UpdateWorkspaceHeader();
    }

    private void UpdateWorkspaceHeader()
    {
        if (_closing || Dispatcher.HasShutdownStarted) return;
        var saveAlert = _workspaceSaveOkay == false || _workspaceRecoveryBlocked;
        HeaderSaveState.Text = saveAlert ? "Revisar"
            : PlanNameBox.Text.Trim() != _workspace.Plan.Name ? "Sin guardar" : _workspaceSaveOkay is null ? "Local" : "Guardado";
        HeaderSaveBadge.Visibility = saveAlert ? Visibility.Visible : Visibility.Collapsed;
        var connected = _remote?.ConnectedClientCount ?? 0;
        var status = _remote is null ? "Desactivado" : connected == 0 ? "Sin dispositivos"
            : connected == 1 ? "1 conectado" : $"{connected} conectados";
        RemoteTopButton.ToolTip = "Control remoto · " + status;
        AutomationProperties.SetItemStatus(RemoteTopButton, status);
        var active = _remote is not null;
        RemoteTopButton.Foreground = (Brush)FindResource(active ? "AccentTextBrush" : "TextBrush");
        RemoteTopButton.Background = (Brush)FindResource(active ? "SelectedBrush" : "RaisedBrush");
        RemoteTopButton.BorderBrush = (Brush)FindResource(active ? "AccentBrush" : "PanelBorderBrush");
        var animate = active && SystemParameters.ClientAreaAnimation;
        if (_remotePulseActive == animate) return;
        _remotePulseActive = animate;
        var scale = (ScaleTransform)RemotePulse.RenderTransform;
        DoubleAnimation? Pulse(double from, double to) => animate ? new(from, to, TimeSpan.FromSeconds(1.4))
        { RepeatBehavior = RepeatBehavior.Forever } : null;
        RemotePulse.BeginAnimation(OpacityProperty, Pulse(.65, 0));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Pulse(.8, 1.35));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Pulse(.8, 1.35));
    }

    private void MonitorFrameSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Border frame && frame.ActualWidth > 0 && frame.ActualHeight > 0)
            frame.Clip = new RectangleGeometry(new Rect(frame.RenderSize), frame.CornerRadius.TopLeft, frame.CornerRadius.TopLeft);
    }
}
