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
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Culto.Extensibility;
using Microsoft.Win32;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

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
    private readonly ListBox _gallery = new() { Name = "LogoImages", HorizontalContentAlignment = HorizontalAlignment.Stretch, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly TextBlock _empty = new() { Text = "Sin imágenes agregadas", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, FontSize = 13 };
    private readonly TextBlock _status = new() { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _remove, _up, _down;
    private readonly TextBox _interval = new() { Name = "LogoIntervalSeconds", MinWidth = 120 };
    private readonly TextBox _transition = new() { Name = "LogoTransitionMilliseconds", MinWidth = 120 };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontSize = 12 };
    private readonly Image _staticPreviewImage = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _staticPreviewEmpty = new() { Text = "Selecciona o agrega una imagen para previsualizarla", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(16), FontSize = 12 };

    // Two-group Logo selector: Normal Images vs Live Animated Logo
    private readonly Button _modeImagesButton;
    private readonly Button _modeAnimatedButton;
    private readonly Grid _imagesGroup = new();
    private readonly Grid _animatedGroup = new();

    // Live animated logo editor controls (extensible via CultoPackageManager)
    private readonly AnimatedLogoView _animatedPreview = new();
    private readonly Grid _previewSampleScene = new();
    private readonly VSyncFrameLoop _previewEntranceTimer;
    private readonly Stopwatch _previewEntranceClock = new();
    private bool _previewPlayingExit;
    private bool _previewSkipPhrase;
    private bool _phraseAlreadyPlayed;
    private readonly Button _previewLogoOnlyButton;
    private readonly Button _rearmPhraseButton;

    private readonly StackPanel _styleRow = new();
    private readonly List<(string Id, Border RowFrame, Button SelectButton, Button DeleteButton)> _styleRows = [];
    private readonly TextBlock _stylesCountBadge = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _restoreHiddenStylesButton;
    private readonly TextBlock _activeStyleBadge = new() { FontSize = 11, FontWeight = FontWeights.SemiBold };
    private readonly Border _activeStyleBadgeFrame;

    private readonly Border _appearanceCard;
    private readonly Border _identityCard;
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
    private readonly TextBlock _customSymbolLabel = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _clearCustomSymbolButton;
    private LogoPlaybackOptions _options;
    private bool _initializing = true;

    private bool _confirmPackageDeletion = true;

    public List<string> Images => [.. _images];
    public string? SelectedPath { get; private set; }
    public LogoPlaybackOptions Options => _options with { };
    public bool ResetPhraseOnceRequested { get; private set; }

    private LogoCatalogGroup CatalogGroup => _catalogMode == LogoCatalogMode.Varied ? LogoCatalogGroup.Varied : LogoCatalogGroup.Primary;

    public LogoSettingsDialog(IReadOnlyList<string> images, string? selectedPath, LogoPlaybackOptions options,
        LogoCatalogMode catalogMode = LogoCatalogMode.Adventist, bool phraseAlreadyPlayed = false)
    {
        _phraseAlreadyPlayed = phraseAlreadyPlayed;
        _catalogMode = catalogMode;
        _images = images.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        SelectedPath = selectedPath;
        _options = (options ?? new()).Normalize();

        EnsureStyleMatchesCatalog();

        Style = (Style)Application.Current.FindResource(typeof(Window));
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/CultoStudio;component/Dialogs/TransitionEditorTheme.xaml", UriKind.Relative)
        });
        Title = _catalogMode == LogoCatalogMode.Varied ? "Logos variados" : "Logo";
        Width = Math.Min(1040, SystemParameters.WorkArea.Width - 48);
        Height = Math.Min(700, SystemParameters.WorkArea.Height - 48);
        MinWidth = Math.Min(820, SystemParameters.WorkArea.Width - 48);
        MinHeight = Math.Min(560, SystemParameters.WorkArea.Height - 48);
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        Background = CanvasBg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Top Studio Header
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        // ==================== TOP STUDIO HEADER ====================
        var topBar = new Grid { Margin = new Thickness(22, 12, 22, 12) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = _catalogMode == LogoCatalogMode.Varied ? "Logos variados" : "Logo",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextInk,
            VerticalAlignment = VerticalAlignment.Center
        });
        topBar.Children.Add(titleStack);

        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var segmentedShell = new Border
        {
            Background = InputBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            Margin = new Thickness(0, 0, 12, 0)
        };
        var modeBar = new StackPanel { Orientation = Orientation.Horizontal };
        _modeImagesButton = StudioButton("Imágenes", "LogoModeImages", () => SetMode("Images"));
        _modeAnimatedButton = StudioButton("Logo animado", "LogoModeAnimated", () => SetMode("Animated"));
        _modeImagesButton.Height = 30; _modeImagesButton.MinHeight = 30; _modeImagesButton.Padding = new Thickness(14, 0, 14, 0);
        _modeAnimatedButton.Height = 30; _modeAnimatedButton.MinHeight = 30; _modeAnimatedButton.Padding = new Thickness(14, 0, 14, 0);
        _modeImagesButton.Margin = new Thickness(0, 0, 2, 0);
        _modeAnimatedButton.Margin = new Thickness(0);
        modeBar.Children.Add(_modeImagesButton);
        modeBar.Children.Add(_modeAnimatedButton);
        segmentedShell.Child = modeBar;
        headerActions.Children.Add(segmentedShell);

        var importPackBtn = StudioButton("+ Importar…", "ImportLogoPackage", ImportPackageClick);
        importPackBtn.Height = 34; importPackBtn.Padding = new Thickness(12, 0, 12, 0);
        importPackBtn.Margin = new Thickness(0, 0, 6, 0);
        importPackBtn.ToolTip = "Importar un paquete de logo animado (.cultopack / .dll)";
        var managePacksBtn = StudioButton("Paquetes…", "ManageLogoPackages", ManagePackagesClick);
        managePacksBtn.Height = 34; managePacksBtn.Padding = new Thickness(12, 0, 12, 0);
        managePacksBtn.Margin = new Thickness(0);
        managePacksBtn.ToolTip = "Administrar, eliminar o respaldar paquetes instalados";
        headerActions.Children.Add(importPackBtn);
        headerActions.Children.Add(managePacksBtn);
        Grid.SetColumn(headerActions, 1);
        topBar.Children.Add(headerActions);

        var headerFrame = new Border
        {
            Background = PanelBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = topBar
        };
        root.Children.Add(headerFrame);

        // ==================== GROUP 1: NORMAL IMAGES (2-COLUMN STUDIO) ====================
        _imagesGroup.Margin = new Thickness(20, 16, 20, 16);
        _imagesGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        _imagesGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _imagesGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star), MinWidth = 300 });

        var galleryCardStack = new Grid();
        galleryCardStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        galleryCardStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var add = StudioButton("+ Agregar", "AddLogoImages", AddImages, primary: true);
        add.Margin = new Thickness(0, 0, 8, 4);
        _remove = StudioButton("Quitar", "RemoveLogoImage", RemoveSelected);
        _remove.Margin = new Thickness(0, 0, 8, 4);
        _up = StudioButton("↑ Subir", "MoveLogoImageUp", () => MoveSelected(-1));
        _up.Margin = new Thickness(0, 0, 8, 4);
        _down = StudioButton("↓ Bajar", "MoveLogoImageDown", () => MoveSelected(1));
        _down.Margin = new Thickness(0, 0, 0, 4);
        toolbar.Children.Add(add);
        toolbar.Children.Add(_remove);
        toolbar.Children.Add(_up);
        toolbar.Children.Add(_down);
        galleryCardStack.Children.Add(toolbar);

        _gallery.ItemTemplate = BuildCardTemplate();
        _gallery.SelectionChanged += (_, _) =>
        {
            SelectedPath = (_gallery.SelectedItem as LogoImage)?.Path;
            UpdateButtons();
            UpdateStaticPreview();
        };
        AutomationProperties.SetName(_gallery, "Imágenes del logo e imagen inicial");
        _empty.Foreground = Muted;
        var galleryGrid = new Grid();
        galleryGrid.Children.Add(_gallery);
        galleryGrid.Children.Add(_empty);
        var galleryHost = new Border
        {
            Background = InputBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6),
            Child = galleryGrid
        };
        Grid.SetRow(galleryHost, 1);
        galleryCardStack.Children.Add(galleryHost);

        var leftImagesCard = StudioCard(galleryCardStack, 16);
        _imagesGroup.Children.Add(leftImagesCard);

        var rightImagesStack = new StackPanel();
        rightImagesStack.Children.Add(Text("Vista previa y tiempos", 14, bold: true));
        _staticPreviewEmpty.Foreground = Muted;
        var staticStageGrid = new Grid { ClipToBounds = true, Background = Brushes.Black };
        staticStageGrid.Children.Add(_staticPreviewImage);
        staticStageGrid.Children.Add(_staticPreviewEmpty);
        var staticStageBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            Child = staticStageGrid
        };
        rightImagesStack.Children.Add(new AspectRatioBox { Child = staticStageBorder, MaxHeight = 220, Margin = new Thickness(0, 12, 0, 6) });
        _hint.Foreground = Muted;
        rightImagesStack.Children.Add(_hint);

        var fields = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        _interval.Text = _options.IntervalSeconds.ToString("0.#", CultureInfo.CurrentCulture);
        _transition.Text = _options.TransitionMilliseconds.ToString(CultureInfo.CurrentCulture);
        StyleTextBox(_interval);
        StyleTextBox(_transition);
        fields.Children.Add(Field("Tiempo por imagen (s)", _interval));
        fields.Children.Add(Field("Fundido entre imágenes (ms)", _transition));
        rightImagesStack.Children.Add(fields);

        var rightImagesCard = StudioCard(rightImagesStack, 16);
        rightImagesCard.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(rightImagesCard, 2);
        _imagesGroup.Children.Add(rightImagesCard);

        // ==================== GROUP 2: LIVE ANIMATED LOGO (2-COLUMN STUDIO) ====================
        _animatedGroup.Margin = new Thickness(20, 16, 20, 16);
        _animatedGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.08, GridUnitType.Star), MinWidth = 370 });
        _animatedGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _animatedGroup.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 340 });

        // Left Column (Sticky): Live Preview Card + Styles List Card
        var leftColumn = new Grid();
        leftColumn.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftColumn.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var previewCardStack = new StackPanel();
        var previewHeader = new DockPanel();
        _activeStyleBadgeFrame = new Border
        {
            Background = Brush("#142F4D"),
            BorderBrush = Primary,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 2, 8, 2),
            Child = _activeStyleBadge
        };
        _activeStyleBadge.Foreground = PrimaryText;
        DockPanel.SetDock(_activeStyleBadgeFrame, Dock.Right);
        previewHeader.Children.Add(_activeStyleBadgeFrame);
        previewHeader.Children.Add(Text("Vista previa en vivo", 13.5, bold: true));
        previewCardStack.Children.Add(previewHeader);

        BuildSampleLiveScene();
        _animatedPreview.SetAudioState(muted: true, volume: 0);
        var stageGrid = new Grid { ClipToBounds = true, Background = Brushes.Black };
        stageGrid.Children.Add(_previewSampleScene);
        stageGrid.Children.Add(_animatedPreview);
        var stageBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            Child = stageGrid
        };
        var previewBox = new AspectRatioBox { Child = stageBorder, MaxHeight = 210, Margin = new Thickness(0, 8, 0, 8) };
        previewCardStack.Children.Add(previewBox);

        var previewButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        var replayButton = StudioButton("▶ Entrada", "PreviewAnimatedLogo", ReplayAnimatedPreview, primary: true);
        replayButton.Height = 32; replayButton.MinHeight = 32; replayButton.Padding = new Thickness(12, 0, 12, 0);
        replayButton.Margin = new Thickness(0, 0, 6, 4);
        _previewLogoOnlyButton = StudioButton("▶ Solo logo", "PreviewAnimatedLogoSkipPhrase", ReplayAnimatedLogoOnlyPreview);
        _previewLogoOnlyButton.Height = 32; _previewLogoOnlyButton.MinHeight = 32; _previewLogoOnlyButton.Padding = new Thickness(11, 0, 11, 0);
        _previewLogoOnlyButton.Margin = new Thickness(0, 0, 6, 4);
        _previewLogoOnlyButton.Visibility = Visibility.Collapsed;
        var settledButton = StudioButton("■ Ver final", "PreviewAnimatedLogoSettled", ShowSettledPreview);
        settledButton.Height = 32; settledButton.MinHeight = 32; settledButton.Padding = new Thickness(11, 0, 11, 0);
        settledButton.Margin = new Thickness(0, 0, 6, 4);
        var exitButton = StudioButton("▶ Salida", "PreviewAnimatedLogoExit", ReplayAnimatedExitPreview);
        exitButton.Height = 32; exitButton.MinHeight = 32; exitButton.Padding = new Thickness(11, 0, 11, 0);
        exitButton.Margin = new Thickness(0, 0, 6, 4);
        _rearmPhraseButton = StudioButton("↺ Armar frase de nuevo", "ResetPhraseMorphOnce", () =>
        {
            ResetPhraseOnceRequested = true;
            _phraseAlreadyPlayed = false;
            if (_rearmPhraseButton is not null)
            {
                _rearmPhraseButton.Visibility = Visibility.Collapsed;
            }
            SetInlineStatus("Frase lista: volverá a reproducirse en la próxima proyección del logo.", isError: false);
            ReplayAnimatedPreview();
        });
        _rearmPhraseButton.Height = 32; _rearmPhraseButton.MinHeight = 32; _rearmPhraseButton.Padding = new Thickness(11, 0, 11, 0);
        _rearmPhraseButton.Margin = new Thickness(0, 0, 0, 4);
        _rearmPhraseButton.Visibility = Visibility.Collapsed;
        previewButtons.Children.Add(replayButton);
        previewButtons.Children.Add(_previewLogoOnlyButton);
        previewButtons.Children.Add(settledButton);
        previewButtons.Children.Add(exitButton);
        previewButtons.Children.Add(_rearmPhraseButton);
        previewCardStack.Children.Add(previewButtons);

        var previewHint = Text("Entra y sale sin fondo sobre la escena en vivo.", 11.5, Muted);
        previewHint.Margin = new Thickness(0, 2, 0, 0);
        previewCardStack.Children.Add(previewHint);

        var previewCard = StudioCard(previewCardStack, 12);
        previewCard.Margin = new Thickness(0, 0, 0, 10);
        leftColumn.Children.Add(previewCard);

        // Styles list card (fills remaining left column height with its own scroll)
        var stylesCardGrid = new Grid();
        stylesCardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stylesCardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var stylesHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        _restoreHiddenStylesButton = StudioButton("Restaurar ocultos", "RestoreHiddenLogoStyles", RestoreHiddenStylesClick);
        _restoreHiddenStylesButton.Height = 28; _restoreHiddenStylesButton.MinHeight = 28;
        _restoreHiddenStylesButton.Padding = new Thickness(10, 0, 10, 0);
        _restoreHiddenStylesButton.FontSize = 11.5;
        _restoreHiddenStylesButton.Margin = new Thickness(0);
        _restoreHiddenStylesButton.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_restoreHiddenStylesButton, Dock.Right);
        stylesHeader.Children.Add(_restoreHiddenStylesButton);

        var stylesTitleGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        stylesTitleGroup.Children.Add(Text(_catalogMode == LogoCatalogMode.Varied ? "Estilos variados" : "Estilos disponibles", 13.5, bold: true));
        _stylesCountBadge.Foreground = Muted;
        stylesTitleGroup.Children.Add(_stylesCountBadge);
        stylesHeader.Children.Add(stylesTitleGroup);
        stylesCardGrid.Children.Add(stylesHeader);

        var stylesScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 4, 0),
            Content = _styleRow
        };
        Grid.SetRow(stylesScroll, 1);
        stylesCardGrid.Children.Add(stylesScroll);

        var stylesCard = StudioCard(stylesCardGrid, 14);
        Grid.SetRow(stylesCard, 1);
        leftColumn.Children.Add(stylesCard);
        _animatedGroup.Children.Add(leftColumn);

        // Right Column: Independent ScrollViewer Inspector with 3 Clean Cards
        var inspectorStack = new StackPanel { Margin = new Thickness(0, 0, 4, 4) };

        // Card 1: Apariencia y paleta
        var appearanceBody = new StackPanel();
        appearanceBody.Children.Add(SectionHeader("Apariencia y paleta"));

        _builtInThemePanel.Children.Add(SectionTitle("Fondo base (estilo genérico integrado)", 2));
        var builtInThemeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (id, caption) in new[] { ("Midnight", "Azul Noche"), ("WarmCharcoal", "Ámbar Oscuro"), ("DeepEmerald", "Esmeralda Profundo") })
        {
            var tid = id;
            var btn = StudioButton(caption, "LogoBaseTheme_" + tid, () => SetBuiltInTheme(tid));
            btn.Margin = new Thickness(0, 0, 8, 6);
            _builtInThemeButtons.Add((tid, btn));
            builtInThemeRow.Children.Add(btn);
        }
        _builtInThemePanel.Children.Add(builtInThemeRow);
        appearanceBody.Children.Add(_builtInThemePanel);
        appearanceBody.Children.Add(_extensionOptionsHost);

        _appearanceCard = StudioCard(appearanceBody, 16);
        _appearanceCard.Margin = new Thickness(0, 0, 0, 12);
        inspectorStack.Children.Add(_appearanceCard);

        // Card 2: Texto e imagen
        var identityBody = new StackPanel();
        identityBody.Children.Add(SectionHeader("Texto e imagen"));
        _showTextCheck = new CheckBox
        {
            Name = "LogoAnimatedShowText",
            Content = "Mostrar nombre de iglesia en pantalla",
            IsChecked = _options.ShowChurchText,
            Foreground = TextInk,
            Margin = new Thickness(0, 2, 0, 10)
        };
        _showTextCheck.Checked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = true });
        _showTextCheck.Unchecked += (_, _) => UpdateAnimatedOption(o => o with { ShowChurchText = false });
        identityBody.Children.Add(_showTextCheck);

        _churchNameBox = new TextBox { Name = "LogoAnimatedChurchName", Text = _options.ChurchName, MaxLength = 60 };
        StyleTextBox(_churchNameBox);
        _churchNameBox.TextChanged += (_, _) => UpdateAnimatedOption(o => o with { ChurchName = _churchNameBox.Text }, refreshLiveOnly: true);
        _churchNamePanel.Children.Add(SectionTitle("Nombre de la iglesia", 0));
        _churchNamePanel.Children.Add(_churchNameBox);
        _churchNamePanel.Margin = new Thickness(0, 0, 0, 10);
        identityBody.Children.Add(_churchNamePanel);

        _customSymbolSection.Children.Add(SectionTitle("Imagen / símbolo personalizado (PNG opcional)", 2));
        var customSymRow = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        var symButtons = new StackPanel { Orientation = Orientation.Horizontal };
        var chooseSym = StudioButton("Elegir PNG…", "ChooseAnimatedLogoSymbol", ChooseCustomSymbol);
        chooseSym.Margin = new Thickness(0, 0, 6, 0);
        _clearCustomSymbolButton = StudioButton("Quitar PNG", "ClearAnimatedLogoSymbol", () =>
        {
            UpdateAnimatedOption(o => o with { CustomSymbolPath = null }, refreshLiveOnly: true);
            UpdateCustomSymbolLabel();
        });
        _clearCustomSymbolButton.Margin = new Thickness(0);
        symButtons.Children.Add(chooseSym);
        symButtons.Children.Add(_clearCustomSymbolButton);
        DockPanel.SetDock(symButtons, Dock.Left);
        customSymRow.Children.Add(symButtons);
        _customSymbolLabel.Foreground = Muted;
        customSymRow.Children.Add(_customSymbolLabel);
        _customSymbolSection.Children.Add(customSymRow);
        identityBody.Children.Add(_customSymbolSection);

        _identityCard = StudioCard(identityBody, 16);
        _identityCard.Margin = new Thickness(0, 0, 0, 12);
        inspectorStack.Children.Add(_identityCard);

        // Card 3: Tiempos y animación
        var timingBody = new StackPanel();
        timingBody.Children.Add(SectionHeader("Tiempos y animación"));
        (_entranceSlider, _entranceReadout) = AddSlider(timingBody, "Duración de entrada", "LogoEntranceDuration", 1000, 4000, _options.EntranceMilliseconds, 100,
            Jade, v => $"{v / 1000.0:0.0} s", v => UpdateAnimatedOption(o => o with { EntranceMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));

        _useExitCheck = new CheckBox
        {
            Name = "LogoAnimatedUseExit",
            Content = "Usar salida animada al cambiar de escena",
            IsChecked = _options.UseAnimatedExit,
            Foreground = TextInk,
            Margin = new Thickness(0, 4, 0, 8)
        };
        timingBody.Children.Add(_useExitCheck);

        (_exitSlider, _exitReadout) = AddSlider(timingBody, "Duración de salida", "LogoExitDuration", 600, 2500, _options.ExitMilliseconds, 50,
            Cyan, v => $"{v / 1000.0:0.00} s", v => UpdateAnimatedOption(o => o with { ExitMilliseconds = (int)Math.Round(v) }, refreshLiveOnly: true));
        _exitSlider.IsEnabled = _options.UseAnimatedExit;
        _useExitCheck.Checked += (_, _) =>
        {
            _exitSlider.IsEnabled = true;
            UpdateAnimatedOption(o => o with { UseAnimatedExit = true }, refreshLiveOnly: true);
        };
        _useExitCheck.Unchecked += (_, _) =>
        {
            _exitSlider.IsEnabled = false;
            UpdateAnimatedOption(o => o with { UseAnimatedExit = false }, refreshLiveOnly: true);
        };

        (_glowSlider, _glowReadout) = AddSlider(_glowImpactPanel, "Intensidad de luz suave", "LogoAnimatedGlow", 20, 100, _options.GlowIntensity, 1,
            Violet, v => $"{(int)v} %", v => UpdateAnimatedOption(o => o with { GlowIntensity = (int)Math.Round(v) }, refreshLiveOnly: true));
        (_impactSlider, _impactReadout) = AddSlider(_glowImpactPanel, "Fuerza del impacto al clavarse", "LogoAnimatedImpact", 0, 100, _options.ImpactStrength, 1,
            Violet, v => $"{(int)v} %", v => UpdateAnimatedOption(o => o with { ImpactStrength = (int)Math.Round(v) }, refreshLiveOnly: true));
        timingBody.Children.Add(_glowImpactPanel);

        var timingCard = StudioCard(timingBody, 16);
        inspectorStack.Children.Add(timingCard);

        var inspectorScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = inspectorStack
        };
        Grid.SetColumn(inspectorScroll, 2);
        _animatedGroup.Children.Add(inspectorScroll);

        var contentHost = new Grid();
        contentHost.Children.Add(_imagesGroup);
        contentHost.Children.Add(_animatedGroup);
        Grid.SetRow(contentHost, 1);
        root.Children.Add(contentHost);

        // ==================== FOOTER BAR ====================
        var footer = new DockPanel { LastChildFill = true, Margin = new Thickness(22, 12, 22, 12) };
        var footerButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var cancel = StudioButton("Cancelar", "CancelLogoSettings", () => DialogResult = false);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = StudioButton("Guardar", "SaveLogoSettings", Save, primary: true);
        save.IsDefault = true;
        save.Margin = new Thickness(0);
        footerButtons.Children.Add(cancel);
        footerButtons.Children.Add(save);
        DockPanel.SetDock(footerButtons, Dock.Right);
        footer.Children.Add(footerButtons);
        _status.Margin = new Thickness(0, 0, 14, 0);
        footer.Children.Add(_status);

        var footerFrame = new Border
        {
            Background = PanelBg,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = footer
        };
        Grid.SetRow(footerFrame, 2);
        root.Children.Add(footerFrame);

        Content = root;

        _previewEntranceTimer = new VSyncFrameLoop(OnPreviewEntranceTick);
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
            var fallback = available[0];
            _options = (_options with
            {
                AnimatedStyle = fallback.Id,
                EntranceMilliseconds = fallback.DefaultEntranceMilliseconds,
                ExitMilliseconds = fallback.DefaultExitMilliseconds
            }).Normalize();
        }
    }

    private void RebuildStyleButtons()
    {
        _styleRow.Children.Clear();
        _styleRows.Clear();
        var styles = CultoPackageManager.Instance.GetLogoStyles(CatalogGroup);
        int hiddenCount = CultoPackageManager.Instance.GetHiddenLogoStyleCount(CatalogGroup);

        _stylesCountBadge.Text = $"({styles.Count})";
        _restoreHiddenStylesButton.Visibility = hiddenCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        _restoreHiddenStylesButton.Content = $"Restaurar ocultos ({hiddenCount})";

        foreach (var style in styles)
        {
            var currentStyle = style;
            var styleId = currentStyle.Id;
            var rowGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badgeLabel = currentStyle.IsWebPack ? "HTML"
                : string.IsNullOrWhiteSpace(currentStyle.SourcePackId) ? "Base"
                : "Paquete";

            var rowContent = new DockPanel { LastChildFill = true };
            var badgeBorder = new Border
            {
                Background = RaisedBg,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = badgeLabel,
                    FontSize = 10.5,
                    Foreground = Muted
                }
            };
            DockPanel.SetDock(badgeBorder, Dock.Right);
            rowContent.Children.Add(badgeBorder);
            rowContent.Children.Add(new TextBlock
            {
                Text = currentStyle.DisplayName,
                FontSize = 12.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            var selectBtn = new Button
            {
                Name = "LogoStyle_" + SanitizeControlName(styleId),
                Content = rowContent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(11, 7, 10, 7),
                MinHeight = 34,
                BorderThickness = new Thickness(1)
            };
            selectBtn.SetResourceReference(StyleProperty, "EditorButton");
            if (!string.IsNullOrWhiteSpace(currentStyle.Description)) selectBtn.ToolTip = currentStyle.Description;
            selectBtn.Click += (_, _) => SetAnimatedStyle(styleId);

            bool isStandalonePack = CultoPackageManager.Instance.IsStandaloneRemovableLogoPack(currentStyle);
            var deleteBtn = new Button
            {
                Name = "DeleteLogoStyle_" + SanitizeControlName(styleId),
                Content = new TextBlock
                {
                    Text = "\uE74D",
                    FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                },
                Width = 34,
                Height = 34,
                MinHeight = 34,
                Padding = new Thickness(0),
                Margin = new Thickness(6, 0, 0, 0),
                Background = Brush("#361E24"),
                BorderBrush = Brush("#5E2D36"),
                BorderThickness = new Thickness(1),
                Foreground = Brush("#FCA5A5"),
                IsEnabled = styles.Count > 1,
                ToolTip = styles.Count <= 1
                    ? "Debe quedar al menos un estilo visible."
                    : isStandalonePack
                        ? $"Eliminar paquete «{currentStyle.DisplayName}» de esta PC"
                        : $"Ocultar «{currentStyle.DisplayName}» de esta lista"
            };
            deleteBtn.SetResourceReference(StyleProperty, "EditorButton");
            deleteBtn.Background = Brush("#361E24");
            deleteBtn.BorderBrush = Brush("#5E2D36");
            deleteBtn.BorderThickness = new Thickness(1);
            deleteBtn.Foreground = Brush("#FCA5A5");
            AutomationProperties.SetName(deleteBtn, "Eliminar u ocultar " + currentStyle.DisplayName);
            deleteBtn.Click += (_, _) => RemoveOrHideStyle(currentStyle, _confirmPackageDeletion);

            rowGrid.Children.Add(selectBtn);
            Grid.SetColumn(deleteBtn, 1);
            rowGrid.Children.Add(deleteBtn);

            var rowFrame = new Border { Child = rowGrid };
            _styleRows.Add((styleId, rowFrame, selectBtn, deleteBtn));
            _styleRow.Children.Add(rowFrame);
        }
        UpdateStyleUi();
    }

    internal void RemoveOrHideStyle(AnimatedLogoStyleDescriptor style, bool confirmPackageDelete = true)
    {
        var currentStyles = CultoPackageManager.Instance.GetLogoStyles(CatalogGroup);
        if (currentStyles.Count <= 1)
        {
            SetInlineStatus("Debe quedar al menos un estilo disponible.", isError: false);
            return;
        }

        if (CultoPackageManager.Instance.IsStandaloneRemovableLogoPack(style) && style.SourcePackId is { } packId)
        {
            if (confirmPackageDelete)
            {
                var confirm = MessageBox.Show(this,
                    $"¿Eliminar el paquete «{style.DisplayName}» de esta PC?\nEsta acción quita el paquete instalado.",
                    "Eliminar paquete de logo", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;
            }
            CultoPackageManager.Instance.RemovePackage(packId);
            SetInlineStatus($"Paquete «{style.DisplayName}» eliminado.", isError: false);
        }
        else
        {
            CultoPackageManager.Instance.HideLogoStyle(style.Id);
            SetInlineStatus($"Estilo «{style.DisplayName}» ocultado. Puedes recuperarlo con «Restaurar ocultos».", isError: false);
        }

        EnsureStyleMatchesCatalog();
        SyncSlidersFromOptions();
        RebuildStyleButtons();
        if (_options.IsAnimated) ReplayAnimatedPreview();
    }

    private void RestoreHiddenStylesClick()
    {
        int count = CultoPackageManager.Instance.UnhideAllLogoStyles();
        RebuildStyleButtons();
        if (count > 0)
            SetInlineStatus($"Se restauraron {count} estilo(s) oculto(s).", isError: false);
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
            SetInlineStatus($"Paquete «{result.Package.Name}» importado correctamente.", isError: false);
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
            SyncSlidersFromOptions();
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

    private static TextBlock SectionHeader(string text) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = TextInk,
        Margin = new Thickness(0, 0, 0, 10)
    };

    private static TextBlock SectionTitle(string text, double topMargin = 4) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Muted,
        Margin = new Thickness(0, topMargin, 0, 6),
        TextWrapping = TextWrapping.Wrap
    };

    private (Slider Slider, TextBlock Readout) AddSlider(Panel parent, string label, string name,
        double min, double max, double value, double step, Brush accent, Func<double, string> format, Action<double> onChanged)
    {
        var header = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
        var readout = new TextBlock { Text = format(value), Foreground = accent, FontSize = 12, FontWeight = FontWeights.SemiBold };
        DockPanel.SetDock(readout, Dock.Right);
        header.Children.Add(readout);
        header.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = Muted });
        parent.Children.Add(header);

        var slider = new Slider
        {
            Name = name,
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Foreground = accent,
            Margin = new Thickness(0, 0, 0, 10)
        };
        slider.SetResourceReference(StyleProperty, "EditorSlider");
        slider.ValueChanged += (_, e) =>
        {
            readout.Text = format(e.NewValue);
            onChanged(e.NewValue);
        };
        parent.Children.Add(slider);
        return (slider, readout);
    }

    private void SyncSlidersFromOptions()
    {
        _initializing = true;
        try
        {
            _entranceSlider.Value = Math.Clamp(_options.EntranceMilliseconds, _entranceSlider.Minimum, _entranceSlider.Maximum);
            _exitSlider.Value = Math.Clamp(_options.ExitMilliseconds, _exitSlider.Minimum, _exitSlider.Maximum);
            _exitSlider.IsEnabled = _options.UseAnimatedExit;
        }
        finally
        {
            _initializing = false;
        }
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
        SyncSlidersFromOptions();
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
        bool animated = _options.IsAnimated;

        _modeImagesButton.Background = animated ? Brushes.Transparent : Primary;
        _modeImagesButton.Foreground = animated ? Muted : Brushes.White;
        _modeImagesButton.FontWeight = animated ? FontWeights.Medium : FontWeights.SemiBold;
        _modeAnimatedButton.Background = animated ? Primary : Brushes.Transparent;
        _modeAnimatedButton.Foreground = animated ? Brushes.White : Muted;
        _modeAnimatedButton.FontWeight = animated ? FontWeights.SemiBold : FontWeights.Medium;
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
            UpdateStaticPreview();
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
        var extensionEditor = isBuiltIn
            ? null
            : CultoPackageManager.Instance.CreateLogoOptionsEditor(
                _options.AnimatedStyle,
                _options,
                UpdateAnimatedOption,
                ReplayAnimatedPreview);
        if (extensionEditor is not null)
            ApplyStudioStyling(extensionEditor);
        _extensionOptionsHost.Content = extensionEditor;

        _appearanceCard.Visibility = (isBuiltIn || extensionEditor is not null) ? Visibility.Visible : Visibility.Collapsed;
        _identityCard.Visibility = (desc.SupportsChurchText || desc.SupportsCustomSymbol) ? Visibility.Visible : Visibility.Collapsed;
        _activeStyleBadge.Text = desc.DisplayName;
        bool supportsPhraseOnce = CultoPackageManager.Instance.SupportsPhraseOnce(_options.AnimatedStyle);
        _previewLogoOnlyButton.Visibility = supportsPhraseOnce ? Visibility.Visible : Visibility.Collapsed;
        _rearmPhraseButton.Visibility = (supportsPhraseOnce && _phraseAlreadyPlayed && !ResetPhraseOnceRequested) ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (id, _, btn, _) in _styleRows)
        {
            bool selected = string.Equals(id, _options.AnimatedStyle, StringComparison.OrdinalIgnoreCase);
            btn.Background = selected ? Brush("#142F4D") : InputBg;
            btn.BorderBrush = selected ? Primary : LineBorder;
            btn.BorderThickness = new Thickness(selected ? 1.5 : 1);
            btn.Foreground = selected ? Brushes.White : TextInk;
            btn.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
        foreach (var (id, btn) in _builtInThemeButtons)
        {
            bool selected = string.Equals(id, _options.AnimatedTheme, StringComparison.OrdinalIgnoreCase);
            btn.Style = selected ? primaryStyle : defaultStyle;
            btn.Background = selected ? Primary : RaisedBg;
            btn.Foreground = selected ? Brushes.White : TextInk;
            AutomationProperties.SetItemStatus(btn, selected ? "Seleccionado" : "");
        }
    }

    private static void ApplyStudioStyling(DependencyObject root, bool insideButton = false)
    {
        try
        {
            switch (root)
            {
                case Slider slider:
                    slider.SetResourceReference(FrameworkElement.StyleProperty, "EditorSlider");
                    slider.Foreground = Primary;
                    break;
                case TextBox textBox:
                    StyleTextBox(textBox);
                    break;
                case CheckBox checkBox:
                    checkBox.Foreground = TextInk;
                    break;
                case TextBlock textBlock when !insideButton:
                    textBlock.TextWrapping = TextWrapping.Wrap;
                    break;
            }
            bool childInButton = insideButton || root is Button;
            if (root is Panel panel)
            {
                foreach (UIElement child in panel.Children)
                    ApplyStudioStyling(child, childInButton);
            }
            else if (root is ContentControl { Content: DependencyObject content })
            {
                ApplyStudioStyling(content, childInButton);
            }
            else if (root is Border { Child: DependencyObject child })
            {
                ApplyStudioStyling(child, childInButton);
            }
        }
        catch { }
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

    private void ReplayAnimatedPreview() => ReplayAnimatedPreviewCore(skipPhrase: false);

    private void ReplayAnimatedLogoOnlyPreview() => ReplayAnimatedPreviewCore(skipPhrase: true);

    private void ReplayAnimatedPreviewCore(bool skipPhrase)
    {
        _previewEntranceTimer.Stop();
        _previewPlayingExit = false;
        _previewSkipPhrase = skipPhrase;
        _previewSampleScene.Opacity = 1;
        _previewSampleScene.RenderTransform = Transform.Identity;
        _previewSampleScene.RenderTransformOrigin = new Point(0.5, 0.5);
        _animatedPreview.SetAudioState(muted: true, volume: 0);
        _animatedPreview.StartEntrance(_options with { PhraseMorphSkipPhrase = skipPhrase }, externalProgressSync: true);
        if (_animatedPreview.IsReady)
        {
            _animatedPreview.Opacity = 1;
            _animatedPreview.BeginEntrancePlayback();
        }
        else
        {
            _animatedPreview.Opacity = 0;
        }
        _previewEntranceClock.Restart();
        _previewEntranceTimer.Start();
    }

    private void ShowSettledPreview()
    {
        _previewEntranceTimer.Stop();
        _previewPlayingExit = false;
        _previewSampleScene.Opacity = 0;
        _previewSampleScene.RenderTransform = Transform.Identity;
        _animatedPreview.Opacity = 1;
        _animatedPreview.SetAudioState(muted: true, volume: 0);
        _animatedPreview.ShowSettled(_options);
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

    private void OnPreviewEntranceTick()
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

        if (!_animatedPreview.IsReady)
        {
            _animatedPreview.Opacity = 0;
            _previewEntranceClock.Restart();
            return;
        }
        if (_animatedPreview.Opacity < 0.5)
        {
            _animatedPreview.Opacity = 1;
            _previewEntranceClock.Restart();
            _animatedPreview.BeginEntrancePlayback();
        }
        var previewOpts = _options with { PhraseMorphSkipPhrase = _previewSkipPhrase };
        double p = Math.Clamp(_previewEntranceClock.Elapsed.TotalMilliseconds / Math.Max(400.0, previewOpts.EffectiveEntranceMilliseconds), 0.0, 1.0);
        var (outOpacity, outScale) = AnimatedLogoView.ComputeOutgoingTransform(previewOpts, p);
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

    private void SetInlineStatus(string? message, bool isError)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            _status.Text = "";
            _status.Visibility = Visibility.Collapsed;
            return;
        }
        _status.Text = message;
        _status.Foreground = isError ? Brush("#FCA5A5") : Muted;
        _status.Visibility = Visibility.Visible;
    }

    private static void StyleTextBox(TextBox box)
    {
        box.Background = InputBg;
        box.Foreground = TextInk;
        box.BorderBrush = LineBorder;
        box.BorderThickness = new Thickness(1);
    }

    private static Border StudioCard(UIElement child, double padding = 16) => new()
    {
        Child = child,
        Background = PanelBg,
        BorderBrush = LineBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(padding)
    };

    private static Button StudioButton(string text, string name, Action click, bool primary = false)
    {
        var button = new Button
        {
            Name = name,
            Content = text,
            Margin = new Thickness(0, 0, 8, 6),
            Padding = new Thickness(13, 6, 13, 6)
        };
        button.SetResourceReference(StyleProperty, "EditorButton");
        if (primary)
        {
            button.Background = Primary;
            button.Foreground = Brushes.White;
            button.FontWeight = FontWeights.SemiBold;
        }
        button.Click += (_, _) => click();
        return button;
    }

    private StackPanel Field(string label, Control input)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        panel.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 5) });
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
        _empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        UpdateStaticPreview();
    }

    private void UpdateStaticPreview()
    {
        var path = SelectedPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _staticPreviewImage.Source = null;
            _staticPreviewEmpty.Visibility = Visibility.Visible;
            return;
        }
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 640;
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();
            _staticPreviewImage.Source = bmp;
            _staticPreviewEmpty.Visibility = Visibility.Collapsed;
        }
        catch
        {
            _staticPreviewImage.Source = null;
            _staticPreviewEmpty.Visibility = Visibility.Visible;
        }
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
        SetInlineStatus(null, isError: false);
        if (!_options.IsAnimated)
        {
            var intervalText = _interval.Text.Trim();
            if ((!double.TryParse(intervalText, NumberStyles.Float, CultureInfo.CurrentCulture, out var interval)
                    && !double.TryParse(intervalText, NumberStyles.Float, CultureInfo.InvariantCulture, out interval))
                || !double.IsFinite(interval) || interval < 1 || interval > 3600)
            {
                SetInlineStatus("Indica un tiempo entre 1 y 3600 segundos.", isError: true);
                _interval.Focus();
                return;
            }
            var transitionText = _transition.Text.Trim();
            if ((!int.TryParse(transitionText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var transition)
                    && !int.TryParse(transitionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out transition))
                || transition < 100 || transition > 3000)
            {
                SetInlineStatus("Indica una duración de transición entre 100 y 3000 ms.", isError: true);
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
