using System.Windows;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private void OutputPanelSizeChanged(object sender, SizeChangedEventArgs e) => UpdateOutputPanelLayout();

    private void UpdateOutputPanelLayout()
    {
        if (OutputConnectionBar is null || ProductionPanel.ActualHeight <= 0) return;
        var available = Math.Max(0, ProductionPanel.ActualHeight - ProductionPanel.Padding.Top - ProductionPanel.Padding.Bottom
            - Math.Max(41, OutputConnectionBar.ActualHeight)
            - LivePanel.Padding.Top - LivePanel.Padding.Bottom
            - Math.Max(32, LiveHeaderGrid.ActualHeight));
        // The HDMI selector has its own row; playback stays inside the picture.
        // Only secondary program details scroll when the pane is compact.
        var actions = Math.Max(32, Math.Min(60, available - 92));
        // Reserve the background-audio actions even while hidden, so switching
        // to Logo or text does not resize either monitor during playback.
        var picture = Math.Max(104, available - 86 - LivePicture.Margin.Top - LivePicture.Margin.Bottom);
        LivePicture.MaxHeight = picture;
        PreviewPicture.MaxHeight = picture;
        LiveScroll.MaxHeight = actions;
    }

    private void UpdateOutputSwitchLabel()
    {
        UpdateMonitorGeometry();
        var active = _outputWindow is not null;
        var action = active ? "Desactivar salida" : "Activar salida";
        ToggleOutputButton.IsChecked = active;
        ToggleOutputButton.ToolTip = action;
        System.Windows.Automation.AutomationProperties.SetName(ToggleOutputButton, action);
        var display = _outputDisplay ?? DisplayService.SelectOutput(DisplayService.GetDisplays(), _workspace.DisplayDevice, DisplayService.GetWindowDevice(this));
        OutputDisplayName.Text = display?.Label.Split('·')[0].Trim() ?? "Pantalla";
        ChooseOutputButton.ToolTip = display?.Label ?? "Conecta una pantalla externa para activar la salida";
    }
}
