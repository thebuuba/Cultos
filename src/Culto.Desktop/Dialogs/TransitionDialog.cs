using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed partial class TransitionDialog : Window
{
    private readonly TransitionOptions _draft;
    private readonly string? _logoPath;
    private readonly TransitionTimeline _timeline = new() { Height = 140, Name = "TransitionTimeline" };
    private readonly TextBlock _total = Text("", 12, Muted), _dirtyLabel = Text("", 12, Muted);
    private readonly List<(string Kind, Button Button)> _effects = [];
    private TransitionEffectInspector _effectInspector = null!;
    private Border _moveCard = null!;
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
        Title = "Transiciones"; Width = Math.Min(1380, SystemParameters.WorkArea.Width - 36);
        Height = Math.Min(940, SystemParameters.WorkArea.Height - 36);
        MinWidth = 1000; MinHeight = 620; MaxHeight = SystemParameters.WorkArea.Height - 24;
        Background = CanvasBg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // Let the output dispatcher present video between editor construction and
        // template/layout batches. No draft is committed until the final Save.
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
        var root = new Grid { IsHitTestVisible = false }; root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) }); body.ColumnDefinitions.Add(new ColumnDefinition());
        root.Children.Add(body); Content = root;
        var sidebar = new StackPanel { Margin = new Thickness(16, 22, 16, 16) };
        var sideHost = new Border { Background = SidebarBg, BorderBrush = LineBorder, BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer { Content = sidebar, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled } };
        body.Children.Add(sideHost);
        BuildRoutingSidebarEntry(sidebar);
        BuildPresetControls(sidebar, presets, activePresetId);
        InitRoutingState(_centerContext);
        var rightHost = new Grid();
        Grid.SetColumn(rightHost, 1); body.Children.Add(rightHost);
        var fields = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        _editorScroll = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        rightHost.Children.Add(_editorScroll);
        BuildRoutingPanel(rightHost);
        var header = new Grid { Margin = new Thickness(0, 0, 0, 22) };
        header.ColumnDefinitions.Add(new ColumnDefinition()); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _presetName.FontFamily = FontFamily; _presetName.FontSize = 27; _presetName.FontWeight = FontWeights.SemiBold; _presetName.Background = Brushes.Transparent;
        _presetName.BorderThickness = new Thickness(0); _presetName.Padding = new Thickness(0, 5, 0, 5);
        header.Children.Add(_presetName);
        var headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var duplicate = Button("Duplicar", "DuplicateTransitionPreset", () => { CommitPreset(); AddPreset(); });
        var remove = Button("Eliminar", "RemoveTransitionPreset", RemovePreset); remove.Margin = new Thickness(8, 0, 0, 0);
        headerActions.Children.Add(duplicate); headerActions.Children.Add(remove); Grid.SetColumn(headerActions, 1); header.Children.Add(headerActions);
        fields.Children.Add(header);
        yield return null;
        fields.Children.Add(Text("Efecto visual", 16, bold: true));
        var type = new ComboBox { Name = "TransitionKind", SelectedValuePath = "Tag", Visibility = Visibility.Collapsed };
        var effectRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 18) };
        foreach (var info in TransitionCatalog.Effects)
        {
            type.Items.Add(new ComboBoxItem { Tag = info.Kind, Content = info.Name });
            var effect = Button(info.Name, "Effect" + info.Kind, () => type.SelectedValue = info.Kind);
            effect.Height = 38; effect.MinWidth = 104; effect.Padding = new Thickness(12, 6, 12, 6);
            effect.Margin = new Thickness(0, 0, 8, 8);
            effect.ToolTip = info.Description;
            effectRow.Children.Add(effect); _effects.Add((info.Kind, effect));
        }
        type.SelectedValue = _draft.Kind; fields.Children.Add(type); fields.Children.Add(effectRow);
        yield return null;
        var previewAndTimes = new Grid { Margin = new Thickness(0, 0, 0, 24) };
        previewAndTimes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        previewAndTimes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        previewAndTimes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        var previewFields = new StackPanel(); previewFields.Children.Add(Text("Vista previa", 17, bold: true));
        BuildTransitionPreview(previewFields);
        yield return null;
        previewFields.Children.Add(new Border { Background = LineBorder, Height = 1, Margin = new Thickness(0, 18, 0, 12) });
        previewFields.Children.Add(_timeline); var previewCard = Card(previewFields); previewCard.VerticalAlignment = VerticalAlignment.Top; previewAndTimes.Children.Add(previewCard);
        var times = new StackPanel(); var timesHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        _total.Name = "TransitionTotal"; DockPanel.SetDock(_total, Dock.Right); timesHeader.Children.Add(_total); timesHeader.Children.Add(Text("Tiempos", 18, bold: true)); times.Children.Add(timesHeader);
        var visualDuration = AddTimingCard(times, "Duración visual", "TransitionDuration", "\uE714", 100, 3000, _draft.DurationMilliseconds, Jade, v => _draft.DurationMilliseconds = v);
        var audioOut = AddTimingCard(times, "Audio al salir", "AudioFadeOut", "\uE767", 0, 5000, _draft.AudioFadeOutMilliseconds, Violet, v => _draft.AudioFadeOutMilliseconds = v);
        var audioIn = AddTimingCard(times, "Audio al entrar", "AudioFadeIn", "\uE9D9", 0, 5000, _draft.AudioFadeInMilliseconds, Cyan, v => _draft.AudioFadeInMilliseconds = v);
        Grid.SetColumn(times, 2); previewAndTimes.Children.Add(times); fields.Children.Add(previewAndTimes);
        yield return null;
        _effectInspector = new TransitionEffectInspector(_logoPath);
        _effectInspector.Changed += () => { RefreshVisuals(); RefreshLiveScrubPreview(revealAtMidpointIfIdle: true); };
        fields.Children.Add(_effectInspector);
        yield return null;
        BuildAudioEffectControls(fields);
        yield return null;
        var moveSection = new StackPanel();
        var moveTitle = new StackPanel { Orientation = Orientation.Horizontal }; moveTitle.Children.Add(Text("Move · entrada y salida", 18, bold: true));
        var badge = Card(Text("AVANZADO", 10, Brushes.White, true), 5); badge.Background = Violet; badge.CornerRadius = new CornerRadius(9); badge.Margin = new Thickness(10, 0, 0, 0); moveTitle.Children.Add(badge);
        moveSection.Children.Add(moveTitle);
        var moveFields = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 16, 0, 0) };
        moveSection.Children.Add(moveFields);
        _moveCard = Card(moveSection);
        fields.Children.Add(_moveCard);
        _moveIn = new MoveSettingsEditor("Contenido que entra", "MoveIn", _draft.Move.In);
        moveFields.Children.Add(_moveIn);
        yield return null;
        _moveOut = new MoveSettingsEditor("Contenido que sale", "MoveOut", _draft.Move.Out);
        moveFields.Children.Add(_moveOut);
        _moveIn.Changed += () => { UpdateMoveDraft(); RefreshVisuals(); }; _moveOut.Changed += () => { UpdateMoveDraft(); RefreshVisuals(); };
        yield return null;
        _refreshEditor = () =>
        {
            var cut = _draft.Kind == "Cut"; visualDuration.IsEnabled = !cut; moveFields.IsEnabled = _draft.Kind == "Move";
            _moveCard.Visibility = _draft.Kind == "Move" ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (kind, button) in _effects)
            {
                var selected = kind == _draft.Kind;
                button.Background = selected ? Primary : RaisedBg;
                button.BorderBrush = selected ? Primary : LineBorder;
                button.Foreground = selected ? Brushes.White : TextInk;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? "Seleccionado" : "");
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
                _effectInspector.Load(_draft);
                RefreshVisuals();
                RefreshLiveScrubPreview();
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
        var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(22, 14, 22, 14) };
        var restore = Button("Restablecer", "RestoreFastTransitions", () => _loadOptions(new TransitionOptions()));
        DockPanel.SetDock(restore, Dock.Left); footer.Children.Add(restore);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _dirtyLabel.Margin = new Thickness(16, 0, 16, 0); actions.Children.Add(_dirtyLabel);
        var cancel = Button("Cancelar", "CancelTransitions", () => DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = Button("Guardar", "SaveTransitions", () => { CommitPreset(); DialogResult = true; }, true); save.IsDefault = true;
        actions.Children.Add(cancel); actions.Children.Add(save); DockPanel.SetDock(actions, Dock.Right); footer.Children.Add(actions);
        var footerFrame = new Border { Background = PanelBg, BorderBrush = LineBorder, BorderThickness = new Thickness(0, 1, 0, 0), Child = footer };
        Grid.SetRow(footerFrame, 1); root.Children.Add(footerFrame); Content = root; _refreshEditor();
        RefreshRoutingUi();
        SetActiveView(_showingRoutingView);
        _savedSignature = DraftSignature(); RefreshDirtyState();
        root.IsHitTestVisible = true;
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
        var panel = new StackPanel(); var top = new Grid(); top.ColumnDefinitions.Add(new ColumnDefinition()); top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Text(glyph, 15); icon.FontFamily = new FontFamily("Segoe MDL2 Assets"); icon.HorizontalAlignment = HorizontalAlignment.Center;
        heading.Children.Add(new Border { Background = InputBg, BorderBrush = LineBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Width = 36, Height = 36, Child = icon, Margin = new Thickness(0, 0, 10, 0) });
        var label = Text(title, 14, bold: true); label.VerticalAlignment = VerticalAlignment.Center; heading.Children.Add(label); top.Children.Add(heading);
        var slider = new Slider { Name = name, Minimum = min, Maximum = max, Value = current, TickFrequency = 50, SmallChange = 50, LargeChange = 250, IsSnapToTickEnabled = true, Foreground = color, Margin = new Thickness(0, 8, 0, 0) };
        slider.SetResourceReference(StyleProperty, "EditorSlider"); System.Windows.Automation.AutomationProperties.SetName(slider, title);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var minus = Button("−", name + "Decrease", () => slider.Value = Math.Max(min, slider.Value - 100)); minus.Width = 32; minus.Height = 32; minus.MinHeight = 32; minus.Padding = new Thickness(0); minus.FontSize = 18;
        var plus = Button("+", name + "Increase", () => slider.Value = Math.Min(max, slider.Value + 100)); plus.Width = 32; plus.Height = 32; plus.MinHeight = 32; plus.Padding = new Thickness(0); plus.FontSize = 18; plus.Margin = new Thickness(4, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(minus, "Reducir " + title); System.Windows.Automation.AutomationProperties.SetName(plus, "Aumentar " + title);
        buttons.Children.Add(minus); buttons.Children.Add(plus); Grid.SetColumn(buttons, 1); top.Children.Add(buttons); panel.Children.Add(top);
        var number = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        number.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(4), Width = 8, Height = 8, Margin = new Thickness(0, 0, 5, 7), VerticalAlignment = VerticalAlignment.Bottom });
        var value = Text((current / 1000d).ToString("0.00", CultureInfo.InvariantCulture), 34, bold: true); number.Children.Add(value);
        var unit = Text("seg", 13, Muted); unit.Margin = new Thickness(5, 0, 0, 7); unit.VerticalAlignment = VerticalAlignment.Bottom; number.Children.Add(unit); panel.Children.Add(number); panel.Children.Add(slider);
        var card = Card(panel, 16); card.Margin = new Thickness(0, 0, 0, 12); parent.Children.Add(card);
        slider.ValueChanged += (_, _) => { set((int)slider.Value); value.Text = (slider.Value / 1000).ToString("0.00", CultureInfo.InvariantCulture); minus.IsEnabled = slider.Value > min; plus.IsEnabled = slider.Value < max; RefreshVisuals(); };
        slider.IsEnabledChanged += (_, _) => { minus.IsEnabled = slider.IsEnabled && slider.Value > min; plus.IsEnabled = slider.IsEnabled && slider.Value < max; };
        minus.IsEnabled = current > min; plus.IsEnabled = current < max; return slider;
    }
}
