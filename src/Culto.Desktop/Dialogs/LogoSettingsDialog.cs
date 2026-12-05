using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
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
    private readonly TextBlock _empty = new() { Text = "Sin imágenes", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly TextBlock _status = new() { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox _interval = new() { Name = "LogoIntervalSeconds", MinWidth = 110 };
    private readonly TextBox _transition = new() { Name = "LogoTransitionMilliseconds", MinWidth = 110 };
    private readonly Button _remove;
    private readonly Button _up;
    private readonly Button _down;

    // Two-group Logo selector: Normal Images vs Live Animated Logo
    private readonly Button _modeImagesButton;
    private readonly Button _modeAnimatedButton;
    private readonly Grid _imagesGroup = new();
    private readonly ScrollViewer _animatedGroup = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    // Live animated logo editor controls
    private readonly AnimatedLogoView _animatedPreview = new();
    private readonly Grid _previewSampleScene = new();
    private readonly DispatcherTimer _previewEntranceTimer;
    private readonly Stopwatch _previewEntranceClock = new();
    private readonly List<(string Id, Button Button)> _styleButtons = [];
    private readonly List<(string Id, Button Button)> _themeButtons = [];
    private readonly List<(string Id, Button Button)> _smThemeButtons = [];
    private readonly List<(string Id, Button Button)> _smSpinButtons = [];
    private readonly List<(int Fps, Button Button)> _smFpsButtons = [];
    private readonly List<(int Seconds, Button Button)> _smPauseButtons = [];
    private readonly List<(string Id, Button Button)> _ssThemeButtons = [];
    private readonly List<(bool Use24Hour, Button Button)> _ssClockFormatButtons = [];
    private readonly StackPanel _radiantSlamPanel = new();
    private readonly StackPanel _stopMotionPanel = new();
    private readonly StackPanel _jaPaperCraftPanel = new();
    private readonly StackPanel _sabbathSchoolPanel = new();
    private readonly StackPanel _customSymbolSection = new();
    private readonly CheckBox _showTextCheck;
    private readonly CheckBox _jaShowTextCheck;
    private readonly CheckBox _ssShowSecondsCheck;
    private readonly TextBox _ssTitleBox;
    private readonly TextBox _ssSubtitleBox;
    private readonly TextBox _churchNameBox;
    private readonly StackPanel _churchNamePanel;
    private readonly Slider _entranceSlider;
    private readonly TextBlock _entranceReadout;
    private readonly CheckBox _useExitCheck;
    private readonly Slider _exitSlider;
    private readonly TextBlock _exitReadout;
    private readonly Slider _glowSlider;
    private readonly TextBlock _glowReadout;
    private readonly Slider _impactSlider;
    private readonly TextBlock _impactReadout;
    private readonly Slider _jaMotionSlider;
    private readonly TextBlock _jaMotionReadout;
    private readonly TextBlock _customSymbolLabel;
    private readonly Button _clearCustomSymbolButton;

    private LogoPlaybackOptions _options;
    private bool _initializing;
    private bool _previewPlayingExit;

    public List<string> Images => [.. _images];
    public string? SelectedPath { get; private set; }
    public LogoPlaybackOptions Options => _options with { };

    public LogoSettingsDialog(IReadOnlyList<string> images, string? selectedPath, LogoPlaybackOptions options,
        LogoCatalogMode catalogMode = LogoCatalogMode.Adventist)
    {
        _initializing = true;
        _catalogMode = catalogMode;
        _images = images.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        SelectedPath = _images.FirstOrDefault(path => string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase)) ?? _images.FirstOrDefault();
        _options = (options ?? new()).Normalize();
        if (_catalogMode == LogoCatalogMode.Varied && !_options.IsVariedAnimatedStyle)
            _options = (_options with { AnimatedStyle = "JaPaperCraft" }).Normalize();
        else if (_catalogMode == LogoCatalogMode.Adventist && _options.IsVariedAnimatedStyle)
            _options = (_options with { AnimatedStyle = "RadiantSlam" }).Normalize();

        Style = (Style)Application.Current.FindResource(typeof(Window));
        Title = _catalogMode == LogoCatalogMode.Varied ? "Logos variados" : "Logo";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MaxWidth = Math.Max(1, SystemParameters.WorkArea.Width - 32);
        MaxHeight = Math.Max(1, SystemParameters.WorkArea.Height - 32);
        Width = Math.Min(740, MaxWidth);
        Height = Math.Min(780, MaxHeight);
        MinWidth = Math.Min(420, MaxWidth);
        MinHeight = Math.Min(480, MaxHeight);

        _previewEntranceTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Background, (_, _) => TickPreviewEntrance(), Dispatcher);

        var root = new Grid { Margin = new Thickness(24) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header + 2-group selector
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = Title, FontSize = 25, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

        var modeRow = new WrapPanel();
        _modeImagesButton = ActionButton("Logos normales (Imágenes)", "LogoModeImages", () => SetMode("Images"));
        _modeAnimatedButton = ActionButton("Logo animado (Entrada + fondo vivo)", "LogoModeAnimated", () => SetMode("Animated"));
        modeRow.Children.Add(_modeImagesButton);
        modeRow.Children.Add(_modeAnimatedButton);
        header.Children.Add(modeRow);
        root.Children.Add(header);

        // ==================== GROUP 1: NORMAL IMAGES ====================
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _imagesGroup.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var imgHeading = new StackPanel();
        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var add = ActionButton("+ Agregar", "AddLogoImages", AddImages);
        add.Style = (Style)FindResource("PrimaryButton");
        _remove = ActionButton("Quitar", "RemoveLogoImage", RemoveSelected);
        _up = ActionButton("↑ Subir", "MoveLogoImageUp", () => MoveSelected(-1));
        _down = ActionButton("↓ Bajar", "MoveLogoImageDown", () => MoveSelected(1));
        actions.Children.Add(add); actions.Children.Add(_remove); actions.Children.Add(_up); actions.Children.Add(_down);
        imgHeading.Children.Add(actions);
        imgHeading.Children.Add(new TextBlock { Text = "Imagen inicial", Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 0, 0, 6) });
        _imagesGroup.Children.Add(imgHeading);

        _gallery.ItemTemplate = CreateImageTemplate();
        _gallery.SelectionChanged += (_, _) =>
        {
            SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
            UpdateActions();
        };
        AutomationProperties.SetName(_gallery, "Imágenes del logo e imagen inicial");
        ScrollViewer.SetHorizontalScrollBarVisibility(_gallery, ScrollBarVisibility.Disabled);
        var galleryArea = new Grid();
        galleryArea.Children.Add(_gallery);
        _empty.Foreground = (Brush)FindResource("MutedBrush");
        galleryArea.Children.Add(_empty);
        Grid.SetRow(galleryArea, 1);
        _imagesGroup.Children.Add(galleryArea);

        var imgSettings = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var fields = new WrapPanel();
        _interval.Text = _options.IntervalSeconds.ToString("0.###", CultureInfo.CurrentCulture);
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

        // Animated style selector filtered by scene catalog (Adventist vs Varied/JA)
        animStack.Children.Add(SectionTitle(_catalogMode == LogoCatalogMode.Varied
            ? "Logos variados y animaciones"
            : "Estilo de logo animado"));
        var styleRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var availableStyles = _catalogMode == LogoCatalogMode.Varied
            ? new[]
            {
                ("JaPaperCraft", "Logo JA · Papel Recortado"),
                ("SabbathSchoolEditorial", "Escuela Sabática · Broadcast Editorial")
            }
            : new[]
            {
                ("RadiantSlam", "Luz Radiante & Clavado"),
                ("StopMotionSpin", "3 Giros & Collage Stop-Motion")
            };
        foreach (var (id, caption) in availableStyles)
        {
            var styleId = id;
            var btn = ActionButton(caption, "LogoStyle_" + styleId, () => SetAnimatedStyle(styleId));
            _styleButtons.Add((styleId, btn));
            styleRow.Children.Add(btn);
        }
        animStack.Children.Add(styleRow);

        // ---- STYLE 1 CONTROLS: RADIANT SLAM (Celestial backdrop) ----
        _radiantSlamPanel.Children.Add(SectionTitle("Fondo celestial animado (permanece vivo detrás)", 2));
        var themeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (id, caption) in new[] { ("RoyalGold", "Cielo Real + Oro"), ("CelestialBlue", "Aurora Azul"), ("AmberSanctuary", "Santuario Ámbar") })
        {
            var themeId = id;
            var btn = ActionButton(caption, "LogoTheme_" + themeId, () => SetAnimatedTheme(themeId));
            _themeButtons.Add((themeId, btn));
            themeRow.Children.Add(btn);
        }
        _radiantSlamPanel.Children.Add(themeRow);
        animStack.Children.Add(_radiantSlamPanel);

        // ---- STYLE 2 CONTROLS: STOP-MOTION SPIN & COLLAGE ----
        _stopMotionPanel.Children.Add(SectionTitle("Paleta de papel y collage (Stop-Motion)", 2));
        var smThemeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (id, caption) in new[] { ("RoyalPaper", "Papel Real & Oro"), ("EarthOlive", "Tierra & Olivo"), ("CoralPop", "Pop Juvenil & Coral") })
        {
            var themeId = id;
            var btn = ActionButton(caption, "LogoSmTheme_" + themeId, () => SetStopMotionTheme(themeId));
            _smThemeButtons.Add((themeId, btn));
            smThemeRow.Children.Add(btn);
        }
        _stopMotionPanel.Children.Add(smThemeRow);

        _stopMotionPanel.Children.Add(SectionTitle("Tipo de 3 giros y ritmo Stop-Motion", 4));
        var smMotionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (id, caption) in new[] { ("3D", "3 Giros 3D"), ("Flat", "3 Giros Planos") })
        {
            var spinId = id;
            var btn = ActionButton(caption, "LogoSmSpin_" + spinId, () => SetStopMotionSpin(spinId));
            _smSpinButtons.Add((spinId, btn));
            smMotionRow.Children.Add(btn);
        }
        foreach (var fps in new[] { 10, 12, 15 })
        {
            var fpsVal = fps;
            var btn = ActionButton($"{fpsVal} FPS", "LogoSmFps_" + fpsVal, () => SetStopMotionFps(fpsVal));
            _smFpsButtons.Add((fpsVal, btn));
            smMotionRow.Children.Add(btn);
        }
        _stopMotionPanel.Children.Add(smMotionRow);

        _stopMotionPanel.Children.Add(SectionTitle("Pausa suave automática (baja velocidad, hace ¡pum! y se pausa)", 4));
        var smPauseRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (sec, caption) in new[] { (60, "1 min (recomendado)"), (30, "30 s"), (120, "2 min"), (0, "Sin pausa") })
        {
            var pauseVal = sec;
            var btn = ActionButton(caption, "LogoSmPause_" + pauseVal, () => SetStopMotionPause(pauseVal));
            _smPauseButtons.Add((pauseVal, btn));
            smPauseRow.Children.Add(btn);
        }
        _stopMotionPanel.Children.Add(smPauseRow);
        animStack.Children.Add(_stopMotionPanel);

        // ---- STYLE 3 CONTROLS: LOGO JA PAPEL RECORTADO ----
        _jaPaperCraftPanel.Children.Add(SectionTitle("Logo JA · Papel Recortado (centrado, entrada pa-pa y salida en reversa)", 2));
        (_jaMotionSlider, _jaMotionReadout) = AddSlider(_jaPaperCraftPanel, "Movimiento / Shake suave", "LogoJaMotionIntensity", 0, 100, _options.JaMotionIntensity, 5,
            v => $"{(int)Math.Round(v)}%",
            v => UpdateAnimatedOption(o => o with { JaMotionIntensity = (int)Math.Round(v) }, refreshLiveOnly: true));
        _jaShowTextCheck = new CheckBox
        {
            Name = "LogoJaShowText",
            Content = "Mostrar texto «Jóvenes Adventistas» debajo (opcional)",
            IsChecked = _options.JaShowText,
            Margin = new Thickness(0, 4, 0, 8)
        };
        _jaShowTextCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { JaShowText = true });
        _jaShowTextCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { JaShowText = false });
        _jaPaperCraftPanel.Children.Add(_jaShowTextCheck);
        animStack.Children.Add(_jaPaperCraftPanel);

        // ---- STYLE 4 CONTROLS: ESCUELA SABÁTICA BROADCAST EDITORIAL ----
        _sabbathSchoolPanel.Children.Add(SectionTitle("Escuela Sabática · Broadcast Editorial (entrada sin fondo + reloj en hora real)", 2));
        var ssThemeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (id, caption) in new[] { ("CreamNavy", "Crema & Marino"), ("DeepNavy", "Marino Profundo") })
        {
            var themeId = id;
            var btn = ActionButton(caption, "LogoSsTheme_" + themeId, () => SetSabbathSchoolTheme(themeId));
            _ssThemeButtons.Add((themeId, btn));
            ssThemeRow.Children.Add(btn);
        }
        _sabbathSchoolPanel.Children.Add(ssThemeRow);

        _sabbathSchoolPanel.Children.Add(SectionTitle("Reloj en hora real", 4));
        var ssClockRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var (use24, caption) in new[] { (false, "12 horas (AM/PM)"), (true, "24 horas") })
        {
            var is24 = use24;
            var btn = ActionButton(caption, is24 ? "LogoSsClock_24h" : "LogoSsClock_12h", () => SetSabbathSchoolClockFormat(is24));
            _ssClockFormatButtons.Add((is24, btn));
            ssClockRow.Children.Add(btn);
        }
        _sabbathSchoolPanel.Children.Add(ssClockRow);

        _ssShowSecondsCheck = new CheckBox
        {
            Name = "LogoSsShowSeconds",
            Content = "Mostrar segundos en el reloj",
            IsChecked = _options.SabbathSchoolShowSeconds,
            Margin = new Thickness(0, 2, 0, 10)
        };
        _ssShowSecondsCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { SabbathSchoolShowSeconds = true }, refreshLiveOnly: true);
        _ssShowSecondsCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { SabbathSchoolShowSeconds = false }, refreshLiveOnly: true);
        _sabbathSchoolPanel.Children.Add(_ssShowSecondsCheck);

        _sabbathSchoolPanel.Children.Add(SectionTitle("Encabezado superior", 0));
        _ssTitleBox = new TextBox { Name = "LogoSsTitle", Text = _options.SabbathSchoolTitle, MaxLength = 80, Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetName(_ssTitleBox, "Encabezado superior de Escuela Sabática");
        _ssTitleBox.TextChanged += (_, _) => UpdateAnimatedOption(o => o with { SabbathSchoolTitle = _ssTitleBox.Text }, refreshLiveOnly: true);
        _sabbathSchoolPanel.Children.Add(_ssTitleBox);

        _sabbathSchoolPanel.Children.Add(SectionTitle("Título principal", 0));
        _ssSubtitleBox = new TextBox { Name = "LogoSsSubtitle", Text = _options.SabbathSchoolSubtitle, MaxLength = 80, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(_ssSubtitleBox, "Título principal de Escuela Sabática");
        _ssSubtitleBox.TextChanged += (_, _) => UpdateAnimatedOption(o => o with { SabbathSchoolSubtitle = _ssSubtitleBox.Text }, refreshLiveOnly: true);
        _sabbathSchoolPanel.Children.Add(_ssSubtitleBox);
        animStack.Children.Add(_sabbathSchoolPanel);

        // Official church wordmark + local church name ("Batey Ginebra" in Advent Sans, pure white)
        _showTextCheck = new CheckBox
        {
            Name = "LogoAnimatedShowText",
            Content = "Mostrar «Iglesia Adventista del Séptimo Día» e iglesia local",
            IsChecked = _options.ShowChurchText,
            Margin = new Thickness(0, 4, 0, 8)
        };
        _showTextCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = true });
        _showTextCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = false });
        animStack.Children.Add(_showTextCheck);

        _churchNamePanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        _churchNamePanel.Children.Add(SectionTitle("Nombre de la iglesia local (Advent Sans, blanco puro)", 0));
        _churchNameBox = new TextBox { Name = "LogoAnimatedChurchName", Text = _options.ChurchName, MaxLength = 60 };
        AutomationProperties.SetName(_churchNameBox, "Nombre de la iglesia local");
        _churchNameBox.TextChanged += (_, _) => UpdateAnimatedOption(o => o with { ChurchName = _churchNameBox.Text });
        _churchNamePanel.Children.Add(_churchNameBox);
        animStack.Children.Add(_churchNamePanel);

        // Shared entrance & exit timing controls
        (_entranceSlider, _entranceReadout) = AddSlider(animStack, "Duración de entrada", "LogoEntranceDuration", 1600, 4000, _options.EntranceMilliseconds, 100,
            v => (v / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " s",
            v => UpdateAnimatedOption(o => o with { EntranceMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));

        _useExitCheck = new CheckBox
        {
            Name = "LogoAnimatedUseExit",
            Content = "Usar salida animada propia al cambiar a otra escena",
            IsChecked = _options.UseAnimatedExit,
            Margin = new Thickness(0, 6, 0, 4)
        };
        (_exitSlider, _exitReadout) = AddSlider(animStack, "Duración de salida", "LogoExitDuration", 600, 2500, _options.ExitMilliseconds, 50,
            v => (v / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " s",
            v => UpdateAnimatedOption(o => o with { ExitMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));
        _exitSlider.IsEnabled = _options.UseAnimatedExit;
        _useExitCheck.Checked += (_, _) => { _exitSlider.IsEnabled = true; UpdateAnimatedOption(o => o with { UseAnimatedExit = true }, refreshLiveOnly: true); };
        _useExitCheck.Unchecked += (_, _) => { _exitSlider.IsEnabled = false; UpdateAnimatedOption(o => o with { UseAnimatedExit = false }, refreshLiveOnly: true); };
        // Place checkbox right before exit duration slider
        animStack.Children.Insert(animStack.Children.Count - 1, _useExitCheck);

        // RadiantSlam-only optical glow & slam impact sliders
        (_glowSlider, _glowReadout) = AddSlider(_radiantSlamPanel, "Intensidad de luz suave", "LogoAnimatedGlow", 20, 100, _options.GlowIntensity, 1,
            v => $"{(int)Math.Round(v)}%",
            v => UpdateAnimatedOption(o => o with { GlowIntensity = (int)Math.Round(v) }, refreshLiveOnly: true));

        (_impactSlider, _impactReadout) = AddSlider(_radiantSlamPanel, "Fuerza del impacto al clavarse", "LogoAnimatedImpact", 0, 100, _options.ImpactStrength, 1,
            v => $"{(int)Math.Round(v)}%",
            v => UpdateAnimatedOption(o => o with { ImpactStrength = (int)Math.Round(v) }, refreshLiveOnly: true));

        // Optional custom PNG symbol (for Adventist symbol styles)
        _customSymbolSection.Children.Add(SectionTitle("Símbolo PNG personalizado (opcional)", 10));
        var symRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var chooseSym = ActionButton("Elegir PNG…", "ChooseAnimatedLogoSymbol", ChooseCustomSymbol);
        chooseSym.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(chooseSym, Dock.Right);
        symRow.Children.Add(chooseSym);

        _clearCustomSymbolButton = ActionButton("Usar oficial", "ClearAnimatedLogoSymbol", () =>
        {
            UpdateAnimatedOption(o => o with { CustomSymbolPath = null });
            UpdateCustomSymbolUi();
        });
        _clearCustomSymbolButton.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(_clearCustomSymbolButton, Dock.Right);
        symRow.Children.Add(_clearCustomSymbolButton);

        _customSymbolLabel = new TextBlock
        {
            Foreground = (Brush)FindResource("MutedBrush"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        symRow.Children.Add(_customSymbolLabel);
        _customSymbolSection.Children.Add(symRow);
        animStack.Children.Add(_customSymbolSection);

        _animatedGroup.Content = animStack;

        var contentHost = new Grid();
        contentHost.Children.Add(_imagesGroup);
        contentHost.Children.Add(_animatedGroup);
        Grid.SetRow(contentHost, 1);
        root.Children.Add(contentHost);

        // Status & Footer
        _status.Foreground = (Brush)FindResource("AmberBrush");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);

        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = ActionButton("Cancelar", "CancelLogoSettings", () => DialogResult = false);
        cancel.IsCancel = true;
        var save = ActionButton("Guardar", "SaveLogoSettings", Save);
        save.Style = (Style)FindResource("PrimaryButton");
        save.IsDefault = true;
        footer.Children.Add(cancel);
        footer.Children.Add(save);
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        Content = root;
        Closed += (_, _) => StopAnimatedPreview();

        _initializing = false;
        RenderImages();
        UpdateCustomSymbolUi();
        ApplyModeVisuals(playEntranceIfAnimated: _options.IsAnimated);
    }

    private void BuildSampleLiveScene()
    {
        var grad = new LinearGradientBrush(Color.FromRgb(23, 50, 74), Color.FromRgb(18, 34, 52), 45);
        grad.Freeze();
        _previewSampleScene.Background = grad;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24) };
        stack.Children.Add(new TextBlock
        {
            Text = "«Lámpara es a mis pies tu palabra»",
            Foreground = Brushes.White,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = "SALMOS 119:105 · ESCENA EN VIVO DE MUESTRA",
            Foreground = new SolidColorBrush(Color.FromRgb(186, 230, 253)),
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0)
        });
        _previewSampleScene.Children.Add(stack);
    }

    private void SetMode(string mode)
    {
        if (string.Equals(_options.Mode, mode, StringComparison.OrdinalIgnoreCase)) return;
        _options = (_options with { Mode = mode }).Normalize();
        ApplyModeVisuals(playEntranceIfAnimated: _options.IsAnimated);
    }

    private void ApplyModeVisuals(bool playEntranceIfAnimated)
    {
        bool animated = _options.IsAnimated;
        _imagesGroup.Visibility = animated ? Visibility.Collapsed : Visibility.Visible;
        _animatedGroup.Visibility = animated ? Visibility.Visible : Visibility.Collapsed;

        var primaryStyle = (Style)FindResource("PrimaryButton");
        var defaultStyle = (Style)FindResource(typeof(Button));
        _modeImagesButton.Style = animated ? defaultStyle : primaryStyle;
        _modeAnimatedButton.Style = animated ? primaryStyle : defaultStyle;
        AutomationProperties.SetItemStatus(_modeImagesButton, animated ? "" : "Seleccionado");
        AutomationProperties.SetItemStatus(_modeAnimatedButton, animated ? "Seleccionado" : "");

        UpdateThemeButtons();
        _churchNamePanel.Visibility = ShouldShowChurchNameBox() ? Visibility.Visible : Visibility.Collapsed;

        if (animated)
        {
            if (playEntranceIfAnimated) ReplayAnimatedPreview();
            else _animatedPreview.ShowSettled(_options);
        }
        else
        {
            StopAnimatedPreview();
        }
    }

    private void SetAnimatedStyle(string styleId)
    {
        if (string.Equals(_options.AnimatedStyle, styleId, StringComparison.OrdinalIgnoreCase)) return;
        _options = (_options with { AnimatedStyle = styleId }).Normalize();
        UpdateThemeButtons();
        if (_options.IsAnimated) ReplayAnimatedPreview();
    }

    private void SetAnimatedTheme(string themeId)
    {
        _options = (_options with { AnimatedTheme = themeId }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void SetStopMotionTheme(string themeId)
    {
        _options = (_options with { StopMotionTheme = themeId }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void SetStopMotionSpin(string spinMode)
    {
        _options = (_options with { StopMotionSpinMode = spinMode }).Normalize();
        UpdateThemeButtons();
        if (_options.IsAnimated) ReplayAnimatedPreview();
    }

    private void SetStopMotionFps(int fps)
    {
        _options = (_options with { StopMotionFps = fps }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void SetStopMotionPause(int pauseSeconds)
    {
        _options = (_options with { StopMotionPauseAfterSeconds = pauseSeconds }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void SetSabbathSchoolTheme(string themeId)
    {
        _options = (_options with { SabbathSchoolTheme = themeId }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void SetSabbathSchoolClockFormat(bool use24Hour)
    {
        _options = (_options with { SabbathSchoolUse24Hour = use24Hour }).Normalize();
        UpdateThemeButtons();
        _animatedPreview.Configure(_options);
    }

    private void UpdateThemeButtons()
    {
        var primaryStyle = (Style)FindResource("PrimaryButton");
        var defaultStyle = (Style)FindResource(typeof(Button));
        bool stopMotion = _options.IsStopMotion;
        bool jaPaper = _options.IsJaPaperCraft;
        bool sabbathSchool = _options.IsSabbathSchoolEditorial;
        _radiantSlamPanel.Visibility = (!stopMotion && !jaPaper && !sabbathSchool) ? Visibility.Visible : Visibility.Collapsed;
        _stopMotionPanel.Visibility = stopMotion ? Visibility.Visible : Visibility.Collapsed;
        _jaPaperCraftPanel.Visibility = jaPaper ? Visibility.Visible : Visibility.Collapsed;
        _sabbathSchoolPanel.Visibility = sabbathSchool ? Visibility.Visible : Visibility.Collapsed;
        _customSymbolSection.Visibility = (jaPaper || sabbathSchool) ? Visibility.Collapsed : Visibility.Visible;
        _showTextCheck.Visibility = (jaPaper || sabbathSchool) ? Visibility.Collapsed : Visibility.Visible;
        _churchNamePanel.Visibility = ShouldShowChurchNameBox() ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (id, btn) in _styleButtons)
        {
            bool selected = string.Equals(id, _options.AnimatedStyle, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _themeButtons)
        {
            bool selected = string.Equals(id, _options.AnimatedTheme, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _smThemeButtons)
        {
            bool selected = string.Equals(id, _options.StopMotionTheme, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _smSpinButtons)
        {
            bool selected = string.Equals(id, _options.StopMotionSpinMode, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (fps, btn) in _smFpsButtons)
        {
            bool selected = fps == _options.StopMotionFps;
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (sec, btn) in _smPauseButtons)
        {
            bool selected = sec == _options.StopMotionPauseAfterSeconds;
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _ssThemeButtons)
        {
            bool selected = string.Equals(id, _options.SabbathSchoolTheme, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (use24, btn) in _ssClockFormatButtons)
        {
            bool selected = use24 == _options.SabbathSchoolUse24Hour;
            btn.Style = selected ? primaryStyle : defaultStyle;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
    }

    private bool ShouldShowChurchNameBox() =>
        !_options.IsSabbathSchoolEditorial && (_options.IsJaPaperCraft ? _options.JaShowText : _options.ShowChurchText);

    private void UpdateAnimatedOption(Func<LogoPlaybackOptions, LogoPlaybackOptions> update, bool refreshLiveOnly = false)
    {
        if (_initializing) return;
        _options = update(_options).Normalize();
        _churchNamePanel.Visibility = ShouldShowChurchNameBox() ? Visibility.Visible : Visibility.Collapsed;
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
        _previewSampleScene.RenderTransform = Transform.Identity;
        _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
        _animatedPreview.ShowSettled(_options);
        _animatedPreview.StartExit(_options, externalProgressSync: true);
        _previewEntranceClock.Restart();
        _previewEntranceTimer.Start();
    }

    private void TickPreviewEntrance()
    {
        if (!_options.IsAnimated || !IsVisible)
        {
            _previewEntranceTimer.Stop();
            return;
        }
        if (_previewPlayingExit)
        {
            double exitMs = Math.Max(400.0, _options.ExitMilliseconds);
            double e = Math.Clamp(_previewEntranceClock.Elapsed.TotalMilliseconds / exitMs, 0.0, 1.0);
            var (inOpacity, inScale) = AnimatedLogoView.ComputeIncomingTransformOnExit(_options, e);
            _previewSampleScene.Opacity = inOpacity;
            _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
            _previewSampleScene.RenderTransform = inScale > 1.0005 ? new ScaleTransform(inScale, inScale) : Transform.Identity;
            _animatedPreview.SyncExitProgress(e);

            if (e >= 1.0)
            {
                _previewEntranceTimer.Stop();
                _previewPlayingExit = false;
                _previewSampleScene.Opacity = 1;
                _previewSampleScene.RenderTransform = Transform.Identity;
            }
            return;
        }
        double durMs = Math.Max(400.0, _options.EntranceMilliseconds);
        double p = Math.Clamp(_previewEntranceClock.Elapsed.TotalMilliseconds / durMs, 0.0, 1.0);
        var (outOpacity, outScale) = AnimatedLogoView.ComputeOutgoingTransform(_options, p);
        _previewSampleScene.Opacity = outOpacity;
        _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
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

    private void StopAnimatedPreview()
    {
        _previewEntranceTimer.Stop();
        _previewEntranceClock.Stop();
        _previewPlayingExit = false;
        _animatedPreview.Stop();
    }

    private void ChooseCustomSymbol()
    {
        var picker = new OpenFileDialog
        {
            Title = "Elegir símbolo PNG transparente",
            Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.webp",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        UpdateAnimatedOption(o => o with { CustomSymbolPath = picker.FileName });
        UpdateCustomSymbolUi();
    }

    private void UpdateCustomSymbolUi()
    {
        bool hasCustom = !string.IsNullOrWhiteSpace(_options.CustomSymbolPath);
        _clearCustomSymbolButton.Visibility = hasCustom ? Visibility.Visible : Visibility.Collapsed;
        _customSymbolLabel.Text = hasCustom
            ? Path.GetFileName(_options.CustomSymbolPath)
            : "Usando el símbolo oficial adventista integrado.";
    }

    private TextBlock SectionTitle(string text, double topMargin = 0) => new()
    {
        Text = text,
        Foreground = (Brush)FindResource("MutedBrush"),
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, topMargin, 0, 6)
    };

    private (Slider Slider, TextBlock Readout) AddSlider(Panel parent, string label, string name, double min, double max, double current,
        double tick, Func<double, string> format, Action<double> onChanged)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var readout = new TextBlock { Text = format(current), FontSize = 12, FontWeight = FontWeights.SemiBold };
        DockPanel.SetDock(readout, Dock.Right);
        top.Children.Add(readout);
        top.Children.Add(new TextBlock { Text = label, Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(top);

        var slider = new Slider
        {
            Name = name,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(current, min, max),
            TickFrequency = tick,
            SmallChange = tick,
            IsSnapToTickEnabled = true
        };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) =>
        {
            readout.Text = format(e.NewValue);
            onChanged(e.NewValue);
        };
        stack.Children.Add(slider);
        parent.Children.Add(stack);
        return (slider, readout);
    }

    private static Button ActionButton(string caption, string name, Action action)
    {
        var button = new Button { Content = caption, Name = name, Margin = new Thickness(0, 0, 8, 6) };
        button.Click += (_, _) => action();
        AutomationProperties.SetName(button, caption.TrimStart('↑', '↓', '+', '▶', ' '));
        return button;
    }

    private static FrameworkElement Field(string caption, TextBox input)
    {
        var field = new StackPanel { Margin = new Thickness(0, 0, 20, 6) };
        var label = new Label { Content = caption, Target = input, Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 6) };
        AutomationProperties.SetName(input, caption);
        field.Children.Add(label); field.Children.Add(input);
        return field;
    }

    private DataTemplate CreateImageTemplate()
    {
        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(DockPanel.LastChildFillProperty, true);
        var thumbnail = new FrameworkElementFactory(typeof(MediaThumbnail));
        thumbnail.SetValue(WidthProperty, 96d); thumbnail.SetValue(HeightProperty, 54d);
        thumbnail.SetValue(MarginProperty, new Thickness(0, 0, 14, 0));
        thumbnail.SetValue(DockPanel.DockProperty, Dock.Left);
        thumbnail.SetBinding(MediaThumbnail.CueProperty, new Binding(nameof(LogoImage.Cue)));
        row.AppendChild(thumbnail);
        var caption = new FrameworkElementFactory(typeof(TextBlock));
        caption.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        caption.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        caption.SetBinding(TextBlock.TextProperty, new Binding(nameof(LogoImage.Title)));
        caption.SetBinding(ToolTipProperty, new Binding(nameof(LogoImage.Path)));
        row.AppendChild(caption);
        return new DataTemplate { VisualTree = row };
    }

    private void RenderImages()
    {
        var selected = SelectedPath;
        var rows = _images.Select(path => new LogoImage(path)).ToList();
        _gallery.ItemsSource = rows;
        _gallery.SelectedItem = rows.FirstOrDefault(row => string.Equals(row.Path, selected, StringComparison.OrdinalIgnoreCase)) ?? rows.FirstOrDefault();
        SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
        if (_gallery.SelectedItem is not null) _gallery.ScrollIntoView(_gallery.SelectedItem);
        _empty.Visibility = _images.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateActions();
    }

    private void UpdateActions()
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
            Title = "Agregar imágenes al logo", Multiselect = true, CheckFileExists = true,
            Filter = "Imágenes|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.wdp"
        };
        if (picker.ShowDialog(this) != true) return;
        foreach (var path in picker.FileNames)
            if (!_images.Contains(path, StringComparer.OrdinalIgnoreCase)) _images.Add(path);
        RenderImages();
    }

    private void RemoveSelected()
    {
        var index = _gallery.SelectedIndex;
        if (index < 0 || index >= _images.Count) return;
        _images.RemoveAt(index);
        SelectedPath = _images.Count == 0 ? null : _images[Math.Min(index, _images.Count - 1)];
        RenderImages();
    }

    private void MoveSelected(int offset)
    {
        var index = _gallery.SelectedIndex; var target = index + offset;
        if (index < 0 || target < 0 || target >= _images.Count) return;
        (_images[index], _images[target]) = (_images[target], _images[index]);
        RenderImages();
    }

    private void Save()
    {
        double interval = _options.IntervalSeconds;
        int transition = _options.TransitionMilliseconds;
        if (!_options.IsAnimated)
        {
            if ((!double.TryParse(_interval.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out interval)
                && !double.TryParse(_interval.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out interval))
                || !double.IsFinite(interval) || interval < 1 || interval > 3600)
            {
                ShowError("Tiempo por imagen: entre 1 y 3600 segundos.", _interval); return;
            }
            if (!int.TryParse(_transition.Text, out transition) || transition < 100 || transition > 3000)
            {
                ShowError("Duración de transición: entre 100 y 3000 ms.", _transition); return;
            }
        }
        _options = (_options with
        {
            IntervalSeconds = interval,
            TransitionMilliseconds = transition,
            ChurchName = _churchNameBox.Text,
            SabbathSchoolTitle = _ssTitleBox.Text,
            SabbathSchoolSubtitle = _ssSubtitleBox.Text
        }).Normalize();
        DialogResult = true;
    }

    private void ShowError(string message, TextBox field)
    {
        _status.Text = message; _status.Visibility = Visibility.Visible;
        field.Focus(); field.SelectAll();
    }

    private sealed class LogoImage
    {
        public string Path { get; }
        public string Title { get; }
        public Cue Cue { get; }
        public LogoImage(string path)
        {
            Path = path;
            Title = System.IO.Path.GetFileNameWithoutExtension(path);
            Cue = new Cue { Title = Title, Kind = CueKind.Image, FilePath = path };
        }
    }
}
