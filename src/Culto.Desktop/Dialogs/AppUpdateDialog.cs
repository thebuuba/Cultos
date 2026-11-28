using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Culto.Core;

namespace Culto.Desktop.Dialogs;

public sealed class AppUpdateDialog : Window
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Button _action;
    private readonly TextBlock _status;
    private readonly ProgressBar _progress;
    private readonly AppUpdateClient _client;
    private readonly AppRelease _release;
    private readonly string _directory;
    public string? InstallerPath { get; private set; }

    public AppUpdateDialog(AppUpdateClient client, AppRelease release, string directory)
    {
        _client = client; _release = release; _directory = directory;
        var panel = DialogUi.Panel(this, "Actualización de CultoPro",
            $"Versión {release.Version} · {release.Size / 1_000_000d:F0} MB");
        if (!string.IsNullOrWhiteSpace(release.Notes))
            panel.Children.Add(new TextBlock { Text = release.Notes, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, Margin = new Thickness(0, 0, 0, 12) });
        _status = new TextBlock { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
        panel.Children.Add(_status);
        _progress = new ProgressBar { Minimum = 0, Maximum = 100, Height = 12, Visibility = Visibility.Collapsed };
        System.Windows.Automation.AutomationProperties.SetName(_progress, "Progreso de descarga");
        panel.Children.Add(_progress);
        _action = DialogUi.Button("Descargar actualización", () => _ = DownloadOrInstallAsync(), true);
        _action.Name = "DownloadUpdateButton";
        panel.Children.Add(_action);
        var later = DialogUi.Button("Ahora no", Close); later.IsCancel = true;
        panel.Children.Add(later);
        Closed += (_, _) => _cancellation.Cancel();
    }

    private async Task DownloadOrInstallAsync()
    {
        if (InstallerPath is not null) { DialogResult = true; return; }
        _action.IsEnabled = false;
        _progress.Visibility = Visibility.Visible;
        _status.Visibility = Visibility.Visible;
        try
        {
            _status.Text = "Descargando…";
            InstallerPath = await _client.DownloadAsync(_release, _directory, new Progress<double>(value => {
                if (_cancellation.IsCancellationRequested) return;
                _progress.Value = value;
                _status.Text = value < 100 ? $"Descargando… {value:F0} %" : "Verificando la descarga…";
            }), _cancellation.Token);
            if (_cancellation.IsCancellationRequested) return;
            _status.Text = "Descarga verificada. Al continuar, CultoPro se actualizará automáticamente y volverá a abrirse con tus datos intactos.";
            _action.Content = "Actualizar y reiniciar CultoPro";
        }
        catch (OperationCanceledException) { if (!_cancellation.IsCancellationRequested) _status.Text = "La descarga tardó demasiado. Puedes volver a intentarlo."; }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
        { _status.Text = "No se pudo descargar la actualización. " + error.Message; }
        finally { if (!_cancellation.IsCancellationRequested) _action.IsEnabled = true; }
    }
}
