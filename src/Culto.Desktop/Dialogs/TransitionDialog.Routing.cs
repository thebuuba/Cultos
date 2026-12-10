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
    private Button? _routingNavButton;
    private TextBlock? _routingNavSubtitle;
    private CheckBox _routingEnabledCheck = null!;
    private StackPanel _routingCardsHost = null!;
    private readonly Dictionary<TransitionRuleCategory, ComboBox> _categoryPickers = [];
    private readonly Dictionary<TransitionRuleCategory, Button> _categoryClearButtons = [];
    private readonly List<(string SceneId, TransitionRuleCategory Category, ComboBox Combo, Button ClearButton)> _sceneTilePickers = [];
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

    private void BuildRoutingTabButton(Panel tabBar)
    {
        if (_centerContext is null) return;

        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(Text("Por pantalla", 13, bold: true));
        _routingNavSubtitle = Text("", 11, Muted);
        _routingNavSubtitle.Margin = new Thickness(6, 0, 0, 0);
        _routingNavSubtitle.VerticalAlignment = VerticalAlignment.Center;
        content.Children.Add(_routingNavSubtitle);

        _routingNavButton = new Button
        {
            Name = "OpenRoutingMapTab",
            Content = content,
            Height = 34,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(8, 0, 0, 0)
        };
        _routingNavButton.SetResourceReference(StyleProperty, "EditorButton");
        AutomationProperties.SetName(_routingNavButton, "Transiciones por escena");
        _routingNavButton.Click += (_, _) => SetActiveView(showRouting: true);
        tabBar.Children.Add(_routingNavButton);
    }

    private void BuildRoutingPanel(Grid rightHost)
    {
        var panel = new StackPanel { Margin = new Thickness(24, 18, 24, 22) };
        _routingScroll = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Visibility = Visibility.Collapsed
        };
        rightHost.Children.Add(_routingScroll);

        if (_centerContext is null) return;

        // Clean 1-row master toggle + Reset button
        var masterRow = new Grid();
        masterRow.ColumnDefinitions.Add(new ColumnDefinition());
        masterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _routingEnabledCheck = new CheckBox
        {
            Name = "RoutingEnabledCheck",
            Content = "Usar una transición distinta según lo que proyectes",
            IsChecked = _routingDraft.Enabled,
            Foreground = TextInk,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _routingEnabledCheck.Checked += (_, _) => OnRoutingEnabledToggled(true);
        _routingEnabledCheck.Unchecked += (_, _) => OnRoutingEnabledToggled(false);
        masterRow.Children.Add(_routingEnabledCheck);

        var resetBtn = Button("Quitar todas", "ResetRoutingRules", ResetRoutingRules);
        resetBtn.Height = 32; resetBtn.MinHeight = 32; resetBtn.Padding = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(resetBtn, 1);
        masterRow.Children.Add(resetBtn);

        var masterCard = Card(masterRow, 14);
        masterCard.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(masterCard);

        _routingCardsHost = new StackPanel();
        panel.Children.Add(_routingCardsHost);

        // Essential rules in ONE clean, scannable card (concise 1-line labels)
        var mainStack = new StackPanel();
        AddCategoryRow(mainStack, TransitionRuleCategory.BibleEntry, "Biblia (al abrir)", "", "RouteBibleEntry");

        if (_bibleDraft is not null)
        {
            var verseRow = new Grid();
            verseRow.ColumnDefinitions.Add(new ColumnDefinition());
            verseRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            verseRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _bibleVerseCombo = MakeRoutingCombo("RouteBibleVerse", "Transición entre versículos de la Biblia");
            _bibleVerseCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _bibleDraft is null || _bibleVerseCombo.SelectedValue is not string id) return;
                _bibleDraft = (_bibleDraft with { Transition = id }).Normalize();
                RefreshRoutingSummaryAndDirty();
            };
            verseRow.Children.Add(_bibleVerseCombo);
            var styleBtn = Button("Estilo…", "OpenBibleStyleFromRouting", () =>
            {
                CommitPreset();
                RequestedOpenBibleStyle = true;
                DialogResult = true;
            });
            styleBtn.Height = 34; styleBtn.MinHeight = 34; styleBtn.Padding = new Thickness(10, 0, 10, 0);
            Grid.SetColumn(styleBtn, 2);
            verseRow.Children.Add(styleBtn);
            AddRow(mainStack, "Biblia (entre versículos)", "", verseRow);
        }

        AddCategoryRow(mainStack, TransitionRuleCategory.Video, "Videos", "", "RouteVideo");
        AddCategoryRow(mainStack, TransitionRuleCategory.Image, "Imágenes", "", "RouteImage");
        AddCategoryRow(mainStack, TransitionRuleCategory.Text, "Himnos y textos", "", "RouteText");
        AddCategoryRow(mainStack, TransitionRuleCategory.Logo, "Logo", "", "RouteLogo", extraButton: Button("Logo…", "OpenLogoSettingsFromRouting", () =>
        {
            CommitPreset();
            RequestedOpenLogoSettings = true;
            DialogResult = true;
        }));
        AddCategoryRow(mainStack, TransitionRuleCategory.Blackout, "Fondo negro", "", "RouteBlackout", isLast: true);

        var mainCard = Card(mainStack, 16);
        mainCard.Margin = new Thickness(0, 0, 0, 14);
        _routingCardsHost.Children.Add(mainCard);

        // Secondary categories & fine details inside a clean collapsible Expander
        var moreStack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        AddCategoryRow(moreStack, TransitionRuleCategory.Audio, "Audio", "Pistas de audio", "RouteAudio");
        AddCategoryRow(moreStack, TransitionRuleCategory.PowerPoint, "PowerPoint", "Presentaciones nativas", "RoutePowerPoint");
        AddCategoryRow(moreStack, TransitionRuleCategory.YouTube, "YouTube / Capturas", "YouTube y ventanas capturadas", "RouteYouTube");
        AddCategoryRow(moreStack, TransitionRuleCategory.Browser, "Navegador / HTML", "Fuentes web y animaciones HTML", "RouteBrowser");
        AddCategoryRow(moreStack, TransitionRuleCategory.CompositeScene, "Escenas por capas", "Escenas compuestas", "RouteCompositeScene", isLast: _bibleDraft is null && _logoDraft is null);

        if (_bibleDraft is not null)
        {
            _bibleRefCombo = MakeRoutingCombo("RouteBibleReference", "Transición de la referencia bíblica");
            _bibleRefCombo.SelectionChanged += (_, _) =>
            {
                if (_updatingRoutingUi || _bibleDraft is null || _bibleRefCombo.SelectedValue is not string id) return;
                _bibleDraft = (_bibleDraft with { ReferenceTransition = id == "Same" ? null : id }).Normalize();
                RefreshRoutingSummaryAndDirty();
            };
            AddRow(moreStack, "Referencia bíblica", "Cita bíblica (puede seguir al texto)", _bibleRefCombo);

            var durPanel = new Grid();
            durPanel.ColumnDefinitions.Add(new ColumnDefinition());
            durPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            _bibleDurationSlider = new Slider
            {
                Name = "RouteBibleDuration", Minimum = 100, Maximum = 2000, TickFrequency = 50, SmallChange = 50, LargeChange = 200,
                IsSnapToTickEnabled = true, Value = _bibleDraft.TransitionMilliseconds, VerticalAlignment = VerticalAlignment.Center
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
            AddRow(moreStack, "Duración entre versículos", "Velocidad de entrada del versículo", durPanel, isLast: _logoDraft is null || _logoDraft.IsAnimated);
        }

        if (_logoDraft is not null && !_logoDraft.IsAnimated)
        {
            var slidePanel = new Grid();
            slidePanel.ColumnDefinitions.Add(new ColumnDefinition());
            slidePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            _logoSlideSlider = new Slider
            {
                Name = "RouteLogoSlideDuration", Minimum = 100, Maximum = 3000, TickFrequency = 50, SmallChange = 50, LargeChange = 250,
                IsSnapToTickEnabled = true, Value = _logoDraft.TransitionMilliseconds, VerticalAlignment = VerticalAlignment.Center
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
            AddRow(moreStack, "Carrusel del Logo", "Fundido al rotar varias imágenes", slidePanel, isLast: true);
        }

        BuildCustomSceneTilesRows(moreStack);

        var moreExpander = new Expander
        {
            Name = "MoreRoutingCategories",
            Header = Text("Más escenas y detalles (PowerPoint, YouTube, Audio, Escenas)", 13, bold: true),
            Foreground = TextInk,
            IsExpanded = false,
            Content = moreStack
        };
        _routingCardsHost.Children.Add(Card(moreExpander, 14));
    }

    private void BuildCustomSceneTilesRows(Panel parent)
    {
        if (_sceneTilesDraft is null) return;
        var builtinIds = new HashSet<string>(StringComparer.Ordinal) { "logo", "logos-variados", "blackout", "image", "video", "youtube", "browser", "powerpoint" };
        var relevantTiles = _sceneTilesDraft
            .Where(s => !builtinIds.Contains(s.Id) || !string.IsNullOrWhiteSpace(s.TransitionPresetId))
            .ToArray();
        if (relevantTiles.Length == 0) return;

        for (var i = 0; i < relevantTiles.Length; i++)
        {
            var tile = relevantTiles[i];
            var category = TransitionRouting.CategoryForSceneAction(tile.Action, tile.Cue);
            var controlName = "RouteSceneTile_" + tile.Id;
            var combo = MakeRoutingCombo(controlName, "Transición para escena " + tile.AccessibleName);
            var clearBtn = MakeClearRuleButton(controlName, combo);
            combo.SelectionChanged += (_, _) =>
            {
                clearBtn.IsEnabled = !string.IsNullOrWhiteSpace(combo.SelectedValue as string);
                if (_updatingRoutingUi || _sceneTilesDraft is null) return;
                var idx = _sceneTilesDraft.FindIndex(s => s.Id == tile.Id);
                if (idx < 0) return;
                var selected = combo.SelectedValue as string;
                var presetId = TransitionBinding.TryGetPresetId(selected, out var pid) ? pid : null;
                _sceneTilesDraft[idx] = _sceneTilesDraft[idx] with { TransitionPresetId = presetId };
                RefreshRoutingSummaryAndDirty();
            };
            _sceneTilePickers.Add((tile.Id, category, combo, clearBtn));

            var host = new Grid();
            host.ColumnDefinitions.Add(new ColumnDefinition());
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            host.Children.Add(combo);
            Grid.SetColumn(clearBtn, 2);
            host.Children.Add(clearBtn);

            AddRow(parent, "Escena: " + tile.AccessibleName, $"Tipo: {TransitionRouting.CategoryLabel(category)}", host, isLast: i == relevantTiles.Length - 1);
        }
    }

    private void AddCategoryRow(Panel parent, TransitionRuleCategory category, string title, string subtitle, string name, bool isLast = false, Button? extraButton = null)
    {
        var combo = MakeRoutingCombo(name, "Transición para " + title);
        var clearBtn = MakeClearRuleButton(name, combo);
        combo.SelectionChanged += (_, _) =>
        {
            clearBtn.IsEnabled = !string.IsNullOrWhiteSpace(combo.SelectedValue as string);
            if (_updatingRoutingUi) return;
            var tag = combo.SelectedValue as string;
            _routingDraft = _routingDraft.WithBinding(category, string.IsNullOrWhiteSpace(tag) ? null : tag);
            RefreshRoutingSummaryAndDirty();
        };
        _categoryPickers[category] = combo;
        _categoryClearButtons[category] = clearBtn;

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(combo);
        Grid.SetColumn(clearBtn, 2);
        g.Children.Add(clearBtn);
        if (extraButton is not null)
        {
            extraButton.Height = 34; extraButton.MinHeight = 34; extraButton.Padding = new Thickness(10, 0, 10, 0);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(extraButton, 4);
            g.Children.Add(extraButton);
        }
        AddRow(parent, title, subtitle, g, isLast);
    }

    private static Button MakeClearRuleButton(string ruleControlName, ComboBox targetCombo)
    {
        var btn = Button("✕", "Clear" + SanitizeWpfName(ruleControlName), () => targetCombo.SelectedValue = "");
        btn.Width = 32;
        btn.Height = 34;
        btn.MinHeight = 34;
        btn.Padding = new Thickness(0);
        btn.FontSize = 12;
        btn.ToolTip = "Quitar regla y usar transición general";
        AutomationProperties.SetName(btn, "Quitar regla de transición");
        return btn;
    }

    private static string SanitizeWpfName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "_control";
        var chars = new char[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            chars[i] = (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_') ? c : '_';
        }
        var clean = new string(chars);
        return char.IsDigit(clean[0]) ? "_" + clean : clean;
    }

    private static ComboBox MakeRoutingCombo(string name, string accessibleName)
    {
        var combo = new ComboBox
        {
            Name = SanitizeWpfName(name), SelectedValuePath = "Tag", MinHeight = 34, Height = 34, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(combo, accessibleName);
        return combo;
    }

    private static void AddRow(Panel parent, string title, string subtitle, UIElement control, bool isLast = false)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, isLast ? 2 : 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star), MinWidth = 240 });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Text(title, 13, bold: true));
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            var sub = Text(subtitle, 11, Muted);
            sub.Margin = new Thickness(0, 1, 0, 0);
            left.Children.Add(sub);
        }
        row.Children.Add(left);

        Grid.SetColumn(control, 2);
        row.Children.Add(control);
        parent.Children.Add(row);

        if (!isLast)
            parent.Children.Add(new Border { Background = LineBorder, Height = 1, Opacity = 0.4, Margin = new Thickness(0, 0, 0, 4) });
    }

    private void PopulateBindingChoices(ComboBox combo, string inheritText, bool includeQuickKinds, string? selectedTag)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem { Content = inheritText == "Usar principal" ? "Igual que la general" : inheritText, Tag = "" });

        if (includeQuickKinds)
        {
            foreach (var info in TransitionCatalog.Effects)
                combo.Items.Add(new ComboBoxItem { Content = info.Name, Tag = TransitionBinding.ForKind(info.Kind) });
        }

        var presets = CurrentEffectivePresets();
        if (presets.Count > 0)
        {
            combo.Items.Add(new ComboBoxItem { Content = "── Guardados ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
            foreach (var preset in presets)
            {
                var secs = (preset.Options.DurationMilliseconds / 1000d).ToString("0.00", CultureInfo.InvariantCulture);
                var label = preset.Options.Kind == "Cut"
                    ? $"{preset.Name} (Corte)"
                    : $"{preset.Name} ({TransitionCatalog.ShortName(preset.Options.Kind)} · {secs} s)";
                combo.Items.Add(new ComboBoxItem { Content = label, Tag = TransitionBinding.ForPreset(preset.Id) });
            }
        }

        var normalizedTag = selectedTag ?? "";
        var match = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag as string == normalizedTag);
        combo.SelectedValue = match is not null ? normalizedTag : "";
    }

    private void PopulateBibleVerseCombos()
    {
        if (_bibleDraft is null || _bibleVerseCombo is null) return;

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
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Usar principal", Tag = "System" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Corte", Tag = "Cut" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "Fundido", Tag = "Dissolve" });
        _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = "── Efectos de texto ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
        foreach (var id in quickIds)
            if (BibleTextTransitionCatalog.TryGet(id, out var preset))
                _bibleVerseCombo.Items.Add(new ComboBoxItem { Content = (favorites.Contains(id) ? "★ " : "") + preset.Name, Tag = preset.Id });
        _bibleVerseCombo.SelectedValue = _bibleDraft.Transition;

        if (_bibleRefCombo is not null)
        {
            _bibleRefCombo.Items.Clear();
            _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Igual que el texto", Tag = "Same" });
            _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Corte", Tag = "Cut" });
            _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "Fundido", Tag = "Dissolve" });
            _bibleRefCombo.Items.Add(new ComboBoxItem { Content = "── Efectos de texto ──", IsEnabled = false, Foreground = Muted, FontSize = 11 });
            foreach (var id in quickIds)
                if (BibleTextTransitionCatalog.TryGet(id, out var preset))
                    _bibleRefCombo.Items.Add(new ComboBoxItem { Content = (favorites.Contains(id) ? "★ " : "") + preset.Name, Tag = preset.Id });
            _bibleRefCombo.SelectedValue = _bibleDraft.ReferenceTransition ?? "Same";
        }
    }

    private List<TransitionPreset> CurrentEffectivePresets()
    {
        var currentName = _presetName is null || string.IsNullOrWhiteSpace(_presetName.Text) ? null : _presetName.Text.Trim();
        return _presets.Select(p => p.Id == _selectedPresetId
            ? p with { Name = currentName ?? p.Name, Options = Options }
            : p).ToList();
    }

    private void RefreshRoutingUi()
    {
        if (_centerContext is null || _routingNavButton is null) return;
        _updatingRoutingUi = true;
        try
        {
            var effectivePresets = CurrentEffectivePresets();
            _routingDraft = _routingDraft.Normalize(effectivePresets);

            if (_routingEnabledCheck is not null)
                _routingEnabledCheck.IsChecked = _routingDraft.Enabled;
            if (_routingCardsHost is not null)
            {
                _routingCardsHost.IsEnabled = _routingDraft.Enabled;
                _routingCardsHost.Opacity = _routingDraft.Enabled ? 1.0 : 0.5;
            }

            foreach (var (category, combo) in _categoryPickers)
            {
                var binding = _routingDraft.GetBinding(category);
                PopulateBindingChoices(combo, "Usar principal", includeQuickKinds: true, binding);
                if (_categoryClearButtons.TryGetValue(category, out var clearBtn))
                    clearBtn.IsEnabled = !string.IsNullOrWhiteSpace(combo.SelectedValue as string);
            }

            foreach (var (sceneId, category, combo, clearBtn) in _sceneTilePickers)
            {
                var tile = _sceneTilesDraft?.FirstOrDefault(s => s.Id == sceneId);
                var tag = string.IsNullOrWhiteSpace(tile?.TransitionPresetId) ? "" : TransitionBinding.ForPreset(tile!.TransitionPresetId!);
                PopulateBindingChoices(combo, $"Automático ({TransitionRouting.CategoryLabel(category)})", includeQuickKinds: false, tag);
                clearBtn.IsEnabled = !string.IsNullOrWhiteSpace(combo.SelectedValue as string);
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
        if (_editorTabButton is not null)
        {
            _editorTabButton.Background = !_showingRoutingView ? Primary : RaisedBg;
            _editorTabButton.BorderBrush = !_showingRoutingView ? Primary : LineBorder;
            _editorTabButton.Foreground = !_showingRoutingView ? Brushes.White : TextInk;
        }
        if (_routingNavButton is null || _routingNavSubtitle is null) return;
        var count = CountActiveRoutingRules();
        _routingNavSubtitle.Text = !_routingDraft.Enabled ? "(inactivo)" : count == 0 ? "" : $"({count})";
        _routingNavSubtitle.Foreground = _showingRoutingView ? Brushes.White : Muted;
        _routingNavButton.Background = _showingRoutingView ? Primary : RaisedBg;
        _routingNavButton.BorderBrush = _showingRoutingView ? Primary : LineBorder;
        _routingNavButton.Foreground = _showingRoutingView ? Brushes.White : TextInk;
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

    private void OnRoutingEnabledToggled(bool enabled)
    {
        if (_updatingRoutingUi) return;
        _routingDraft = _routingDraft with { Enabled = enabled };
        RefreshRoutingUi();
        RefreshDirtyState();
    }

    private void ResetRoutingRules()
    {
        bool hasRules = CountActiveRoutingRules() > 0
            || _sceneTilesDraft?.Any(s => !string.IsNullOrWhiteSpace(s.TransitionPresetId)) == true;
        if (hasRules && !DarkMessageDialog.Confirm(this, "Quitar reglas",
                "¿Quitar todas las transiciones por escena configuradas?", "Quitar todas", destructive: true))
            return;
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
