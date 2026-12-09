using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Culto.Extensibility;
using Microsoft.Win32;

namespace Culto.Desktop.Dialogs;

public enum LogoCatalogMode
{
    Adventist,
    Varied
}

public sealed class LogoSettingsDialog : Window
{
    private readonly LogoCatalogMode _catalogMode;
    private readonly List<string> _images;
    private readonly ListBox _gallery = new() { Name = "LogoImages", HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Button _remove, _up, _down;
    private readonly TextBox _interval = new() { Name = "LogoIntervalSeconds", MinWidth = 110 };
    private readonly TextBox _transition = new() { Name = "LogoTransitionMilliseconds", MinWidth = 110 };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), FontSize = 12 };

    // Two-group Logo selector: Normal Images vs Live Animated Logo
    private readonly Button _modeImagesButton;
    private readonly Button _modeAnimatedButton;
    private readonly Grid _imagesGroup = new();
    private readonly ScrollViewer _animatedGroup = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    // Live animated logo editor controls (extensible via CultoPackageManager!)
    private readonly AnimatedLogoView _animatedPreview = new();
    private readonly Grid _previewSampleScene = new();
    private readonly DispatcherTimer _previewEntranceTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _previewEntranceClock = new();
    private bool _previewPlayingExit;
    private readonly WrapPanel _styleRow = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly List<(string Id, Button Button)> _styleButtons = [];
    private readonly StackPanel _builtInThemePanel = new();
    private readonly List<(string Id, Button Button)> _builtInThemeButtons = [];
    private readonly ContentControl _extensionOptionsHost = new();
    private readonly StackPanel _glowImpactPanel = new();
    private readonly StackPanel _customSymbolSection = new();
    private readonly StackPanel _churchNamePanel = new();
    private readonly CheckBox _showTextCheck;
    private readonly CheckBox _useExitCheck;
    private readonly TextBox _churchNameBox;
    private readonly Slider _entranceSlider;
    private readonly Slider _exitSlider;
    private readonly Slider _glowSlider;
    private readonly Slider _impactSlider;
    private readonly TextBlock _entranceReadout;
    private readonly TextBlock _exitReadout;
    private readonly TextBlock _glowReadout;
    private readonly TextBlock _impactReadout;
    private readonly TextBlock _customSymbolLabel = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _clearCustomSymbolButton;
    private LogoPlaybackOptions _options;
    private bool _initializing = true;

    public List<string> Images => _images;
    public string? SelectedPath { get; private set; }
    public LogoPlaybackOptions Options => _options with { };
    public bool ResetPhraseOnceRequested { get; private set; }

    private LogoCatalogGroup CatalogGroup => _catalogMode == LogoCatalogMode.Varied ? LogoCatalogGroup.Varied : LogoCatalogGroup.Primary;

    public LogoSettingsDialog(IReadOnlyList<string> images, string? selectedPath, LogoPlaybackOptions options,
        LogoCatalogMode catalogMode = LogoCatalogMode.Adventist, bool phraseAlreadyPlayed = false)
    {
        _catalogMode = catalogMode;
        _images = images.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        SelectedPath = selectedPath;
        _options = (options ?? new()).Normalize();

        EnsureStyleMatchesCatalog();

        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = _catalogMode == LogoCatalogMode.Varied ? "Logos variados" : "Logo";
        Width = 680;
        Height = 760;
        MinWidth = 560;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(new TextBlock
        {
            Text = _catalogMode == LogoCatalogMode.Varied ? "Logos variados" : "Logo",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12)
        });

        // Segmented Group Selector (Logos normales vs Logo animado)
        var modeBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        _modeImagesButton = ActionButton("Logos normales (Imágenes)", "LogoModeImages", () => SetMode("Images"));
        _modeAnimatedButton = ActionButton("Logo animado (Entrada + fondo vivo)", "LogoModeAnimated", () => SetMode("Animated"));
        _modeImagesButton.Padding = new Thickness(14, 7, 14, 7);
        _modeAnimatedButton.Padding = new Thickness(14, 7, 14, 7);
        modeBar.Children.Add(_modeImagesButton);
        modeBar.Children.Add(_modeAnimatedButton);
        Grid.SetRow(modeBar, 1);
        root.Children.Add(modeBar);

        // ==================== GROUP 1: NORMAL IMAGES ====================
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var add = ActionButton("+ Agregar", "AddLogoImages", AddImages);
        add.Style = (Style)FindResource("PrimaryButton");
        _remove = ActionButton("Quitar", "RemoveLogoImage", RemoveSelected);
        _up = ActionButton("↑ Subir", "MoveLogoImageUp", () => MoveSelected(-1));
        _down = ActionButton("↓ Bajar", "MoveLogoImageDown", () => MoveSelected(1));
        toolbar.Children.Add(add);
        toolbar.Children.Add(_remove);
        toolbar.Children.Add(_up);
        toolbar.Children.Add(_down);
        _imagesGroup.Children.Add(toolbar);

        _gallery.ItemTemplate = BuildCardTemplate();
        _gallery.SelectionChanged += (_, _) =>
        {
            SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
            UpdateButtons();
        };
        AutomationProperties.SetName(_gallery, "Imágenes del logo e imagen inicial");
        var galleryHost = new Border
        {
            Background = (Brush)FindResource("PanelBrush"),
            BorderBrush = (Brush)FindResource("PanelBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6),
            Child = _gallery
        };
        Grid.SetRow(galleryHost, 1);
        _imagesGroup.Children.Add(galleryHost);

        var imgSettings = new StackPanel { Margin = new Thickness(0, 12, 0, 4) };
        _hint.Foreground = (Brush)FindResource("MutedBrush");
        imgSettings.Children.Add(_hint);
        var fields = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        _interval.Text = _options.IntervalSeconds.ToString("0.#", CultureInfo.CurrentCulture);
        _transition.Text = _options.TransitionMilliseconds.ToString(CultureInfo.CurrentCulture);
        fields.Children.Add(Field("Tiempo por imagen (s)", _interval));
        fields.Children.Add(Field("Duración de transición (ms)", _transition));
        imgSettings.Children.Add(fields);
        Grid.SetRow(imgSettings, 2);
        _imagesGroup.Children.Add(imgSettings);

        // ==================== GROUP 2: LIVE ANIMATED LOGO ====================
        var animStack = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };

        // 16:9 Live Preview Stage (with mock live church scene behind AnimatedLogoView!)
        BuildSampleLiveScene();
        var stageGrid = new Grid { ClipToBounds = true, Background = Brushes.Black };
        stageGrid.Children.Add(_previewSampleScene);
        stageGrid.Children.Add(_animatedPreview);
        var stageBorder = new Border
        {
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            BorderBrush = (Brush)FindResource("PanelBorderBrush"),
            BorderThickness = new Thickness(1),
            Child = stageGrid
        };
        var previewBox = new AspectRatioBox { Child = stageBorder, MaxHeight = 225, Margin = new Thickness(0, 0, 0, 10) };
        animStack.Children.Add(previewBox);

        var previewBar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var previewButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var replayButton = ActionButton("▶ Probar entrada", "PreviewAnimatedLogo", ReplayAnimatedPreview);
        replayButton.Style = (Style)FindResource("PrimaryButton");
        replayButton.Margin = new Thickness(0, 0, 8, 0);
        previewButtons.Children.Add(replayButton);
        var exitButton = ActionButton("▶ Probar salida", "PreviewAnimatedLogoExit", ReplayAnimatedExitPreview);
        exitButton.Margin = new Thickness(0);
        previewButtons.Children.Add(exitButton);
        DockPanel.SetDock(previewButtons, Dock.Left);
        previewBar.Children.Add(previewButtons);
        var previewHint = new TextBlock
        {
            Text = "Entra y sale sin fondo sobre la escena en vivo.",
            Foreground = (Brush)FindResource("MutedBrush"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(12, 0, 0, 0)
        };
        previewBar.Children.Add(previewHint);
        animStack.Children.Add(previewBar);

        // Dynamic style selector populated from built-in + installed packages (native DLL & web HTML!)
        var styleHeader = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
        var packButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var importPackBtn = ActionButton("+ Importar paquete…", "ImportLogoPackage", ImportPackageClick);
        importPackBtn.Padding = new Thickness(10, 4, 10, 4);
        importPackBtn.FontSize = 11.5;
        importPackBtn.Margin = new Thickness(0, 0, 6, 0);
        var managePacksBtn = ActionButton("Paquetes / Respaldo…", "ManageLogoPackages", ManagePackagesClick);
        managePacksBtn.Padding = new Thickness(10, 4, 10, 4);
        managePacksBtn.FontSize = 11.5;
        managePacksBtn.Margin = new Thickness(0);
        packButtons.Children.Add(importPackBtn);
        packButtons.Children.Add(managePacksBtn);
        DockPanel.SetDock(packButtons, Dock.Right);
        styleHeader.Children.Add(packButtons);
        styleHeader.Children.Add(new TextBlock
        {
            Text = _catalogMode == LogoCatalogMode.Varied ? "Logos variados y paquetes instalados" : "Estilo de logo animado",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("MutedBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        animStack.Children.Add(styleHeader);
        animStack.Children.Add(_styleRow);

        // Built-in CleanFade theme controls
        _builtInThemePanel.Children.Add(SectionTitle("Fondo base (estilo genérico integrado)", 2));
        var builtInThemeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (id, caption) in new[] { ("Midnight", "Azul Noche"), ("WarmCharcoal", "Ámbar Oscuro"), ("DeepEmerald", "Esmeralda Profundo") })
        {
            var tid = id;
            var btn = ActionButton(caption, "LogoBaseTheme_" + tid, () => SetBuiltInTheme(tid));
            _builtInThemeButtons.Add((tid, btn));
            builtInThemeRow.Children.Add(btn);
        }
        _builtInThemePanel.Children.Add(builtInThemeRow);
        animStack.Children.Add(_builtInThemePanel);

        // Extension-provided style-specific options (native packs & web packs!)
        animStack.Children.Add(_extensionOptionsHost);

        // Church text toggle + editable church name
        _showTextCheck = new CheckBox
        {
            Name = "LogoAnimatedShowText",
            Content = "Mostrar nombre de iglesia en pantalla",
            IsChecked = _options.ShowChurchText,
            Margin = new Thickness(0, 4, 0, 10)
        };
        _showTextCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = true });
        _showTextCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = false });
        animStack.Children.Add(_showTextCheck);

        _churchNameBox = new TextBox { Name = "LogoAnimatedChurchName", Text = _options.ChurchName, MaxLength = 60 };
        _churchNameBox.TextChanged += (_, _) => UpdateAnimatedOption(o => o with { ChurchName = _churchNameBox.Text }, refreshLiveOnly: true);
        _churchNamePanel.Children.Add(SectionTitle("Nombre de la iglesia", 0));
        _churchNamePanel.Children.Add(_churchNameBox);
        _churchNamePanel.Margin = new Thickness(0, 0, 0, 12);
        animStack.Children.Add(_churchNamePanel);

        // Entrance duration slider
        (_entranceSlider, _entranceReadout) = AddSlider(animStack, "Duración de entrada", "LogoEntranceDuration", 1000, 4000, _options.EntranceMilliseconds, 100,
            v => $"{v / 1000.0:0.0} s", v => UpdateAnimatedOption(o => o with { EntranceMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));

        // Exit animation toggle + duration slider
        _useExitCheck = new CheckBox
        {
            Name = "LogoAnimatedUseExit",
            Content = "Usar salida animada al cambiar a la siguiente escena",
            IsChecked = _options.UseAnimatedExit,
            Margin = new Thickness(0, 6, 0, 8)
        };
        _useExitCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { UseAnimatedExit = true }, refreshLiveOnly: true);
        _useExitCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { UseAnimatedExit = false }, refreshLiveOnly: true);
        animStack.Children.Add(_useExitCheck);

        (_exitSlider, _exitReadout) = AddSlider(animStack, "Duración de salida", "LogoExitDuration", 600, 2500, _options.ExitMilliseconds, 50,
            v => $"{v / 1000.0:0.00} s", v => UpdateAnimatedOption(o => o with { ExitMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));

        // Optional glow & impact sliders (only visible for styles declaring SupportsGlowAndImpact)
        (_glowSlider, _glowReadout) = AddSlider(_glowImpactPanel, "Intensidad de luz suave", "LogoAnimatedGlow", 20, 100, _options.GlowIntensity, 1,
            v => $"{(int)v} %", v => UpdateAnimatedOption(o => o with { GlowIntensity = (int)Math.Round(v) }, refreshLiveOnly: true));
        (_impactSlider, _impactReadout) = AddSlider(_glowImpactPanel, "Fuerza del impacto al clavarse", "LogoAnimatedImpact", 0, 100, _options.ImpactStrength, 1,
            v => $"{(int)v} %", v => UpdateAnimatedOption(o => o with { ImpactStrength = (int)Math.Round(v) }, refreshLiveOnly: true));
        animStack.Children.Add(_glowImpactPanel);

        // Optional custom PNG symbol override
        _customSymbolSection.Children.Add(SectionTitle("Imagen / Símbolo personalizado (PNG transparente opcional)", 6));
        var customSymRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var symButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var chooseSym = ActionButton("Elegir PNG…", "ChooseAnimatedLogoSymbol", ChooseCustomSymbol);
        chooseSym.Margin = new Thickness(0, 0, 6, 0);
        _clearCustomSymbolButton = ActionButton("Usar predeterminado", "ClearAnimatedLogoSymbol", () =>
        {
            UpdateAnimatedOption(o => o with { CustomSymbolPath = null }, refreshLiveOnly: true);
            UpdateCustomSymbolLabel();
        });
        _clearCustomSymbolButton.Margin = new Thickness(0);
        symButtons.Children.Add(chooseSym);
        symButtons.Children.Add(_clearCustomSymbolButton);
        DockPanel.SetDock(symButtons, Dock.Left);
        customSymRow.Children.Add(symButtons);
        _customSymbolLabel.Foreground = (Brush)FindResource("MutedBrush");
        customSymRow.Children.Add(_customSymbolLabel);
        _customSymbolSection.Children.Add(customSymRow);
        animStack.Children.Add(_customSymbolSection);

        _animatedGroup.Content = animStack;

        var contentHost = new Grid();
        contentHost.Children.Add(_imagesGroup);
        contentHost.Children.Add(_animatedGroup);
        Grid.SetRow(contentHost, 2);
        root.Children.Add(contentHost);

        // Footer buttons
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = ActionButton("Cancelar", "CancelLogoSettings", () => DialogResult = false);
        var save = ActionButton("Guardar", "SaveLogoSettings", Save);
        save.Style = (Style)FindResource("PrimaryButton");
        save.Margin = new Thickness(0);
        footer.Children.Add(cancel);
        footer.Children.Add(save);
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        Content = root;

        _previewEntranceTimer.Tick += OnPreviewEntranceTick;
        Closed += (_, _) =>
        {
            _previewEntranceTimer.Stop();
            _animatedPreview.Dispose();
        };

        RebuildStyleButtons();
        RefreshGallery();
        UpdateCustomSymbolLabel();
        _initializing = false;
        ApplyModeVisibility(startPreview: true);
    }

    private void EnsureStyleMatchesCatalog()
    {
        var available = CultoPackageManager.Instance.GetLogoStyles(CatalogGroup);
        if (available.Count == 0) return;
        if (!available.Any(s => string.Equals(s.Id, _options.AnimatedStyle, StringComparison.OrdinalIgnoreCase)))
        {
            _options = (_options with { AnimatedStyle = available[0].Id }).Normalize();
        }
    }

    private void RebuildStyleButtons()
    {
        _styleRow.Children.Clear();
        _styleButtons.Clear();
        var styles = CultoPackageManager.Instance.GetLogoStyles(CatalogGroup);
        foreach (var style in styles)
        {
            var styleId = style.Id;
            var btn = ActionButton(style.DisplayName, "LogoStyle_" + SanitizeControlName(styleId), () => SetAnimatedStyle(styleId));
            if (!string.IsNullOrWhiteSpace(style.Description)) btn.ToolTip = style.Description;
            _styleButtons.Add((styleId, btn));
            _styleRow.Children.Add(btn);
        }
        UpdateStyleUi();
    }

    private static string SanitizeControlName(string id)
    {
        var chars = id.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
        return new string(chars);
    }

    private void ImportPackageClick()
    {
        var picker = new OpenFileDialog
        {
            Title = "Importar paquete de logo (.cultopack / .dll)",
            Filter = "Paquetes CultoPro (*.cultopack;*.zip;*.dll)|*.cultopack;*.zip;*.dll|Todos los archivos (*.*)|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            var result = CultoPackageManager.Instance.ImportPackage(picker.FileName);
            RebuildStyleButtons();
            if (result.Package.Kind == CultoPackageKind.LogoWeb)
                SetAnimatedStyle(LogoPlaybackOptions.WebStylePrefix + result.Package.Id);
            else
                UpdateStyleUi();
            MessageBox.Show(this, $"Paquete «{result.Package.Name}» importado correctamente.", "Paquetes", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo importar el paquete:\n" + ex.Message, "Paquetes", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ManagePackagesClick()
    {
        var dlg = new PackageManagerDialog { Owner = this };
        dlg.ShowDialog();
        if (dlg.Changed)
        {
            EnsureStyleMatchesCatalog();
            RebuildStyleButtons();
            if (_options.IsAnimated) _animatedPreview.ShowSettled(_options);
        }
    }

    private void BuildSampleLiveScene()
    {
        _previewSampleScene.Background = new LinearGradientBrush(
            Color.FromRgb(0x16, 0x1F, 0x33),
            Color.FromRgb(0x0B, 0x10, 0x1B),
            new Point(0, 0),
            new Point(1, 1));
        var sampleText = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(28, 12, 28, 12)
        };
        sampleText.Children.Add(new TextBlock
        {
            Text = "ESCENA EN VIVO",
            Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0xB4, 0xFF)),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        sampleText.Children.Add(new TextBlock
        {
            Text = "«Jehová es mi pastor; nada me faltará.»",
            Foreground = new SolidColorBrush(Color.FromArgb(225, 240, 244, 250)),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        });
        sampleText.Children.Add(new TextBlock
        {
            Text = "Salmos 23:1",
            Foreground = new SolidColorBrush(Color.FromArgb(165, 195, 210, 232)),
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 0)
        });
        _previewSampleScene.Children.Add(sampleText);
    }

    private TextBlock SectionTitle(string text, double topMargin = 4) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = (Brush)FindResource("MutedBrush"),
        Margin = new Thickness(0, topMargin, 0, 6)
    };

    private (Slider Slider, TextBlock Readout) AddSlider(Panel parent, string label, string name,
        double min, double max, double value, double step, Func<double, string> format, Action<double> onChanged)
    {
        var header = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var readout = new TextBlock { Text = format(value), Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12 };
        DockPanel.SetDock(readout, Dock.Right);
        header.Children.Add(readout);
        header.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = (Brush)FindResource("TextBrush") });
        parent.Children.Add(header);

        var slider = new Slider
        {
            Name = name,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Margin = new Thickness(0, 0, 0, 8)
        };
        slider.ValueChanged += (_, e) =>
        {
            readout.Text = format(e.NewValue);
            onChanged(e.NewValue);
        };
        parent.Children.Add(slider);
        return (slider, readout);
    }

    private void SetMode(string mode)
    {
        _options = (_options with { Mode = mode }).Normalize();
        ApplyModeVisibility(startPreview: true);
    }

    private void SetAnimatedStyle(string styleId)
    {
        var desc = CultoPackageManager.Instance.FindLogoStyle(styleId);
        _options = (_options with
        {
            AnimatedStyle = styleId,
            EntranceMilliseconds = desc?.DefaultEntranceMilliseconds ?? _options.EntranceMilliseconds,
            ExitMilliseconds = desc?.DefaultExitMilliseconds ?? _options.ExitMilliseconds
        }).Normalize();
        _initializing = true;
        _entranceSlider.Value = Math.Clamp(_options.EntranceMilliseconds, _entranceSlider.Minimum, _entranceSlider.Maximum);
        _exitSlider.Value = Math.Clamp(_options.ExitMilliseconds, _exitSlider.Minimum, _exitSlider.Maximum);
        _initializing = false;
        UpdateStyleUi();
        if (_options.IsAnimated) ReplayAnimatedPreview();
    }

    private void SetBuiltInTheme(string themeId)
    {
        _options = (_options with { AnimatedTheme = themeId }).Normalize();
        UpdateStyleUi();
        _animatedPreview.Configure(_options);
    }

    private void ApplyModeVisibility(bool startPreview)
    {
        var primaryStyle = (Style)FindResource("PrimaryButton");
        var defaultStyle = (Style)FindResource(typeof(Button));
        bool animated = _options.IsAnimated;

        _modeImagesButton.Style = animated ? defaultStyle : primaryStyle;
        _modeAnimatedButton.Style = animated ? primaryStyle : defaultStyle;
        AutomationProperties.SetItemStatus(_modeImagesButton, animated ? "" : "Seleccionado");
        AutomationProperties.SetItemStatus(_modeAnimatedButton, animated ? "Seleccionado" : "");

        _imagesGroup.Visibility = animated ? Visibility.Collapsed : Visibility.Visible;
        _animatedGroup.Visibility = animated ? Visibility.Visible : Visibility.Collapsed;
        UpdateStyleUi();

        if (animated && startPreview)
            ReplayAnimatedPreview();
        else if (!animated)
        {
            _previewEntranceTimer.Stop();
            _animatedPreview.Stop();
        }
    }

    private void UpdateStyleUi()
    {
        var primaryStyle = (Style)FindResource("PrimaryButton");
        var defaultStyle = (Style)FindResource(typeof(Button));
        var desc = CultoPackageManager.Instance.FindLogoStyle(_options.AnimatedStyle) ?? CultoPackageManager.BuiltInCleanFadeDescriptor;

        bool isBuiltIn = _options.IsCleanFade;
        _builtInThemePanel.Visibility = isBuiltIn ? Visibility.Visible : Visibility.Collapsed;
        _glowImpactPanel.Visibility = desc.SupportsGlowAndImpact ? Visibility.Visible : Visibility.Collapsed;
        _customSymbolSection.Visibility = desc.SupportsCustomSymbol ? Visibility.Visible : Visibility.Collapsed;
        _showTextCheck.Visibility = desc.SupportsChurchText ? Visibility.Visible : Visibility.Collapsed;
        _churchNamePanel.Visibility = desc.SupportsChurchText && _options.ShowChurchText ? Visibility.Visible : Visibility.Collapsed;

        // Load extension-specific editor panel cleanly for the active style
        _extensionOptionsHost.Content = isBuiltIn
            ? null
            : CultoPackageManager.Instance.CreateLogoOptionsEditor(
                _options.AnimatedStyle,
                _options,
                UpdateAnimatedOption,
                ReplayAnimatedPreview);

        foreach (var (id, btn) in _styleButtons)
        {
            bool selected = string.Equals(id, _options.AnimatedStyle, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _builtInThemeButtons)
        {
            bool selected = string.Equals(id, _options.AnimatedTheme, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
    }

    private void UpdateAnimatedOption(Func<LogoPlaybackOptions, LogoPlaybackOptions> update, bool refreshLiveOnly = false)
    {
        if (_initializing) return;
        _options = update(_options).Normalize();
        var desc = CultoPackageManager.Instance.FindLogoStyle(_options.AnimatedStyle) ?? CultoPackageManager.BuiltInCleanFadeDescriptor;
        _churchNamePanel.Visibility = desc.SupportsChurchText && _options.ShowChurchText ? Visibility.Visible : Visibility.Collapsed;
        _animatedPreview.Configure(_options);
        if (!refreshLiveOnly && !_animatedPreview.IsAnimating && _options.IsAnimated)
            _animatedPreview.ShowSettled(_options);
    }

    private void ReplayAnimatedPreview()
    {
        _previewEntranceTimer.Stop();
        _previewPlayingExit = false;
        _previewSampleScene.Opacity = 1;
        _previewSampleScene.RenderTransform = Transform.Identity;
        _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
        _animatedPreview.StartEntrance(_options, externalProgressSync: true);
        _previewEntranceClock.Restart();
        _previewEntranceTimer.Start();
    }

    private void ReplayAnimatedExitPreview()
    {
        _previewEntranceTimer.Stop();
        _previewPlayingExit = true;
        _previewSampleScene.Opacity = 1;
        _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
        _animatedPreview.ShowSettled(_options);
        _animatedPreview.StartExit(_options, externalProgressSync: true);
        _previewEntranceClock.Restart();
        _previewEntranceTimer.Start();
    }

    internal void StopAnimatedPreview()
    {
        _previewEntranceTimer.Stop();
        _previewPlayingExit = false;
        _previewSampleScene.Opacity = 0;
        _previewSampleScene.RenderTransform = Transform.Identity;
        _animatedPreview.Stop();
    }

    private void OnPreviewEntranceTick(object? sender, EventArgs e)
    {
        if (_previewPlayingExit)
        {
            double dur = Math.Max(400.0, _options.ExitMilliseconds);
            double x = Math.Clamp(_previewEntranceClock.Elapsed.TotalMilliseconds / dur, 0.0, 1.0);
            var (inOpacity, inScale) = AnimatedLogoView.ComputeIncomingTransformOnExit(_options, x);
            _previewSampleScene.Opacity = inOpacity;
            _previewSampleScene.RenderTransform = inScale > 1.0005 ? new ScaleTransform(inScale, inScale) : Transform.Identity;
            _animatedPreview.SyncExitProgress(x);
            if (x >= 1.0)
            {
                _previewEntranceTimer.Stop();
                _previewPlayingExit = false;
                _animatedPreview.Stop();
                _previewSampleScene.Opacity = 1;
                _previewSampleScene.RenderTransform = Transform.Identity;
            }
            return;
        }

        double p = Math.Clamp(_previewEntranceClock.Elapsed.TotalMilliseconds / Math.Max(400.0, _options.EffectiveEntranceMilliseconds), 0.0, 1.0);
        var (outOpacity, outScale) = AnimatedLogoView.ComputeOutgoingTransform(_options, p);
        _previewSampleScene.Opacity = outOpacity;
        _previewSampleScene.RenderTransform = outScale > 1.0005 ? new ScaleTransform(outScale, outScale) : Transform.Identity;
        _animatedPreview.SyncEntranceProgress(p);
        if (p >= 1.0)
        {
            _previewEntranceTimer.Stop();
            _previewSampleScene.Opacity = 0;
            _previewSampleScene.RenderTransform = Transform.Identity;
            _animatedPreview.CompleteEntranceToLive();
        }
    }

    private void ChooseCustomSymbol()
    {
        var picker = new OpenFileDialog
        {
            Title = "Elegir símbolo / logo PNG transparente",
            Filter = "Imágenes PNG/WebP|*.png;*.webp;*.jpg;*.jpeg|Todos los archivos|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        UpdateAnimatedOption(o => o with { CustomSymbolPath = picker.FileName }, refreshLiveOnly: true);
        UpdateCustomSymbolLabel();
    }

    private void UpdateCustomSymbolLabel()
    {
        bool hasCustom = !string.IsNullOrWhiteSpace(_options.CustomSymbolPath);
        _customSymbolLabel.Text = hasCustom ? Path.GetFileName(_options.CustomSymbolPath) : "Predeterminado";
        _clearCustomSymbolButton.Visibility = hasCustom ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button ActionButton(string text, string name, Action click)
    {
        var button = new Button { Name = name, Content = text, Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(12, 6, 12, 6) };
        button.Click += (_, _) => click();
        return button;
    }

    private StackPanel Field(string label, Control input)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(input);
        return panel;
    }

    private DataTemplate BuildCardTemplate()
    {
        var row = new FrameworkElementFactory(typeof(Grid));
        row.SetValue(Grid.MarginProperty, new Thickness(4));
        var thumbCol = new FrameworkElementFactory(typeof(ColumnDefinition));
        thumbCol.SetValue(ColumnDefinition.WidthProperty, new GridLength(84));
        var textCol = new FrameworkElementFactory(typeof(ColumnDefinition));
        textCol.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
        row.AppendChild(thumbCol);
        row.AppendChild(textCol);

        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.WidthProperty, 76d);
        frame.SetValue(Border.HeightProperty, 44d);
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        frame.SetValue(Border.BackgroundProperty, Brushes.Black);
        var thumbnail = new FrameworkElementFactory(typeof(MediaThumbnail));
        thumbnail.SetBinding(MediaThumbnail.CueProperty, new Binding(nameof(LogoImage.Cue)));
        frame.AppendChild(thumbnail);
        row.AppendChild(frame);

        var caption = new FrameworkElementFactory(typeof(TextBlock));
        caption.SetValue(Grid.ColumnProperty, 1);
        caption.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        caption.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        caption.SetBinding(TextBlock.TextProperty, new Binding(nameof(LogoImage.Title)));
        caption.SetBinding(ToolTipProperty, new Binding(nameof(LogoImage.Path)));
        row.AppendChild(caption);
        return new DataTemplate { VisualTree = row };
    }

    private void RefreshGallery()
    {
        var rows = _images.Select(path => new LogoImage(path)).ToList();
        _gallery.ItemsSource = rows;
        var selected = rows.FirstOrDefault(row => string.Equals(row.Path, SelectedPath, StringComparison.OrdinalIgnoreCase)) ?? rows.FirstOrDefault();
        _gallery.SelectedItem = selected;
        SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
        _hint.Text = _images.Count switch
        {
            0 => "Agrega una imagen para mostrar el logo, o cambia a «Logo animado».",
            1 => "Se mostrará esta imagen fija al activar Logo.",
            _ => "Se alternarán en este orden empezando por la imagen seleccionada."
        };
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var index = _gallery.SelectedIndex;
        _remove.IsEnabled = index >= 0;
        _up.IsEnabled = index > 0;
        _down.IsEnabled = index >= 0 && index < _images.Count - 1;
    }

    private void AddImages()
    {
        var picker = new OpenFileDialog
        {
            Title = "Agregar imágenes al logo",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Todos los archivos|*.*"
        };
        if (picker.ShowDialog(this) != true) return;
        foreach (var path in picker.FileNames)
            if (!_images.Contains(path, StringComparer.OrdinalIgnoreCase)) _images.Add(path);
        SelectedPath ??= picker.FileNames.FirstOrDefault();
        RefreshGallery();
    }

    private void RemoveSelected()
    {
        var index = _gallery.SelectedIndex;
        if (index < 0 || index >= _images.Count) return;
        _images.RemoveAt(index);
        SelectedPath = _images.Count == 0 ? null : _images[Math.Min(index, _images.Count - 1)];
        RefreshGallery();
    }

    private void MoveSelected(int offset)
    {
        var index = _gallery.SelectedIndex;
        var target = index + offset;
        if (index < 0 || target < 0 || target >= _images.Count) return;
        var item = _images[index];
        _images.RemoveAt(index);
        _images.Insert(target, item);
        SelectedPath = item;
        RefreshGallery();
    }

    private void Save()
    {
        if (!_options.IsAnimated)
        {
            if (!double.TryParse(_interval.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var interval)
                && !double.TryParse(_interval.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out interval)
                || interval < 1 || interval > 3600)
            {
                MessageBox.Show(this, "Indica un tiempo entre 1 y 3600 segundos.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
                _interval.Focus();
                return;
            }
            if (!int.TryParse(_transition.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var transition)
                && !int.TryParse(_transition.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out transition)
                || transition < 100 || transition > 3000)
            {
                MessageBox.Show(this, "Indica una duración de transición entre 100 y 3000 ms.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
                _transition.Focus();
                return;
            }
            _options = (_options with { IntervalSeconds = interval, TransitionMilliseconds = transition }).Normalize();
        }
        else
        {
            _options = _options.Normalize();
        }
        SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
        DialogResult = true;
    }

    private sealed class LogoImage
    {
        public string Path { get; }
        public string Title { get; }
        public Cue Cue { get; }
        public LogoImage(string path)
        {
            Path = path;
            Title = System.IO.Path.GetFileName(path);
            Cue = new Cue { Kind = CueKind.Image, Title = Title, FilePath = path };
        }
    }
}
