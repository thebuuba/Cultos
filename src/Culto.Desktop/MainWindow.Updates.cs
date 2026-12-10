using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using Culto.Core;
using Culto.Desktop.Dialogs;

namespace Culto.Desktop;

public partial class MainWindow
{
    private static readonly HttpClient UpdateHttp = new() { Timeout = TimeSpan.FromMinutes(15) };
    private readonly AppUpdateClient _updateClient = new(UpdateHttp);
    private readonly CancellationTokenSource _updateCancellation = new();
    private AppRelease? _availableUpdate;
    private bool _checkingUpdates;
    private string? _pendingUpdateInstaller;
    private string? _pendingUpdateSha256;

    private async Task InitializeUpdatesAsync()
    {
        AutomaticUpdatesMenu.IsChecked = _workspace.CheckForUpdatesOnStartup;
        if (!_workspace.CheckForUpdatesOnStartup) return;
        try { await Task.Delay(4000, _updateCancellation.Token); }
        catch (OperationCanceledException) { return; }
        if (!_closing && _workspace.CheckForUpdatesOnStartup) await CheckUpdatesAsync(false);
    }

    private void ToggleAutomaticUpdatesClick(object sender, RoutedEventArgs e)
    {
        _workspace.CheckForUpdatesOnStartup = AutomaticUpdatesMenu.IsChecked;
        SaveWorkspace();
    }

    private async void CheckUpdatesClick(object sender, RoutedEventArgs e) => await CheckUpdatesAsync(true);

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (_checkingUpdates || _closing) return;
        _checkingUpdates = true;
        CheckUpdatesMenu.IsEnabled = false;
        CleanupOldUpdateDownloads();
        if (manual) SetStatus("Buscando actualizaciones…");
        try
        {
            var version = typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
            _availableUpdate = await _updateClient.CheckAsync(version, _updateCancellation.Token);
            if (_closing) return;
            UpdateAvailableButton.Visibility = _availableUpdate is null ? Visibility.Collapsed : Visibility.Visible;
            UpdateBottomStatusBarVisibility();
            if (_availableUpdate is { } update)
            {
                UpdateAvailableButton.Content = $"Versión {update.Version} disponible";
                if (manual) ShowAvailableUpdate();
            }
            else if (manual) DarkMessageDialog.Show(this, "Actualizaciones", $"No hay una versión más reciente publicada.\nVersión instalada: {version}");
        }
        catch (OperationCanceledException) { if (manual && !_closing) SetStatus("No se pudo comprobar la actualización. Revisa internet y vuelve a intentarlo.", true); }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException)
        { if (manual && !_closing) SetStatus("No se pudo buscar actualizaciones. " + error.Message, true); }
        finally { _checkingUpdates = false; if (!_closing) CheckUpdatesMenu.IsEnabled = true; }
    }

    private void ShowAvailableUpdateClick(object sender, RoutedEventArgs e) => ShowAvailableUpdate();

    private const string SilentUpdateArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /SP-";

    private void ShowAvailableUpdate()
    {
        if (_availableUpdate is null || _closing) return;
        var dialog = new AppUpdateDialog(_updateClient, _availableUpdate, Path.Combine(_store.DirectoryPath, "Updates")) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.InstallerPath is null) return;
        var message = _output is null
            ? "Se guardará el culto, se cerrará Luxon, se aplicará la actualización automáticamente y volverá a abrirse solo.\n\n¿Actualizar ahora?"
            : "Hay una salida de proyección abierta. Actualizar detendrá la proyección, guardará el culto, actualizará Luxon automáticamente y volverá a abrirlo.\n\n¿Detener la proyección y actualizar ahora?";
        if (!DarkMessageDialog.Confirm(this, "Actualizar Luxon", message, "Actualizar ahora")) return;
        _pendingUpdateInstaller = dialog.InstallerPath;
        _pendingUpdateSha256 = _availableUpdate.Sha256;
        Close();
    }

    private void CleanupOldUpdateDownloads()
    {
        try
        {
            var updatesDir = Path.Combine(_store.DirectoryPath, "Updates");
            if (!Directory.Exists(updatesDir)) return;
            var cutoff = DateTime.UtcNow.AddDays(-30);
            foreach (var file in Directory.EnumerateFiles(updatesDir))
            {
                if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && !file.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
                    continue;
                try { if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file); }
                catch { }
            }
        }
        catch { }
    }

    private void OpenPendingUpdateInstaller()
    {
        if (_pendingUpdateInstaller is not { } installer) return;
        try
        {
            if (string.IsNullOrWhiteSpace(_pendingUpdateSha256) || !File.Exists(installer))
                throw new InvalidOperationException("No se encontró el instalador descargado para verificarlo.");
            using (var stream = File.OpenRead(installer))
            {
                var actualHash = SHA256.HashData(stream);
                var expectedHash = Convert.FromHexString(_pendingUpdateSha256);
                if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHash))
                    throw new InvalidDataException("La verificación SHA-256 del instalador falló antes de ejecutarlo.");
            }
            (Application.Current as App)?.ReleaseWorkspaceSessionForUpdate();
            using var process = Process.Start(new ProcessStartInfo(installer)
            {
                Arguments = SilentUpdateArguments,
                UseShellExecute = true
            });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or InvalidDataException or IOException)
        { MessageBox.Show($"No se pudo aplicar la actualización automáticamente. Puedes ejecutar el instalador desde:\n{installer}\n\n{error.Message}", "Actualización pendiente", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
