using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed record TransitionCenterContext(
    TransitionRouting Routing,
    BibleVisualStyle BibleStyle,
    LogoPlaybackOptions LogoPlayback,
    IReadOnlyList<SceneTile> SceneTiles,
    bool StartOnRouting = false);

public sealed partial class TransitionDialog
{
    private readonly TransitionCenterContext? _centerContext;
    private TransitionRouting _routingDraft = new();
    private BibleVisualStyle? _bibleDraft;
    private LogoPlaybackOptions? _logoDraft;
    private List<SceneTile>? _sceneTilesDraft;

    private ScrollViewer _editorScroll = null!;
    private ScrollViewer _routingScroll = null!;
    private Button _routingNavButton = null!;
    private TextBlock _routingNavSubtitle = null!;
    private TextBlock _defaultSummaryText = null!;
    private CheckBox _routingEnabledCheck = null!;
    private Border _routingDisabledBanner = null!;
    private StackPanel _routingCardsHost = null!;
    private readonly Dictionary<TransitionRuleCategory, (ComboBox Combo, Button EditButton)> _categoryPickers = [];
    private readonly List<(string SceneId, TransitionRuleCategory Category, ComboBox Combo, Button EditButton)> _sceneTilePickers = [];
    private ComboBox? _bibleVerseCombo;
    private ComboBox? _bibleRefCombo;
    private Slider? _bibleDurationSlider;
    private TextBlock? _bibleDurationLabel;
    private Slider? _logoSlideSlider;
    private TextBlock? _logoSlideLabel;
    private bool _updatingRoutingUi;
    private bool _showingRoutingView;

    public TransitionRouting Routing => _routingDraft.Normalize(Presets);
    public BibleVisualStyle? UpdatedBibleStyle => _bibleDraft?.Normalize();
    public LogoPlaybackOptions? UpdatedLogoPlayback => _logoDraft?.Normalize();
    public IReadOnlyList<SceneTile>? UpdatedSceneTiles => _sceneTilesDraft?.ToArray();
    public bool RequestedOpenBibleStyle { get; private set; }
    public bool RequestedOpenLogoSettings { get; private set; }

    private void InitRoutingState(TransitionCenterContext? context)
    {
        if (context is null)
        {
            _routingDraft = new TransitionRouting();
            return;
        }
        _routingDraft = (context.Routing ?? new()).Normalize(_presets);
        _bibleDraft = (context.BibleStyle ?? new()).Normalize();
        _logoDraft = (context.LogoPlayback ?? new()).Normalize();
        _sceneTilesDraft = (context.SceneTiles ?? []).Select(s => s with { }).ToList();
        _showingRoutingView = context.StartOnRouting;
    }

    private void BuildRoutingSidebarEntry(Panel sidebar)
    {
        if (_centerContext is null) return;

        sidebar.Children.Add(Text("ORGANIZACIÓN", 10.5, Muted, bold: true));

        var content = new StackPanel { Margin = new Thickness(2, 3, 2, 3) };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Text("\uE8FD", 13, PrimaryText);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.Margin = new Thickness(0, 0, 7, 0);
        titleRow.Children.Add(icon);
        titleRow.Children.Add(Text("Mapa por escena", 13, bold: true));
        content.Children.Add(titleRow);

        _routingNavSubtitle = Text("", 11, Muted);
        _routingNavSubtitle.Margin = new Thickness(0, 3, 0, 0);
        content.Children.Add(_routingNavSubtitle);

        _routingNavButton = new Button
        {
            Name = "OpenRoutingMapTab",
            Content = content,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 8, 0, 14)
        };
        _routingNavButton.SetResourceReference(StyleProperty, "EditorButton");
        AutomationProperties.SetName(_routingNavButton, "Mapa de transiciones por escena");
        _routingNavButton.Click += (_, _) => SetActiveView(showRouting: true);
        sidebar.Children.Add(_routingNavButton);

