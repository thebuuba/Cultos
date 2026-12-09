using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed partial class TransitionDialog : Window
{
    private readonly TransitionOptions _draft;
    private readonly string? _logoPath;
    private readonly TransitionTimeline _timeline = new() { Height = 120, Name = "TransitionTimeline" };
    private readonly TextBlock _total = Text("", 12, Muted), _dirtyLabel = Text("", 12, Muted);
    private readonly List<(string Kind, Button Button)> _effects = [];
    private TransitionEffectInspector _effectInspector = null!;
    private Border _moveCard = null!;
    private StackPanel _advancedBody = null!;
    private Button _advancedToggleButton = null!;
    private TextBlock _advancedChevron = null!;
    private bool _advancedExpanded;
    private Button _editorTabButton = null!;
    private Button _hideEffectButton = null!;
    private Button _restoreEffectsButton = null!;
    private Action _refreshEditor = () => { };
    private string _savedSignature = "";
    public TransitionOptions Options => _draft.Normalize();

    public TransitionDialog(TransitionOptions options, IEnumerable<TransitionPreset>? presets = null, string? activePresetId = null, string? logoPath = null, TransitionCenterContext? centerContext = null)
    {
        _logoPath = logoPath;
        _centerContext = centerContext;
        _draft = options.Normalize(); _currentOptions = _draft.Normalize();
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/CultoStudio;component/Dialogs/TransitionEditorTheme.xaml", UriKind.Relative) });
        Title = "Transiciones";
        Width = Math.Min(880, SystemParameters.WorkArea.Width - 40);
        Height = Math.Min(740, SystemParameters.WorkArea.Height - 40);
        MinWidth = Math.Min(760, SystemParameters.WorkArea.Width - 40);
        MinHeight = Math.Min(540, SystemParameters.WorkArea.Height - 40);
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        Background = CanvasBg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var ready = false;
        PreviewKeyDown += (_, e) =>
        {
            if (ready) return;
            e.Handled = true;
            if (e.Key == System.Windows.Input.Key.Escape) Close();
        };
        Loaded += async (_, _) =>
        {
            using var steps = BuildEditor(presets, activePresetId).GetEnumerator();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            while (IsVisible && steps.MoveNext())
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            ready = true;
        };
    }

    private IEnumerable<object?> BuildEditor(IEnumerable<TransitionPreset>? presets, string? activePresetId)
    {
        var root = new Grid { IsHitTestVisible = false };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Top header + tabs
        root.RowDefinitions.Add(new RowDefinition());                           // Body
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer
        Content = root;

        InitRoutingState(_centerContext);

        // Top clean header with 2 obvious tabs
        var topBar = new Grid { Margin = new Thickness(22, 14, 22, 12) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition());
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(Text("Transiciones", 20, bold: true));
        topBar.Children.Add(titleStack);

        var tabBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _editorTabButton = Button("General", "OpenEditorTab", () => SetActiveView(showRouting: false));
        _editorTabButton.Height = 34; _editorTabButton.Padding = new Thickness(16, 0, 16, 0);
        tabBar.Children.Add(_editorTabButton);
        BuildRoutingTabButton(tabBar);
        var packsBtn = Button("Paquetes…", "ManageTransitionPackages", OpenTransitionPackagesDialog);
        packsBtn.Height = 34; packsBtn.Padding = new Thickness(14, 0, 14, 0);
        packsBtn.Margin = new Thickness(8, 0, 0, 0);
        packsBtn.ToolTip = "Importar o eliminar paquetes de transiciones (.cultopack)";
        tabBar.Children.Add(packsBtn);
        Grid.SetColumn(tabBar, 1);
        topBar.Children.Add(tabBar);

        var topFrame = new Border { Background = PanelBg, BorderBrush = LineBorder, BorderThickness = new Thickness(0, 0, 0, 1), Child = topBar };
        root.Children.Add(topFrame);

        var bodyHost = new Grid();
        Grid.SetRow(bodyHost, 1);
        root.Children.Add(bodyHost);

        var fields = new StackPanel { Margin = new Thickness(22, 16, 22, 18) };
        _editorScroll = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        bodyHost.Children.Add(_editorScroll);
        BuildRoutingPanel(bodyHost);

        // Always-visible Saved Transitions (presets) management card at top of General tab
        BuildPresetControls(fields, presets, activePresetId);
        yield return null;

        var type = new ComboBox { Name = "TransitionKind", SelectedValuePath = "Tag", Visibility = Visibility.Collapsed };

        // Visual effect chips header + hide/restore controls
        var effectHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        var effectActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _restoreEffectsButton = Button("Restaurar ocultos", "RestoreHiddenTransitionEffects", () =>
        {
            CultoPackageManager.Instance.UnhideAllTransitionKinds();
            RefreshVisuals();
        });
        _restoreEffectsButton.Height = 28; _restoreEffectsButton.MinHeight = 28;
        _restoreEffectsButton.Padding = new Thickness(10, 0, 10, 0);
        _restoreEffectsButton.FontSize = 11.5;
        _restoreEffectsButton.Margin = new Thickness(0, 0, 6, 0);
        _restoreEffectsButton.Visibility = Visibility.Collapsed;

        _hideEffectButton = Button("Ocultar efecto", "HideTransitionEffect", () =>
        {
            if (_draft.Kind is "Cut" or "Dissolve") return;
            CultoPackageManager.Instance.HideTransitionKind(_draft.Kind);
            type.SelectedValue = "Dissolve";
        });
        _hideEffectButton.Height = 28; _hideEffectButton.MinHeight = 28;
        _hideEffectButton.Padding = new Thickness(10, 0, 10, 0);
        _hideEffectButton.FontSize = 11.5;
        effectActions.Children.Add(_restoreEffectsButton);
        effectActions.Children.Add(_hideEffectButton);
        DockPanel.SetDock(effectActions, Dock.Right);
        effectHeader.Children.Add(effectActions);
        effectHeader.Children.Add(Text("Elige el efecto", 13.5, bold: true));
        fields.Children.Add(effectHeader);

        var effectRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 14) };
        foreach (var info in TransitionCatalog.Effects)
        {
            type.Items.Add(new ComboBoxItem { Tag = info.Kind, Content = info.Name });
            var effect = Button(info.Name, "Effect" + info.Kind, () => type.SelectedValue = info.Kind);
            effect.Height = 34; effect.MinWidth = 86; effect.Padding = new Thickness(11, 4, 11, 4);
            effect.Margin = new Thickness(0, 0, 6, 6);
            effect.ToolTip = info.Description;
            effectRow.Children.Add(effect); _effects.Add((info.Kind, effect));
        }
        type.SelectedValue = _draft.Kind; fields.Children.Add(type); fields.Children.Add(effectRow);
        yield return null;

        // Main 2-column stage: Preview left, Duration + Effect options right
        var stage = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        stage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        stage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        stage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 280 });

        var previewFields = new StackPanel();
        BuildTransitionPreview(previewFields);
        yield return null;
        var previewCard = Card(previewFields, 14);
        previewCard.VerticalAlignment = VerticalAlignment.Top;
        stage.Children.Add(previewCard);

        var rightColumn = new StackPanel();
        _total.Name = "TransitionTotal"; _total.Visibility = Visibility.Collapsed;
        rightColumn.Children.Add(_total);
        var visualDuration = AddTimingCard(rightColumn, "Duración", "TransitionDuration", "\uE714", 100, 3000, _draft.DurationMilliseconds, Jade, v => _draft.DurationMilliseconds = v);
        yield return null;

        _effectInspector = new TransitionEffectInspector(_logoPath);
        _effectInspector.Changed += () => { RefreshVisuals(); RefreshLiveScrubPreview(revealAtMidpointIfIdle: true); };
        rightColumn.Children.Add(_effectInspector);

        Grid.SetColumn(rightColumn, 2);
        stage.Children.Add(rightColumn);
        fields.Children.Add(stage);
        yield return null;

        // Collapsible Advanced section (audio fades, Timeline, Move) - closed by default!
        var advancedStack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var audioGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        audioGrid.ColumnDefinitions.Add(new ColumnDefinition());
        audioGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        audioGrid.ColumnDefinitions.Add(new ColumnDefinition());
        var audioOutHost = new StackPanel();
        var audioInHost = new StackPanel();
        var audioOut = AddTimingCard(audioOutHost, "Audio al salir", "AudioFadeOut", "\uE767", 0, 5000, _draft.AudioFadeOutMilliseconds, Violet, v => _draft.AudioFadeOutMilliseconds = v);
        var audioIn = AddTimingCard(audioInHost, "Audio al entrar", "AudioFadeIn", "\uE9D9", 0, 5000, _draft.AudioFadeInMilliseconds, Cyan, v => _draft.AudioFadeInMilliseconds = v);
        audioGrid.Children.Add(audioOutHost);
        Grid.SetColumn(audioInHost, 2); audioGrid.Children.Add(audioInHost);
        advancedStack.Children.Add(audioGrid);
        yield return null;

        BuildAudioEffectControls(advancedStack);
        yield return null;

        var timelineCard = Card(_timeline, 14);
        timelineCard.Margin = new Thickness(0, 0, 0, 14);
        advancedStack.Children.Add(timelineCard);

        var moveSection = new StackPanel();
        var moveTitle = new StackPanel { Orientation = Orientation.Horizontal };
        moveTitle.Children.Add(Text("Move · entrada y salida", 15, bold: true));
        moveSection.Children.Add(moveTitle);
        var moveFields = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0) };
        moveSection.Children.Add(moveFields);
        _moveCard = Card(moveSection, 16);
        advancedStack.Children.Add(_moveCard);
        _moveIn = new MoveSettingsEditor("Contenido que entra", "MoveIn", _draft.Move.In);
        moveFields.Children.Add(_moveIn);
        yield return null;
        _moveOut = new MoveSettingsEditor("Contenido que sale", "MoveOut", _draft.Move.Out);
        moveFields.Children.Add(_moveOut);
        _moveIn.Changed += () => { UpdateMoveDraft(); RefreshVisuals(); };
        _moveOut.Changed += () => { UpdateMoveDraft(); RefreshVisuals(); };
        yield return null;

        _advancedBody = advancedStack;
        _advancedExpanded = _draft.Kind == "Move";
        _advancedBody.Visibility = _advancedExpanded ? Visibility.Visible : Visibility.Collapsed;

        var advancedHeaderRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _advancedChevron = Text(_advancedExpanded ? "▾" : "▸", 13, Muted, bold: true);
        _advancedChevron.Width = 16;
        advancedHeaderRow.Children.Add(_advancedChevron);
        advancedHeaderRow.Children.Add(Text("Opciones avanzadas (audio, línea de tiempo y Move)", 12.5, Muted, bold: true));

        _advancedToggleButton = new Button
        {
            Name = "AdvancedTransitionOptions",
            Content = advancedHeaderRow,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 4, 2, 4),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        _advancedToggleButton.Click += (_, _) => SetAdvancedExpanded(!_advancedExpanded);

        var advancedContainer = new StackPanel();
        advancedContainer.Children.Add(_advancedToggleButton);
        advancedContainer.Children.Add(_advancedBody);
        var advancedCard = Card(advancedContainer, 12);
        fields.Children.Add(advancedCard);

        _refreshEditor = () =>
        {
            var cut = _draft.Kind == "Cut"; visualDuration.IsEnabled = !cut; moveFields.IsEnabled = _draft.Kind == "Move";
            _moveCard.Visibility = _draft.Kind == "Move" ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (kind, button) in _effects)
            {
                var selected = kind == _draft.Kind;
                bool visible = selected || !CultoPackageManager.Instance.IsTransitionKindHidden(kind);
                button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                button.Background = selected ? Primary : Brush("#2D3644");
                button.Foreground = selected ? Brushes.White : TextInk;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "Seleccionado" : "");
            }
            if (_hideEffectButton is not null)
            {
                bool canHide = _draft.Kind is not ("Cut" or "Dissolve");
                _hideEffectButton.IsEnabled = canHide;
                _hideEffectButton.ToolTip = canHide
                    ? "Ocultar este efecto de la lista de transición"
                    : "Corte y Fundido son efectos básicos y permanecen siempre visibles.";
            }
            if (_restoreEffectsButton is not null)
            {
                int hiddenKinds = CultoPackageManager.Instance.HiddenTransitionKindCount;
                _restoreEffectsButton.Visibility = hiddenKinds > 0 ? Visibility.Visible : Visibility.Collapsed;
                _restoreEffectsButton.Content = $"Restaurar ocultos ({hiddenKinds})";
            }
            var total = Math.Max(cut ? 0 : _draft.DurationMilliseconds, Math.Max(_draft.AudioFadeOutMilliseconds, _draft.AudioFadeInMilliseconds));
            _total.Text = "Total " + (total / 1000d).ToString("0.00", CultureInfo.InvariantCulture) + " s";
            _timeline.Update(Options);
        };
        type.SelectionChanged += (_, _) =>
        {
            if (type.SelectedValue is string kind)
            {
                _draft.Kind = kind;
                if (kind == "Move") SetAdvancedExpanded(true);
                _effectInspector.Load(_draft);
                RefreshVisuals();
                if (IsVisible) _ = PlayPreviewAsync();
            }
        };
        _loadOptions = value =>
        {
            var normalized = value.Normalize();
            _draft.Direction = normalized.Direction;
            _draft.SwipeMode = normalized.SwipeMode;
            _draft.Luma = normalized.Luma;
            _draft.ColorFade = normalized.ColorFade;
            _draft.Stinger = normalized.Stinger;
            _draft.Blur = normalized.Blur;
            _draft.LightLeak = normalized.LightLeak;
            _draft.ThreeD = normalized.ThreeD;
            _draft.Split = normalized.Split;
            _draft.StopMotion = normalized.StopMotion;
            type.SelectedValue = normalized.Kind; visualDuration.Value = normalized.DurationMilliseconds;
            audioOut.Value = normalized.AudioFadeOutMilliseconds; audioIn.Value = normalized.AudioFadeInMilliseconds;
            _draft.Move = normalized.Move; _moveIn.Load(_draft.Move.In); _moveOut.Load(_draft.Move.Out);
            _draft.AudioFadeEffect = normalized.AudioFadeEffect; _draft.CathedralIntensityPercent = normalized.CathedralIntensityPercent;
            _draft.CathedralTailMilliseconds = normalized.CathedralTailMilliseconds; LoadAudioEffectControls(normalized);
            _effectInspector.Load(_draft);
            RefreshVisuals();
            RefreshLiveScrubPreview();
        };
        _effectInspector.Load(_draft);
        _presetPicker.SelectionChanged += (_, _) => SelectPreset();
        _presetName.TextChanged += (_, _) => RefreshDirtyState();

        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(22, 12, 22, 12) };
        var restore = Button("Restablecer", "RestoreFastTransitions", () => _loadOptions(new TransitionOptions()));
        DockPanel.SetDock(restore, Dock.Left); footer.Children.Add(restore);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _dirtyLabel.Visibility = Visibility.Collapsed; actions.Children.Add(_dirtyLabel);
        var cancel = Button("Cancelar", "CancelTransitions", () => DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = Button("Guardar", "SaveTransitions", () => { CommitPreset(); DialogResult = true; }, true); save.IsDefault = true;
        actions.Children.Add(cancel); actions.Children.Add(save); DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions);
        var footerFrame = new Border { Background = PanelBg, Child = footer };
        Grid.SetRow(footerFrame, 2); root.Children.Add(footerFrame);

        _refreshEditor();
        RefreshRoutingUi();
        SetActiveView(_showingRoutingView);
        _savedSignature = DraftSignature(); RefreshDirtyState();
        root.IsHitTestVisible = true;
    }

    private void OpenTransitionPackagesDialog()
    {
        var dlg = new PackageManagerDialog(
            onTransitionPresetImported: preset =>
            {
                if (!_presets.Any(p => string.Equals(p.Id, preset.Id, StringComparison.OrdinalIgnoreCase)))
                    _presets.Add(preset);
                _selectedPresetId = preset.Id;
                _loadOptions(preset.Options.Normalize());
                RefreshPresetPicker();
                RefreshRoutingUi();
                RefreshVisuals();
            },
            onPackageRemoved: packId =>
            {
                var presetId = "pack-" + packId;
                int removed = _presets.RemoveAll(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
                if (removed > 0)
                {
                    if (string.Equals(_selectedPresetId, presetId, StringComparison.OrdinalIgnoreCase))
                        _selectedPresetId = null;
                    RefreshPresetPicker();
                    RefreshRoutingUi();
                    RefreshVisuals();
                }
            })
        { Owner = this };
        dlg.ShowDialog();
        if (dlg.Changed)
            RefreshVisuals();
    }

    private void SetAdvancedExpanded(bool expanded)
    {
        _advancedExpanded = expanded;
        if (_advancedBody is not null) _advancedBody.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        if (_advancedChevron is not null) _advancedChevron.Text = expanded ? "▾" : "▸";
    }

    private string DraftSignature() => System.Text.Json.JsonSerializer.Serialize(new
    {
        Options, ActivePresetId,
        Presets = _presets.Select(p => p.Id == _selectedPresetId ? p with
        { Options = Options, Name = string.IsNullOrWhiteSpace(_presetName.Text) ? p.Name : _presetName.Text.Trim() } : p),
        Routing = _routingDraft,
        Bible = _bibleDraft,
        Logo = _logoDraft,
        SceneTiles = _sceneTilesDraft?.Select(s => new { s.Id, s.TransitionPresetId })
    });
    private void RefreshDirtyState() => _dirtyLabel.Text = DraftSignature() == _savedSignature ? "Todo guardado" : "Cambios sin guardar";
    private void RefreshVisuals() { _refreshEditor(); UpdateRoutingNavVisuals(); RefreshDirtyState(); }

    private Slider AddTimingCard(Panel parent, string title, string name, string glyph, int min, int max, int current, Brush color, Action<int> set)
    {
        var panel = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var heading = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(4), Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        heading.Children.Add(Text(title, 13, bold: true));
        top.Children.Add(heading);

        var value = Text((current / 1000d).ToString("0.00", CultureInfo.InvariantCulture) + " s", 16, bold: true);
        value.VerticalAlignment = VerticalAlignment.Center;
        value.Margin = new Thickness(8, 0, 10, 0);
        Grid.SetColumn(value, 1);
        top.Children.Add(value);

        var slider = new Slider { Name = name, Minimum = min, Maximum = max, Value = current, TickFrequency = 50, SmallChange = 50, LargeChange = 250, IsSnapToTickEnabled = true, Foreground = color, Margin = new Thickness(0, 8, 0, 0) };
        slider.SetResourceReference(StyleProperty, "EditorSlider"); System.Windows.Automation.AutomationProperties.SetName(slider, title);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var minus = Button("−", name + "Decrease", () => slider.Value = Math.Max(min, slider.Value - 100)); minus.Width = 28; minus.Height = 28; minus.MinHeight = 28; minus.Padding = new Thickness(0); minus.FontSize = 15;
        var plus = Button("+", name + "Increase", () => slider.Value = Math.Min(max, slider.Value + 100)); plus.Width = 28; plus.Height = 28; plus.MinHeight = 28; plus.Padding = new Thickness(0); plus.FontSize = 15; plus.Margin = new Thickness(4, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(minus, "Reducir " + title); System.Windows.Automation.AutomationProperties.SetName(plus, "Aumentar " + title);
        buttons.Children.Add(minus); buttons.Children.Add(plus);
        Grid.SetColumn(buttons, 2); top.Children.Add(buttons);

        panel.Children.Add(top);
        panel.Children.Add(slider);
        var card = Card(panel, 13); card.Margin = new Thickness(0, 0, 0, 10); parent.Children.Add(card);

        slider.ValueChanged += (_, _) => { set((int)slider.Value); value.Text = (slider.Value / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " s"; minus.IsEnabled = slider.Value > min; plus.IsEnabled = slider.Value < max; RefreshVisuals(); };
        slider.IsEnabledChanged += (_, _) => { minus.IsEnabled = slider.IsEnabled && slider.Value > min; plus.IsEnabled = slider.IsEnabled && slider.Value < max; };
        minus.IsEnabled = current > min; plus.IsEnabled = current < max;
        return slider;
    }
}
