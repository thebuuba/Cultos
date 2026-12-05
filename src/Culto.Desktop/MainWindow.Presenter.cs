using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private PresenterHotkeys? _presenterHotkeys;
    private string? _startupPresenterError;
    private bool _presenterLocalKeysReady;

    private PresenterKeyMode CurrentPresenterMode =>
        PresenterKeyMapping.ParseMode(_workspace.PresenterMode, _workspace.PresenterUsesArrows);

    private void PowerPointUsbPopupOpened(object? sender, EventArgs e) => PowerPointUsbCheck.Focus();
    private void PowerPointUsbPopupClosed(object? sender, EventArgs e) => StopPresenterProbe();
    private void PowerPointUsbPopupKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        StopPresenterProbe();
        PowerPointUsbOptions.IsChecked = false; PowerPointUsbOptions.Focus(); e.Handled = true;
    }

    private void InitializePresenterLocalKeys()
    {
        if (_presenterLocalKeysReady) return;
        _presenterLocalKeysReady = true;
        PreviewKeyDown += OnMainWindowPresenterPreviewKeyDown;
    }

    private void SetupPresenterHotkeys()
    {
        InitializePresenterLocalKeys();
        if (_presenterHotkeys is not null) return;
        _presenterHotkeys = new PresenterHotkeys(
            new WindowInteropHelper(this).Handle,
            HandlePresenterAdvance,
            HandlePresenterBlackout,
            IsTypingInConsoleTextInput,
            IsPresenterBlackoutContext,
            ShouldPassThroughPresenterKey);
        ApplyPresenterSettings(isStartup: true);
    }

    private bool IsTypingInConsoleTextInput()
    {
        if (!IsActive && _powerPointModerator?.IsActive != true) return false;
        var focused = Keyboard.FocusedElement as DependencyObject;
        return focused is TextBoxBase or PasswordBox
            || (focused is not null && FindAncestor<TextBoxBase>(focused) is not null);
    }

    private bool IsPowerPointControllable() =>
        _session.Live?.Kind == CueKind.PowerPoint
        && _powerPoint?.IsRunning == true
        && !_session.IsBlackout
        && !_session.IsTextHidden;

    private bool ShouldPassThroughPresenterKey(uint virtualKey)
    {
        // Any open dialog (Transitions, Bible Style, Logo Settings, etc.) owns its keyboard input.
        if (Application.Current?.Windows.OfType<Window>()
            .Any(w => w.IsActive && !ReferenceEquals(w, this) && !ReferenceEquals(w, _powerPointModerator)) == true)
            return true;

        var isArrowKey = virtualKey is PresenterKeyMapping.VkLeft or PresenterKeyMapping.VkRight
            or PresenterKeyMapping.VkUp or PresenterKeyMapping.VkDown;
        var isPageKey = virtualKey is PresenterKeyMapping.VkPageUp or PresenterKeyMapping.VkPageDown;
        var powerPointLive = IsPowerPointControllable();

        // When another application is in the foreground (Chrome, YouTube, media players, etc.),
        // never intercept keys unless PowerPoint is actively on screen. Even while PowerPoint is
        // live, keep arrow keys free for other programs in Auto mode (standard USB presenters send
        // PageUp/PageDown); only capture arrows globally if the user explicitly chose an arrow mode.
        if (!IsActive && _powerPointModerator?.IsActive != true)
        {
            if (!powerPointLive) return true;
            if (isArrowKey && CurrentPresenterMode == PresenterKeyMode.Auto) return true;
            return false;
        }

        // Arrow keys inside the active console must never steal list/combo/slider navigation
        // (e.g. moving the blue selection in BibleResults) or project over Logo without Enter.
        if (isArrowKey)
        {
            if (!powerPointLive) return true;
            if (Keyboard.FocusedElement is DependencyObject focused && IsNonPowerPointNavigationControl(focused))
                return true;
        }

        // PageUp/PageDown inside non-PowerPoint lists also belong to the list unless PowerPoint is live.
        if (isPageKey && !powerPointLive
            && Keyboard.FocusedElement is DependencyObject pageFocus
            && IsNonPowerPointNavigationControl(pageFocus))
            return true;

        return false;
    }

    private bool IsPresenterBlackoutContext() =>
        _session.Live?.Kind == CueKind.PowerPoint
        && _powerPoint?.IsRunning == true
        && (IsActive || _powerPointModerator?.IsActive == true)
        && !IsTypingInConsoleTextInput();

    private void OnMainWindowPresenterPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_ready || _closing || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        if (_presenterHotkeys?.IsEnabled == true || _presenterHotkeys?.IsProbing == true) return;
        if (_session.Live?.Kind != CueKind.PowerPoint || _powerPoint?.IsRunning != true) return;
        if (IsTypingInConsoleTextInput()) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.PageDown) { HandlePresenterAdvance(1); e.Handled = true; return; }
        if (key == Key.PageUp) { HandlePresenterAdvance(-1); e.Handled = true; return; }
        if (key is Key.B or Key.OemPeriod) { HandlePresenterBlackout(); e.Handled = true; return; }
        if (key is Key.Right or Key.Down or Key.Left or Key.Up)
        {
            if (IsNonPowerPointNavigationControl(e.OriginalSource as DependencyObject)) return;
            HandlePresenterAdvance(key is Key.Right or Key.Down ? 1 : -1);
            e.Handled = true;
        }
    }

    private bool IsNonPowerPointNavigationControl(DependencyObject? source)
    {
        if (source is null) return false;
        if (PowerPointPanel.IsAncestorOf(source)) return false;
        return FindAncestor<ListBox>(source) is not null
            || FindAncestor<ComboBox>(source) is not null
            || FindAncestor<Slider>(source) is not null
            || FindAncestor<MenuBase>(source) is not null
            || FindAncestor<TabControl>(source) is not null;
    }

    private static T? FindAncestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null)
        {
            if (element is T match) return match;
            element = element is FrameworkContentElement content ? content.Parent : VisualTreeHelper.GetParent(element);
        }
        return null;
    }

    private void HandlePresenterAdvance(int direction)
    {
        if (!_ready || _closing) return;
        try { AdvancePresentation(direction); }
        catch (Exception error) { SetStatus("No se pudo avanzar con el presentador. " + error.Message, true); }
    }

    private void HandlePresenterBlackout()
    {
        if (!_ready || _closing || _session.Live?.Kind != CueKind.PowerPoint || _powerPoint?.IsRunning != true) return;
        try { ToggleBlackout(); UpdatePowerPointPanel(); }
        catch (Exception error) { SetStatus("No se pudo alternar pantalla negra. " + error.Message, true); }
    }

    private bool ApplyPresenterSettings(bool isStartup = false)
    {
        if (_presenterHotkeys is null) return false;
        _startupPresenterError = null;
        if (!_workspace.PresenterEnabled) _presenterHotkeys.Disable();
        else if (!_presenterHotkeys.TryEnable(CurrentPresenterMode, out var error))
        {
            _workspace.PresenterEnabled = false;
            UpdatePresenterMenus();
            var message = "No se pudo activar el presentador USB en segundo plano. " + error;
            if (isStartup) _startupPresenterError = message;
            SetStatus(message, true);
            return false;
        }
        UpdatePresenterMenus();
        return true;
    }

    private void UpdatePresenterMenus()
    {
        if (FindName("PresenterEnabledMenu") is MenuItem enabled) enabled.IsChecked = _presenterHotkeys?.IsEnabled == true;
        if (FindName("PresenterArrowsMenu") is MenuItem arrows) arrows.IsChecked = CurrentPresenterMode == PresenterKeyMode.HorizontalArrows;
        UpdatePowerPointPanel();
    }

    private void TogglePresenterClick(object sender, RoutedEventArgs e)
    {
        StopPresenterProbe();
        _workspace.PresenterEnabled = sender is MenuItem item ? item.IsChecked : !_workspace.PresenterEnabled;
        var applied = ApplyPresenterSettings();
        SaveWorkspace();
        if (applied) SetStatus(_workspace.PresenterEnabled
            ? "Presentador USB activo en segundo plano: avanza la salida aunque trabajes en otra aplicación."
            : "Presentador USB en segundo plano desactivado. Sigue funcionando mientras CultoPro está activo.");
    }

    private void TogglePresenterArrowsClick(object sender, RoutedEventArgs e)
    {
        var arrows = sender is MenuItem item ? item.IsChecked : CurrentPresenterMode != PresenterKeyMode.HorizontalArrows;
        SetPresenterMode(arrows ? PresenterKeyMode.HorizontalArrows : PresenterKeyMode.Auto);
    }

    private void SetPresenterMode(PresenterKeyMode mode)
    {
        var previousMode = _workspace.PresenterMode;
        var previousArrows = _workspace.PresenterUsesArrows;
        var wasEnabled = _workspace.PresenterEnabled;
        _workspace.PresenterMode = mode.ToString();
        _workspace.PresenterUsesArrows = mode == PresenterKeyMode.HorizontalArrows;
        if (!ApplyPresenterSettings())
        {
            _workspace.PresenterMode = previousMode;
            _workspace.PresenterUsesArrows = previousArrows;
            _workspace.PresenterEnabled = wasEnabled;
            ApplyPresenterSettings();
            SaveWorkspace();
            return;
        }
        SaveWorkspace();
        SetStatus(mode switch
        {
            PresenterKeyMode.HorizontalArrows => "Presentador configurado para flechas derecha e izquierda.",
            PresenterKeyMode.PageKeys => "Presentador configurado para Av Pág y Re Pág.",
            PresenterKeyMode.VerticalArrows => "Presentador configurado para flechas arriba y abajo.",
            _ => "Presentador en modo automático: acepta Av Pág / Re Pág y flechas."
        });
    }

    private void TogglePresenterProbeClick(object sender, RoutedEventArgs e)
    {
        if (_presenterHotkeys is null) return;
        if (_presenterHotkeys.IsProbing) { StopPresenterProbe(); return; }
        if (!_presenterHotkeys.TryStartProbe(HandlePresenterProbeKey, out var error))
        {
            SetStatus("No se pudo iniciar la prueba del presentador USB. " + error, true);
            return;
        }
        if (FindName("PowerPointUsbTestButton") is Button testButton) testButton.Content = "Detener prueba";
        if (FindName("PowerPointUsbStatus") is TextBlock status) status.Text = "Pulsa un botón del control USB…";
        if (FindName("PowerPointUsbIndicator") is System.Windows.Shapes.Ellipse dot)
            dot.Fill = new SolidColorBrush(Color.FromRgb(217, 119, 6));
    }

    private void HandlePresenterProbeKey(uint virtualKey)
    {
        var label = PresenterKeyMapping.DescribeKey(virtualKey);
        var mode = CurrentPresenterMode;
        var accepted = PresenterKeyMapping.Resolve(virtualKey, mode, allowBlackoutKeys: true) != PresenterAction.None;
        var suggestion = !accepted && PresenterKeyMapping.SuggestMode(virtualKey) is not null
            ? " · Usa Automático" : accepted ? " ✓" : "";
        if (FindName("PowerPointUsbStatus") is TextBlock status) status.Text = "Detectado: " + label + suggestion;
        SetStatus("Control USB detectado: " + label + suggestion);
    }

    private void StopPresenterProbe()
    {
        if (_presenterHotkeys?.IsProbing != true) return;
        _presenterHotkeys.StopProbe();
        if (FindName("PowerPointUsbTestButton") is Button testButton) testButton.Content = "Probar control USB";
        UpdatePowerPointPanel();
    }

    private void DisposePresenterHotkeys()
    {
        _presenterHotkeys?.Dispose();
        _presenterHotkeys = null;
    }
}