        sidebar.Children.Add(new Border
        {
            Background = LineBorder,
            Height = 1,
            Margin = new Thickness(0, 0, 0, 14)
        });
    }

    private void BuildRoutingPanel(Grid rightHost)
    {
        var panel = new StackPanel { Margin = new Thickness(26, 22, 26, 26) };
        _routingScroll = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Visibility = Visibility.Collapsed
        };
        rightHost.Children.Add(_routingScroll);

        if (_centerContext is null) return;

        // Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleBox = new StackPanel();
        titleBox.Children.Add(Text("Mapa por escena", 26, bold: true));
        var sub = Text("Asigna una transición a cada tipo de contenido. Se aplica igual en Orden del culto, Escenas, Biblioteca, Stream Deck y T-Bar.", 12.5, Muted);
        sub.Margin = new Thickness(0, 4, 14, 0);
        titleBox.Children.Add(sub);
        header.Children.Add(titleBox);

        var resetBtn = Button("Restablecer reglas", "ResetRoutingRules", ResetRoutingRules);
        resetBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(resetBtn, 1);
        header.Children.Add(resetBtn);
        panel.Children.Add(header);

        // Master routing toggle card
        var masterRow = new DockPanel();
        _routingEnabledCheck = new CheckBox
        {
            Name = "RoutingEnabledCheck",
            Content = "Usar transiciones automáticas por escena (recomendado)",
            IsChecked = _routingDraft.Enabled,
            Foreground = TextInk,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _routingEnabledCheck.Checked += (_, _) => OnRoutingEnabledToggled(true);
        _routingEnabledCheck.Unchecked += (_, _) => OnRoutingEnabledToggled(false);
        masterRow.Children.Add(_routingEnabledCheck);
        var masterCard = Card(masterRow, 14);
        masterCard.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(masterCard);

        _routingDisabledBanner = Card(
            Text("Modo global activo: todas las pantallas usarán la transición predeterminada del sistema hasta que vuelvas a activar las reglas por escena.", 12.5, Brush("#F3C779")),
            12);
        _routingDisabledBanner.Background = Brush("#2D2518");
        _routingDisabledBanner.BorderBrush = Brush("#7A5C28");
        _routingDisabledBanner.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(_routingDisabledBanner);

        // Card 1: System default summary
        var defaultGrid = new Grid();
        defaultGrid.ColumnDefinitions.Add(new ColumnDefinition());
        defaultGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var defaultInfo = new StackPanel();
        defaultInfo.Children.Add(Text("Predeterminada del sistema", 15.5, bold: true));
        _defaultSummaryText = Text("", 12.5, Muted);
        _defaultSummaryText.Margin = new Thickness(0, 3, 0, 0);
        defaultInfo.Children.Add(_defaultSummaryText);
        defaultGrid.Children.Add(defaultInfo);
        var editDefaultBtn = Button("Editar efectos y tiempos →", "EditDefaultFromRouting", () => JumpToEditorPreset(null));
        editDefaultBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(editDefaultBtn, 1);
        defaultGrid.Children.Add(editDefaultBtn);
        var defaultCard = Card(defaultGrid, 16);
        defaultCard.Margin = new Thickness(0, 0, 0, 14);
        panel.Children.Add(defaultCard);

        _routingCardsHost = new StackPanel();
        panel.Children.Add(_routingCardsHost);

        // Card 2: Bible (separated clearly into Entry vs Verse-to-Verse!)
        BuildBibleRoutingCard(_routingCardsHost);

        // Card 3: Logo & Blackout
        BuildLogoAndBlackoutCard(_routingCardsHost);

        // Card 4: Media & Content
        var mediaStack = new StackPanel();
        mediaStack.Children.Add(Text("Medios y contenido", 15.5, bold: true));
        mediaStack.Children.Add(MakeSectionHint("Aplica desde el Orden del culto, Biblioteca, Listas de videos o botones de escena."));
        AddCategoryRow(mediaStack, TransitionRuleCategory.Video, "Videos", "Videos locales y listas de reproducción", "RouteVideo");
        AddCategoryRow(mediaStack, TransitionRuleCategory.Image, "Imágenes", "Imágenes, anuncios y diapositivas fijas", "RouteImage");
        AddCategoryRow(mediaStack, TransitionRuleCategory.Audio, "Audio", "Pistas de audio (respeta fundidos de entrada y salida)", "RouteAudio");
        AddCategoryRow(mediaStack, TransitionRuleCategory.Text, "Textos y himnos", "Letras, textos, reloj y título del programa", "RouteText", isLast: true);
        var mediaCard = Card(mediaStack, 16);
        mediaCard.Margin = new Thickness(0, 0, 0, 14);
        _routingCardsHost.Children.Add(mediaCard);

        // Card 5: External sources & composite scenes
        var extStack = new StackPanel();
        extStack.Children.Add(Text("Fuentes externas y escenas", 15.5, bold: true));
        extStack.Children.Add(MakeSectionHint("Fuentes en vivo y escenas compuestas por capas."));
        AddCategoryRow(extStack, TransitionRuleCategory.PowerPoint, "PowerPoint", "Presentaciones nativas de PowerPoint", "RoutePowerPoint");
        AddCategoryRow(extStack, TransitionRuleCategory.YouTube, "YouTube / Capturas", "YouTube y ventanas capturadas", "RouteYouTube");
        AddCategoryRow(extStack, TransitionRuleCategory.Browser, "Navegador / HTML", "Fuentes web y animaciones HTML", "RouteBrowser");
        AddCategoryRow(extStack, TransitionRuleCategory.CompositeScene, "Escenas por capas", "Escenas compuestas cuando no tienen preset propio", "RouteCompositeScene", isLast: true);
        var extCard = Card(extStack, 16);
        extCard.Margin = new Thickness(0, 0, 0, 14);
        _routingCardsHost.Children.Add(extCard);

        // Card 6: Custom SceneTile overrides (if any custom scenes exist or have preset overrides)
        BuildCustomSceneTilesCard(_routingCardsHost);

        // Priority legend
        var legend = Text("Orden de prioridad: 1) Escena personalizada  →  2) Elemento puntual del Orden  →  3) Regla por tipo  →  4) Predeterminada del sistema.", 11.5, Muted);
        legend.Margin = new Thickness(4, 2, 4, 8);
        panel.Children.Add(legend);
    }

    private void BuildBibleRoutingCard(Panel parent)
    {
        var stack = new StackPanel();
        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition());
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleBox = new StackPanel();
        titleBox.Children.Add(Text("Biblia", 15.5, bold: true));
        titleBox.Children.Add(MakeSectionHint("Separa cómo entras a la Biblia desde otra pantalla y cómo cambian los versículos entre sí."));
        topRow.Children.Add(titleBox);

        var styleBtn = Button("Estilo y 291 efectos…", "OpenBibleStyleFromRouting", () =>
        {
            CommitPreset();
            RequestedOpenBibleStyle = true;
            DialogResult = true;
        });
        styleBtn.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(styleBtn, 1);
        topRow.Children.Add(styleBtn);
        stack.Children.Add(topRow);

        // 1. Entering Bible from another scene
        AddCategoryRow(stack, TransitionRuleCategory.BibleEntry, "Al entrar a la Biblia", "Al pasar desde Logo, Video, Imagen o Negro hacia la Biblia", "RouteBibleEntry");

        // 2. Changing between verses
        if (_bibleDraft is not null)
        {
            if (_bibleDraft.OpenBibleMode)
            {
                var badge = Card(Text("Modo Biblia abierta activo · El cambio entre versículos usa el paso de página de Biblia abierta.", 12, JadeText), 10);
                badge.Background = Brush("#162B24");
                badge.BorderBrush = Brush("#265947");
                badge.Margin = new Thickness(0, 8, 0, 4);
                stack.Children.Add(badge);
            }

            _bibleVerseCombo = MakeRoutingCombo("RouteBibleVerse", "Transición entre versículos de la Biblia");
            _bibleVerseCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _bibleDraft is null || _bibleVerseCombo.SelectedValue is not string id) return;
                _bibleDraft = (_bibleDraft with { Transition = id }).Normalize();
                RefreshRoutingSummaryAndDirty();
            };
            AddCustomControlRow(stack, "Entre versículos (texto)", "Al pasar de un versículo al siguiente dentro de la Biblia", _bibleVerseCombo);

            _bibleRefCombo = MakeRoutingCombo("RouteBibleReference", "Transición de la referencia bíblica");
            _bibleRefCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _bibleDraft is null || _bibleRefCombo.SelectedValue is not string id) return;
                _bibleDraft = (_bibleDraft with { ReferenceTransition = id == "Same" ? null : id }).Normalize();
                RefreshRoutingSummaryAndDirty();
            };
            AddCustomControlRow(stack, "Referencia bíblica", "Cita bíblica (puede seguir al texto o usar su propio efecto)", _bibleRefCombo);

            var durPanel = new Grid();
            durPanel.ColumnDefinitions.Add(new ColumnDefinition());
            durPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            _bibleDurationSlider = new Slider
            {
                Name = "RouteBibleDuration",
                Minimum = 100,
                Maximum = 2000,
                TickFrequency = 50,
                SmallChange = 50,
                LargeChange = 200,
                IsSnapToTickEnabled = true,
                Value = _bibleDraft.TransitionMilliseconds,
                VerticalAlignment = VerticalAlignment.Center
            };
            _bibleDurationSlider.SetResourceReference(StyleProperty, "EditorSlider");
            AutomationProperties.SetName(_bibleDurationSlider, "Duración de transición entre versículos");
            _bibleDurationLabel = Text($"{_bibleDraft.TransitionMilliseconds} ms", 12, Muted);
            _bibleDurationLabel.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_bibleDurationLabel, 1);
            _bibleDurationSlider.ValueChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _bibleDraft is null) return;
                var ms = (int)Math.Round(_bibleDurationSlider.Value);
                _bibleDraft = (_bibleDraft with { TransitionMilliseconds = ms }).Normalize();
                _bibleDurationLabel.Text = $"{ms} ms";
                RefreshRoutingSummaryAndDirty();
            };
            durPanel.Children.Add(_bibleDurationSlider);
            durPanel.Children.Add(_bibleDurationLabel);
            AddCustomControlRow(stack, "Duración entre versículos", "Velocidad de entrada del versículo y referencia", durPanel, isLast: true);
        }

        var card = Card(stack, 16);
        card.Margin = new Thickness(0, 0, 0, 14);
        parent.Children.Add(card);
    }

    private void BuildLogoAndBlackoutCard(Panel parent)
    {
        var stack = new StackPanel();
        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition());
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleBox = new StackPanel();
        titleBox.Children.Add(Text("Logo y Fondo negro", 15.5, bold: true));
        titleBox.Children.Add(MakeSectionHint("Controla la entrada al Logo, su carrusel de imágenes y el paso a negro."));
        topRow.Children.Add(titleBox);

        var logoBtn = Button("Configurar Logo…", "OpenLogoSettingsFromRouting", () =>
        {
            CommitPreset();
            RequestedOpenLogoSettings = true;
            DialogResult = true;
        });
        logoBtn.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(logoBtn, 1);
        topRow.Children.Add(logoBtn);
        stack.Children.Add(topRow);

        AddCategoryRow(stack, TransitionRuleCategory.Logo, "Al mostrar Logo", "Cuando activas el Logo desde Escenas, teclado o Stream Deck", "RouteLogo");

        if (_logoDraft is not null)
        {
            if (_logoDraft.IsAnimated)
            {
                var secs = (_logoDraft.EntranceMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
                var exitSecs = (_logoDraft.ExitMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
                var exitDesc = _logoDraft.UseAnimatedExit ? $" · Salida {exitSecs} s" : " · Salida normal";
                var note = Card(Text($"Modo Logo animado activo ({(_logoDraft.IsStopMotion ? "Stop Motion" : "Luz Radiante")} · Entrada {secs} s{exitDesc}).", 12, Brush("#D8CCFF")), 10);
                note.Background = Brush("#241E38");
                note.BorderBrush = Brush("#52427A");
                note.Margin = new Thickness(0, 6, 0, 10);
                stack.Children.Add(note);
            }
            else
            {
                var slidePanel = new Grid();
                slidePanel.ColumnDefinitions.Add(new ColumnDefinition());
                slidePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
                _logoSlideSlider = new Slider
                {
                    Name = "RouteLogoSlideDuration",
                    Minimum = 100,
                    Maximum = 3000,
                    TickFrequency = 50,
                    SmallChange = 50,
                    LargeChange = 250,
                    IsSnapToTickEnabled = true,
                    Value = _logoDraft.TransitionMilliseconds,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _logoSlideSlider.SetResourceReference(StyleProperty, "EditorSlider");
                AutomationProperties.SetName(_logoSlideSlider, "Duración del fundido entre imágenes del logo");
                _logoSlideLabel = Text($"{_logoDraft.TransitionMilliseconds} ms", 12, Muted);
                _logoSlideLabel.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(_logoSlideLabel, 1);
                _logoSlideSlider.ValueChanged += (_, _) =>
                {
                    if (_updatingRoutingUi || _logoDraft is null) return;
                    var ms = (int)Math.Round(_logoSlideSlider.Value);
                    _logoDraft = (_logoDraft with { TransitionMilliseconds = ms }).Normalize();
                    _logoSlideLabel.Text = $"{ms} ms";
                    RefreshRoutingSummaryAndDirty();
                };
                slidePanel.Children.Add(_logoSlideSlider);
                slidePanel.Children.Add(_logoSlideLabel);
                AddCustomControlRow(stack, "Carrusel de imágenes del Logo", "Duración del fundido automático al rotar varias imágenes de logo", slidePanel);
            }
        }

        AddCategoryRow(stack, TransitionRuleCategory.Blackout, "Fondo negro", "Al activar pantalla negra o restaurar el contenido", "RouteBlackout", isLast: true);

        var card = Card(stack, 16);
        card.Margin = new Thickness(0, 0, 0, 14);
        parent.Children.Add(card);
    }

    private void BuildCustomSceneTilesCard(Panel parent)
    {
        if (_sceneTilesDraft is null) return;
        var builtinIds = new HashSet<string>(StringComparer.Ordinal) { "logo", "blackout", "image", "video", "youtube", "browser", "powerpoint" };
        var relevantTiles = _sceneTilesDraft
            .Where(s => !builtinIds.Contains(s.Id) || !string.IsNullOrWhiteSpace(s.TransitionPresetId))
            .ToArray();
        if (relevantTiles.Length == 0) return;

        var stack = new StackPanel();
        stack.Children.Add(Text("Botones de escena con ajuste propio", 15.5, bold: true));
        stack.Children.Add(MakeSectionHint("Si un botón elige un preset aquí, tiene prioridad sobre la regla general de su tipo."));

        for (var i = 0; i < relevantTiles.Length; i++)
        {
            var tile = relevantTiles[i];
            var category = TransitionRouting.CategoryForSceneAction(tile.Action, tile.Cue);
            var combo = MakeRoutingCombo("RouteSceneTile_" + tile.Id, "Transición para escena " + tile.AccessibleName);
            var editBtn = MakeEditPresetMiniButton(() =>
            {
                if (combo.SelectedValue is string val && TransitionBinding.TryGetPresetId(val, out var pid))
                    JumpToEditorPreset(pid);
            });
            combo.SelectionChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _sceneTilesDraft is null) return;
                var idx = _sceneTilesDraft.FindIndex(s => s.Id == tile.Id);
                if (idx < 0) return;
                var selected = combo.SelectedValue as string;
                var presetId = TransitionBinding.TryGetPresetId(selected, out var pid) ? pid : null;
                _sceneTilesDraft[idx] = _sceneTilesDraft[idx] with { TransitionPresetId = presetId };
                editBtn.IsEnabled = presetId is not null;
                RefreshRoutingSummaryAndDirty();
            };
            _sceneTilePickers.Add((tile.Id, category, combo, editBtn));

            var controlGrid = new Grid();
            controlGrid.ColumnDefinitions.Add(new ColumnDefinition());
            controlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            controlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controlGrid.Children.Add(combo);
            Grid.SetColumn(editBtn, 2);
            controlGrid.Children.Add(editBtn);

            var labelRow = new StackPanel { Orientation = Orientation.Horizontal };
            labelRow.Children.Add(new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = SceneTileVisual.Background(tile.Color),
                Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
            });
            labelRow.Children.Add(Text(tile.AccessibleName, 13.5, bold: true));

            AddCustomControlRow(stack, labelRow, $"Tipo: {TransitionRouting.CategoryLabel(category)}", controlGrid, isLast: i == relevantTiles.Length - 1);
        }

        var card = Card(stack, 16);
        card.Margin = new Thickness(0, 0, 0, 14);
        parent.Children.Add(card);
    }

    private void AddCategoryRow(Panel parent, TransitionRuleCategory category, string title, string subtitle, string name, bool isLast = false)
    {
        var combo = MakeRoutingCombo(name, "Transición para " + title);
        var editBtn = MakeEditPresetMiniButton(() =>
        {
            if (combo.SelectedValue is string val && TransitionBinding.TryGetPresetId(val, out var pid))
                JumpToEditorPreset(pid);
            else
                JumpToEditorPreset(null);
        });
        combo.SelectionChanged += (_, _) =>
        {
            if (_updatingRoutingUi) return;
            var tag = combo.SelectedValue as string;
            _routingDraft = _routingDraft.WithBinding(category, string.IsNullOrWhiteSpace(tag) ? null : tag);
            editBtn.ToolTip = TransitionBinding.TryGetPresetId(tag, out _) ? "Editar este preset" : "Editar transición predeterminada";
            RefreshRoutingSummaryAndDirty();
        };
        _categoryPickers[category] = (combo, editBtn);

        var controlGrid = new Grid();
        controlGrid.ColumnDefinitions.Add(new ColumnDefinition());
        controlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        controlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controlGrid.Children.Add(combo);
        Grid.SetColumn(editBtn, 2);
        controlGrid.Children.Add(editBtn);

        AddCustomControlRow(parent, title, subtitle, controlGrid, isLast);
    }

    private static TextBlock MakeSectionHint(string text)
    {
        var tb = Text(text, 12, Muted);
        tb.Margin = new Thickness(0, 3, 0, 12);
        return tb;
    }

    private static ComboBox MakeRoutingCombo(string name, string accessibleName)
    {
        var combo = new ComboBox
        {
            Name = name,
            SelectedValuePath = "Tag",
            MinHeight = 36,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(combo, accessibleName);
        return combo;
    }

    private static Button MakeEditPresetMiniButton(Action onClick)
    {
        var btn = new Button
        {
            Content = "\uE70F",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 13,
            Width = 36,
            Height = 36,
            MinHeight = 36,
            Padding = new Thickness(0),
            ToolTip = "Editar esta transición"
        };
        btn.SetResourceReference(StyleProperty, "EditorButton");
        AutomationProperties.SetName(btn, "Editar transición");
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static void AddCustomControlRow(Panel parent, string title, string subtitle, UIElement control, bool isLast = false)
        => AddCustomControlRow(parent, Text(title, 13.5, bold: true), subtitle, control, isLast);

    private static void AddCustomControlRow(Panel parent, UIElement titleElement, string subtitle, UIElement control, bool isLast = false)
    {
        var row = new Grid { Margin = new Thickness(0, 6, 0, isLast ? 2 : 10) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 250 });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(titleElement);
        var sub = Text(subtitle, 11.5, Muted);
        sub.Margin = new Thickness(0, 2, 0, 0);
        left.Children.Add(sub);
        row.Children.Add(left);

        Grid.SetColumn(control, 2);
        row.Children.Add(control);
        parent.Children.Add(row);

        if (!isLast)
            parent.Children.Add(new Border { Background = LineBorder, Height = 1, Opacity = 0.45, Margin = new Thickness(0, 0, 0, 4) });
    }

    private void PopulateBindingChoices(ComboBox combo, string inheritText, bool includeQuickKinds, string? selectedTag)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Content = inheritText, Tag = "" });

        var presets = CurrentEffectivePresets();
        if (presets.Count > 0)
        {
            combo.Items.Add(new ComboBoxItem { Content = "── Tus presets ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
            foreach (var preset in presets)
            {
                var secs = (preset.Options.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
                var label = preset.Options.Kind == "Cut"
                    ? $"{preset.Name} (Corte)"
                    : $"{preset.Name} ({TransitionCatalog.ShortName(preset.Options.Kind)} · {secs} s)";
                combo.Items.Add(new ComboBoxItem { Content = label, Tag = TransitionBinding.ForPreset(preset.Id) });
            }
        }

        if (includeQuickKinds)
        {
            combo.Items.Add(new ComboBoxItem { Content = "── Efectos rápidos ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
            foreach (var info in TransitionCatalog.Effects)
                combo.Items.Add(new ComboBoxItem { Content = info.Name, Tag = TransitionBinding.ForKind(info.Kind) });
        }

        var normalizedTag = selectedTag ?? "";
        var match = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag as string == normalizedTag);
        combo.SelectedValue = match is not null ? normalizedTag : "";
    }

    private void PopulateBibleVerseCombos()
    {
        if (_bibleDraft is null || _bibleVerseCombo is null || _bibleRefCombo is null) return;

        var favorites = _bibleDraft.FavoriteTransitions
            .Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Where(id => BibleTextTransitionCatalog.TryGet(id, out _))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var quickIds = new List<string> { "TextRise", "TextLines", "TextFocus" };
        foreach (var fav in favorites)
            if (!quickIds.Contains(fav)) quickIds.Add(fav);
        if (BibleTextTransitionCatalog.TryGet(_bibleDraft.Transition, out _) && !quickIds.Contains(_bibleDraft.Transition))
            quickIds.Add(_bibleDraft.Transition);
        if (_bibleDraft.ReferenceTransition is { } refId && BibleTextTransitionCatalog.TryGet(refId, out _) && !quickIds.Contains(refId))
            quickIds.Add(refId);

        _bibleVerseCombo.Items.Clear();
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Del sistema", Tag = "System" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Corte", Tag = "Cut" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Disolver", Tag = "Dissolve" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "── Efectos de texto ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
        foreach (var id in quickIds)
        {
            if (BibleTextTransitionCatalog.TryGet(id, out var preset))
            {
                var star = favorites.Contains(id) ? "★ " : "";
                _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = star + preset.Name, Tag = preset.Id });
            }
        }
        _bibleVerseCombo.SelectedValue = _bibleDraft.Transition;

        _bibleRefCombo.Items.Clear();
        _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Usar la misma del texto", Tag = "Same" });
        _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Corte", Tag = "Cut" });
        _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Disolver", Tag = "Dissolve" });
        _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "── Efectos de texto ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
        foreach (var id in quickIds)
        {
            if (BibleTextTransitionCatalog.TryGet(id, out var preset))
            {
                var star = favorites.Contains(id) ? "★ " : "";
                _bibleRefCombo.Items.Add(new ComboBoxItem { Content = star + preset.Name, Tag = preset.Id });
            }
        }
        _bibleRefCombo.SelectedValue = _bibleDraft.ReferenceTransition ?? "Same";
    }

    private List<TransitionPreset> CurrentEffectivePresets()
    {
        var currentName = _presetName is null || string.IsNullOrWhiteSpace(_presetName.Text) ? null : _presetName.Text.Trim();
        return _presets.Select(p => p.Id == _selectedPresetId
            ? p with { Name = currentName ?? p.Name, Options = Options }
            : p).ToList();
    }

    private TransitionOptions CurrentSystemDefaultOptions() =>
        _selectedPresetId is null ? Options : _currentOptions.Normalize();

    private void RefreshRoutingUi()
    {
        if (_centerContext is null || _routingNavButton is null) return;
        _updatingRoutingUi = true;
        try
        {
            var effectivePresets = CurrentEffectivePresets();
            _routingDraft = _routingDraft.Normalize(effectivePresets);

            var sys = CurrentSystemDefaultOptions();
            var sysSecs = (sys.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
            var sysDesc = sys.Kind == "Cut" ? "Corte instantáneo" : $"{TransitionCatalog.DisplayName(sys.Kind)} · {sysSecs} s";
            var audioDesc = $"Audio salir {(sys.AudioFadeOutMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture)} s / entrar {(sys.AudioFadeInMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture)} s";
            if (_defaultSummaryText is not null)
                _defaultSummaryText.Text = $"{sysDesc}  ·  {audioDesc}";

            if (_routingEnabledCheck is not null)
                _routingEnabledCheck.IsChecked = _routingDraft.Enabled;
            if (_routingDisabledBanner is not null)
                _routingDisabledBanner.Visibility = _routingDraft.Enabled ? Visibility.Collapsed : Visibility.Visible;
            if (_routingCardsHost is not null)
            {
                _routingCardsHost.IsEnabled = _routingDraft.Enabled;
                _routingCardsHost.Opacity = _routingDraft.Enabled ? 1.0 : 0.55;
            }

            foreach (var (category, (combo, editBtn)) in _categoryPickers)
            {
                var binding = _routingDraft.GetBinding(category);
                PopulateBindingChoices(combo, "Usar predeterminada del sistema", includeQuickKinds: true, binding);
                editBtn.ToolTip = TransitionBinding.TryGetPresetId(binding, out _) ? "Editar este preset" : "Editar transición predeterminada";
            }

            foreach (var (sceneId, category, combo, editBtn) in _sceneTilePickers)
            {
                var tile = _sceneTilesDraft?.FirstOrDefault(s => s.Id == sceneId);
                var tag = string.IsNullOrWhiteSpace(tile?.TransitionPresetId) ? "" : TransitionBinding.ForPreset(tile!.TransitionPresetId!);
                var inheritLabel = $"Automático ({TransitionRouting.CategoryLabel(category)})";
                PopulateBindingChoices(combo, inheritLabel, includeQuickKinds: false, tag);
                editBtn.IsEnabled = !string.IsNullOrWhiteSpace(tile?.TransitionPresetId);
            }

            PopulateBibleVerseCombos();
            UpdateRoutingNavVisuals();
        }
        finally
        {
            _updatingRoutingUi = false;
        }
    }

    private void UpdateRoutingNavVisuals()
    {
        if (_routingNavButton is null || _routingNavSubtitle is null) return;
        var count = CountActiveRoutingRules();
        _routingNavSubtitle.Text = !_routingDraft.Enabled
            ? "Modo global (pausado)"
            : count == 0 ? "Activo · Todo usa sistema"
            : count == 1 ? "Activo · 1 regla asignada"
            : $"Activo · {count} reglas asignadas";

        _routingNavButton.Background = _showingRoutingView ? Brush("#142F4D") : RaisedBg;
        _routingNavButton.BorderBrush = _showingRoutingView ? Primary : LineBorder;
        if (_presetList is not null) _presetList.Opacity = _showingRoutingView ? 0.72 : 1.0;
    }

    private int CountActiveRoutingRules()
    {
        var count = 0;
        foreach (var category in new[]
        {
            TransitionRuleCategory.BibleEntry, TransitionRuleCategory.Video, TransitionRuleCategory.Image,
            TransitionRuleCategory.Audio, TransitionRuleCategory.Text, TransitionRuleCategory.Logo,
            TransitionRuleCategory.Blackout, TransitionRuleCategory.PowerPoint, TransitionRuleCategory.YouTube,
            TransitionRuleCategory.Browser, TransitionRuleCategory.CompositeScene
        })
            if (!string.IsNullOrWhiteSpace(_routingDraft.GetBinding(category))) count++;
        return count;
    }

    private void SetActiveView(bool showRouting)
    {
        if (_centerContext is null) showRouting = false;
        _showingRoutingView = showRouting;
        if (_routingScroll is not null)
            _routingScroll.Visibility = showRouting ? Visibility.Visible : Visibility.Collapsed;
        if (_editorScroll is not null)
            _editorScroll.Visibility = showRouting ? Visibility.Collapsed : Visibility.Visible;
        if (showRouting) RefreshRoutingUi();
        UpdateRoutingNavVisuals();
    }

    private void JumpToEditorPreset(string? presetId)
    {
        if (_presetPicker is not null)
            _presetPicker.SelectedValue = presetId ?? "";
        SetActiveView(showRouting: false);
    }

    private void OnRoutingEnabledToggled(bool enabled)
    {
        if (_updatingRoutingUi) return;
        _routingDraft = _routingDraft with { Enabled = enabled };
        RefreshRoutingUi();
        RefreshDirtyState();
    }

    private void ResetRoutingRules()
    {
        _routingDraft = new TransitionRouting { Enabled = _routingDraft.Enabled };
        if (_sceneTilesDraft is not null)
            for (var i = 0; i < _sceneTilesDraft.Count; i++)
                _sceneTilesDraft[i] = _sceneTilesDraft[i] with { TransitionPresetId = null };
        RefreshRoutingUi();
        RefreshDirtyState();
    }

    private void RefreshRoutingSummaryAndDirty()
    {
        UpdateRoutingNavVisuals();
        RefreshDirtyState();
    }
}
