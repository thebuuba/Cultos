using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Microsoft.Win32;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed class SceneLayersDialog : Window
{
    private readonly Cue _original;
    private readonly SceneComposition _scene;
    private readonly string? _logoPath;
    private readonly ListBox _layers = new() { Height = 150, DisplayMemberPath = "Name" };
    private readonly ComboBox _sources = new() { DisplayMemberPath = "Title", MinWidth = 210 };
    private readonly TextBox _title, _name, _body, _background, _canvasWidth, _canvasHeight;
    private readonly Dictionary<string, TextBox> _numbers = [];
    private readonly Dictionary<string, TextBox> _timing = [];
    private readonly ComboBox _templates = new() { DisplayMemberPath = "Name", SelectedValuePath = "Id" };
    private readonly ComboBox _entrance = new(), _exit = new(), _easing = new();
    private readonly Slider _intensity = new() { Name = "LayerIntensity", Minimum = 25, Maximum = 250, Value = 100, IsSnapToTickEnabled = true, TickFrequency = 5 };
    private readonly TextBlock _intensityValue = Text("100%", 12, PrimaryText, bold: true);
    private readonly CheckBox _impactOnMeet = new() { Name = "ImpactOnMeetCheck", Content = "Pulso de choque al juntarse los objetos" };
    private readonly Slider _scrubber = new() { Name = "LayerTimelineScrubber", Minimum = 0, Maximum = 600, Value = 0 };
    private readonly TextBlock _scrubberValue = Text("0 ms", 12, PrimaryText, bold: true);
    private readonly CheckBox _loop = new() { Content = "Repetir fuente" };
    private readonly CheckBox _visible = new() { Content = "Mostrar capa" }, _muted = new() { Content = "Silenciar capa" };
    private readonly Border _preview = new() { Height = 270, Background = Brushes.Black, CornerRadius = new CornerRadius(12), BorderBrush = LineBorder, BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _properties = new();
    private readonly StackPanel _textProperties = new();
    private bool _loading;
    private bool _scrubberUpdating;
    private SceneLayer? _selected;
    private Func<SceneComposition, FrameworkElement>? _previewFactory;
    public Cue? SelectedCue { get; private set; }
    public Func<SceneComposition, FrameworkElement>? PreviewFactory
    {
        get => _previewFactory;
        set { _previewFactory = value; RefreshPreview(); }
    }

    public SceneLayersDialog(Cue? scene, IEnumerable<Cue> sources, Func<SceneComposition, FrameworkElement>? previewFactory = null, string? logoPath = null)
    {
        _original = scene?.Copy() ?? new Cue { Kind = CueKind.Scene, Title = "Escena por capas" };
        _scene = (_original.Scene ?? new SceneComposition()).Normalize();
        _previewFactory = previewFactory;
        _logoPath = logoPath;

        Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("/CultoStudio;component/Dialogs/TransitionEditorTheme.xaml", UriKind.Relative) });
        var panel = DialogUi.Panel(this, "Editar capas y animaciones");
        Background = CanvasBg;
        Width = Math.Min(980, SystemParameters.WorkArea.Width - 48);
        Height = Math.Min(860, SystemParameters.WorkArea.Height - 40);

        _title = Field(panel, "Nombre de la escena", _original.Title);

        // --- Preview + Timeline Scrubber Card ---
        var previewStack = new StackPanel();
        previewStack.Children.Add(_preview);

        var scrubHeader = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
        DockPanel.SetDock(_scrubberValue, Dock.Right);
        scrubHeader.Children.Add(_scrubberValue);
        scrubHeader.Children.Add(Text("Línea de tiempo · arrastra para ver el encuentro y choque de objetos", 12, Muted, bold: true));
        previewStack.Children.Add(scrubHeader);

        _scrubber.SetResourceReference(StyleProperty, "EditorSlider");
        _scrubber.Foreground = Primary;
        _scrubber.ValueChanged += (_, e) =>
        {
            if (_scrubberUpdating) return;
            _scrubberValue.Text = $"{(int)Math.Round(e.NewValue)} ms";
            if (_preview.Child is ProjectionSurface surface)
                surface.SeekSceneAnimations(e.NewValue, exit: false);
        };
        previewStack.Children.Add(_scrubber);

        var previewActions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var replayBtn = DialogUi.Button("Repetir vista previa", ReplayPreview, primary: true);
        replayBtn.Margin = new Thickness(0, 4, 8, 4);
        previewActions.Children.Add(replayBtn);
        AddButton(previewActions, "Probar salida", PlayExitPreview);
        _impactOnMeet.IsChecked = _scene.ImpactOnMeet;
        _impactOnMeet.Foreground = TextInk;
        _impactOnMeet.VerticalAlignment = VerticalAlignment.Center;
        _impactOnMeet.Margin = new Thickness(12, 4, 0, 4);
        _impactOnMeet.Click += (_, _) => ApplyAndPreview();
        previewActions.Children.Add(_impactOnMeet);
        previewStack.Children.Add(previewActions);

        var previewCard = Card(previewStack, 14);
        previewCard.Margin = new Thickness(0, 12, 0, 12);
        panel.Children.Add(previewCard);

        // --- Quick 1-click Object Choreographies Card ---
        var choreoStack = new StackPanel();
        choreoStack.Children.Add(Text("Coreografías rápidas de objetos (se juntan y quedan fijos hasta que cambies)", 13, TextInk, bold: true));
        var choreoRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var preset in SceneChoreography.Presets)
        {
            var btn = Button(preset.Name, "Choreography_" + preset.Id, () => ApplyChoreography(preset.Id));
            btn.ToolTip = preset.Description;
            btn.Padding = new Thickness(11, 6, 11, 6);
            btn.MinHeight = 32;
            btn.Margin = new Thickness(0, 0, 8, 6);
            choreoRow.Children.Add(btn);
        }
        choreoStack.Children.Add(choreoRow);
        var choreoCard = Card(choreoStack, 14);
        choreoCard.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(choreoCard);

        // --- Templates & Canvas Size ---
        var setupStack = new StackPanel();
        DialogUi.Label(setupStack, "Plantilla", _templates);
        _templates.ItemsSource = SceneTemplates.Catalog; _templates.SelectedIndex = 0;
        setupStack.Children.Add(_templates);
        _templates.SelectionChanged += (_, _) => _templates.ToolTip = (_templates.SelectedItem as SceneTemplate)?.Description;
        _templates.ToolTip = SceneTemplates.Catalog[0].Description;
        var templateActions = new WrapPanel(); setupStack.Children.Add(templateActions);
        AddButton(templateActions, "Aplicar plantilla", ApplySceneTemplate);

        var canvasOptions = new UniformGrid { Columns = 3, Margin = new Thickness(0, 6, 0, 0) };
        setupStack.Children.Add(canvasOptions);
        _canvasWidth = GroupField(canvasOptions, "Ancho del lienzo", _scene.Width.ToString());
        _canvasHeight = GroupField(canvasOptions, "Alto del lienzo", _scene.Height.ToString());
        _background = GroupField(canvasOptions, "Fondo (#RRGGBB)", _scene.Background);
        foreach (var box in new[] { _canvasWidth, _canvasHeight, _background }) box.LostFocus += (_, _) => ApplyAndPreview();
        var setupCard = Card(setupStack, 14);
        setupCard.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(setupCard);

        // --- Layers List & Add Sources Card ---
        var layersStack = new StackPanel();
        DialogUi.Label(layersStack, "Capas / objetos (la última queda delante)", _layers);
        _layers.Background = InputBg; _layers.BorderBrush = LineBorder;
        layersStack.Children.Add(_layers);
        var layerActions = new WrapPanel(); layersStack.Children.Add(layerActions);
        AddButton(layerActions, "Eliminar", () => { if (_selected is { } layer) { _scene.Layers.Remove(layer); RefreshLayers(); } });
        AddButton(layerActions, "Hacia atrás ↓", () => Reorder(-1));
        AddButton(layerActions, "Hacia delante ↑", () => Reorder(1));

        DialogUi.Label(layersStack, "Añadir fuente guardada", _sources);
        foreach (var source in sources.Where(c => c.Kind is not (CueKind.Scene or CueKind.PowerPoint or CueKind.Note)).DistinctBy(c => c.Id))
            _sources.Items.Add(source);
        if (_sources.Items.Count > 0) _sources.SelectedIndex = 0;
        layersStack.Children.Add(_sources);
        var addActions = new WrapPanel(); layersStack.Children.Add(addActions);
        AddButton(addActions, "Añadir seleccionada", () => { if (_sources.SelectedItem is Cue source) AddLayer(source, source.Id.ToString("N")); });
        AddButton(addActions, "+ Añadir Logo", AddLogoLayer);
        AddButton(addActions, "Elegir archivo…", ChooseFile);
        AddButton(addActions, "Añadir texto…", AddText);
        AddButton(addActions, "Añadir navegador…", AddBrowser);
        var layersCard = Card(layersStack, 14);
        layersCard.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(layersCard);

        // --- Selected Object Properties & Individual Animation Card ---
        var propsCard = Card(_properties, 16);
        propsCard.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(propsCard);

        _properties.Children.Add(Text("Objeto seleccionado y su animación individual", 15, TextInk, bold: true));
        _name = Field(_properties, "Nombre de la capa", "");
        _properties.Children.Add(_textProperties);
        _body = Field(_textProperties, "Texto para proyectar", "");
        _body.AcceptsReturn = true; _body.TextWrapping = TextWrapping.Wrap;
        _body.MinHeight = 72; _body.MaxHeight = 160; _body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

        var toggles = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
        toggles.Children.Add(_visible); toggles.Children.Add(_muted); _properties.Children.Add(toggles);
        _muted.Margin = new Thickness(18, 0, 0, 0);
        _loop.Margin = new Thickness(18, 0, 0, 0); toggles.Children.Add(_loop);
        foreach (var toggle in new[] { _visible, _muted, _loop }) AutomationProperties.SetName(toggle, (string)toggle.Content);

        // Quick framing presets for objects (saves manual pixel math!)
        var framingRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) };
        AddButton(framingRow, "Pantalla completa", () => ApplyQuickFraming("full"));
        AddButton(framingRow, "Centrar objeto", () => ApplyQuickFraming("center"));
        AddButton(framingRow, "Tamaño Logo (45%)", () => ApplyQuickFraming("logo"));
        _properties.Children.Add(framingRow);

        var transforms = new UniformGrid { Columns = 4 }; _properties.Children.Add(transforms);
        foreach (var label in new[] { "X", "Y", "Ancho", "Alto", "Rotación (°)", "Opacidad (0–1)", "Volumen (0–100)" })
            _numbers[label] = GroupField(transforms, label, "0");

        var animHeader = Text("Transición individual de este objeto", 14, PrimaryText, bold: true);
        animHeader.Margin = new Thickness(0, 14, 0, 6);
        _properties.Children.Add(animHeader);

        var effects = new UniformGrid { Columns = 3 }; _properties.Children.Add(effects);
        AddEffectField(effects, "Entrada", _entrance);
        AddEffectField(effects, "Salida", _exit);
        AddEasingField(effects, "Curva / impacto", _easing);

        var intensityHeader = new DockPanel { Margin = new Thickness(0, 10, 0, 4) };
        DockPanel.SetDock(_intensityValue, Dock.Right);
        intensityHeader.Children.Add(_intensityValue);
        intensityHeader.Children.Add(Text("Intensidad de recorrido / zoom", 12, Muted, bold: true));
        _properties.Children.Add(intensityHeader);
        _intensity.SetResourceReference(StyleProperty, "EditorSlider");
        _intensity.Foreground = Cyan;
        _intensity.ValueChanged += (_, e) =>
        {
            _intensityValue.Text = $"{(int)Math.Round(e.NewValue)}%";
            if (!_loading) ApplyAndPreview();
        };
        _properties.Children.Add(_intensity);

        var timing = new UniformGrid { Columns = 3, Margin = new Thickness(0, 6, 0, 0) }; _properties.Children.Add(timing);
        foreach (var label in new[] { "Duración (ms)", "Retardo (ms)", "Permanencia (ms, 0 = continua)" })
            _timing[label] = GroupField(timing, label, "0");

        var holdHint = Text("Con Permanencia en 0 ms, los objetos se juntan al finalizar la entrada y permanecen en pantalla hasta que decidas cambiar de escena.", 11.5, Muted);
        holdHint.Margin = new Thickness(0, 6, 0, 0);
        _properties.Children.Add(holdHint);

        _name.LostFocus += (_, _) => ApplyAndPreview();
        _body.LostFocus += (_, _) => ApplyAndPreview();
        foreach (var box in _numbers.Values) box.LostFocus += (_, _) => ApplyAndPreview();
        foreach (var box in _timing.Values) box.LostFocus += (_, _) => ApplyAndPreview();
        _visible.Click += (_, _) => ApplyAndPreview(); _muted.Click += (_, _) => ApplyAndPreview();
        _loop.Click += (_, _) => ApplyAndPreview();
        _entrance.SelectionChanged += (_, _) => ApplyAndPreview();
        _exit.SelectionChanged += (_, _) => ApplyAndPreview();
        _easing.SelectionChanged += (_, _) => ApplyAndPreview();
        _layers.SelectionChanged += (_, _) => LoadSelection();

        _error.Foreground = (Brush)FindResource("AmberBrush"); panel.Children.Add(_error);
        var actions = DialogUi.Actions(panel);
        var cancel = DialogUi.Button("Cancelar", () => DialogResult = false); cancel.IsCancel = true; actions.Children.Add(cancel);
        actions.Children.Add(DialogUi.Button("Guardar capas", Save, true));
        Closed += (_, _) => DisposePreview();
        RefreshLayers();
    }

    private static TextBox Field(Panel panel, string label, string value)
    {
        var box = new TextBox { Text = value };
        DialogUi.Label(panel, label, box); panel.Children.Add(box); return box;
    }

    private static void AddEffectField(Panel panel, string label, ComboBox box)
    {
        var group = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; panel.Children.Add(group);
        box.DisplayMemberPath = "Value"; box.SelectedValuePath = "Key";
        box.ItemsSource = SceneAnimationCatalog.Effects.ToDictionary(
            e => e.Id,
            e => label == "Entrada" ? e.EntranceLabel : e.ExitLabel);
        DialogUi.Label(group, label, box); group.Children.Add(box);
    }

    private static void AddEasingField(Panel panel, string label, ComboBox box)
    {
        var group = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; panel.Children.Add(group);
        box.DisplayMemberPath = "Value"; box.SelectedValuePath = "Key";
        box.ItemsSource = SceneAnimationCatalog.Easings.ToDictionary(e => e.Id, e => e.Name);
        DialogUi.Label(group, label, box); group.Children.Add(box);
    }

    private static TextBox GroupField(Panel panel, string label, string value)
    {
        var group = new StackPanel { Margin = new Thickness(0, 0, 10, 0) }; panel.Children.Add(group);
        return Field(group, label, value);
    }

    private static void AddButton(Panel panel, string label, Action action)
    {
        var button = DialogUi.Button(label, action); button.Margin = new Thickness(0, 4, 8, 4); panel.Children.Add(button);
    }

    private void RefreshLayers(SceneLayer? selected = null)
    {
        _layers.ItemsSource = null; _layers.ItemsSource = _scene.Layers;
        _layers.SelectedItem = selected ?? _scene.Layers.LastOrDefault();
        LoadSelection(); RefreshPreview(); UpdateScrubberRange();
    }

    private void UpdateScrubberRange()
    {
        var max = SceneAnimationTimeline.TotalEntranceDurationMilliseconds(_scene) + (_scene.ImpactOnMeet ? 180 : 0);
        _scrubberUpdating = true;
        try
        {
            _scrubber.Maximum = Math.Max(300, max);
            if (_scrubber.Value > _scrubber.Maximum) _scrubber.Value = _scrubber.Maximum;
            _scrubberValue.Text = $"{(int)Math.Round(_scrubber.Value)} ms";
        }
        finally { _scrubberUpdating = false; }
    }

    private void LoadSelection()
    {
        if (_loading) return;
        _loading = true;
        _selected = _layers.SelectedItem as SceneLayer;
        _properties.IsEnabled = _selected is not null;
        _impactOnMeet.IsChecked = _scene.ImpactOnMeet;
        if (_selected is { } layer)
        {
            _name.Text = layer.Name; _visible.IsChecked = layer.Visible; _muted.IsChecked = layer.Muted;
            _textProperties.Visibility = layer.Source.Kind is CueKind.Text or CueKind.Bible ? Visibility.Visible : Visibility.Collapsed;
            _body.Text = layer.Source.Body;
            _loop.IsChecked = layer.Loop;
            _entrance.SelectedValue = layer.Animation.Entrance;
            _exit.SelectedValue = layer.Animation.Exit;
            _easing.SelectedValue = layer.Animation.Easing;
            _intensity.Value = Math.Clamp(layer.Animation.IntensityPercent, 25, 250);
            _intensityValue.Text = $"{layer.Animation.IntensityPercent}%";
            var timing = new[] { layer.Animation.DurationMilliseconds, layer.Animation.DelayMilliseconds, layer.Animation.HoldMilliseconds };
            foreach (var pair in _timing.Values.Zip(timing)) pair.First.Text = pair.Second.ToString(CultureInfo.InvariantCulture);
            var values = new[] { layer.X, layer.Y, layer.Width, layer.Height, layer.Rotation, layer.Opacity, layer.Volume };
            foreach (var pair in _numbers.Values.Zip(values)) pair.First.Text = pair.Second.ToString(CultureInfo.InvariantCulture);
        }
        _loading = false;
    }

    private double Read(string field)
    {
        var text = _numbers[field].Text.Trim();
        if (!(double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) || !double.IsFinite(value))
            throw new ArgumentException(field + ": escribe un número válido.");
        return value;
    }

    private bool ApplyFields()
    {
        if (!int.TryParse(_canvasWidth.Text, out var width) || !int.TryParse(_canvasHeight.Text, out var height))
            throw new ArgumentException("Escribe dimensiones enteras para el lienzo.");
        // Apply atomically: incomplete input must not poison the working scene.
        var draft = _scene.Copy();
        draft.Width = width; draft.Height = height; draft.Background = _background.Text.Trim();
        draft.ImpactOnMeet = _impactOnMeet.IsChecked == true;
        if (_selected is { } layer)
        {
            var edited = draft.Layers[_scene.Layers.IndexOf(layer)];
            edited.Name = _name.Text.Trim(); edited.Visible = _visible.IsChecked == true; edited.Muted = _muted.IsChecked == true;
            if (edited.Source.Kind is CueKind.Text or CueKind.Bible && edited.Source.Body != _body.Text)
            {
                edited.Source.Body = _body.Text;
                edited.SourceId = Guid.NewGuid().ToString("N");
            }
            edited.X = Read("X"); edited.Y = Read("Y"); edited.Width = Read("Ancho"); edited.Height = Read("Alto");
            edited.Rotation = Read("Rotación (°)"); edited.Opacity = Read("Opacidad (0–1)");
            var volume = Read("Volumen (0–100)");
            if (volume != Math.Truncate(volume) || volume is < 0 or > 100) throw new ArgumentException("El volumen debe ser un entero entre 0 y 100.");
            edited.Volume = (int)volume;
            edited.Loop = _loop.IsChecked == true;
            int Timing(string label) => int.TryParse(_timing[label].Text, out var value) ? value : throw new ArgumentException(label + ": escribe un número entero válido.");
            edited.Animation = new SceneAnimationOptions
            {
                Entrance = _entrance.SelectedValue as string ?? "None",
                Exit = _exit.SelectedValue as string ?? "None",
                Easing = _easing.SelectedValue as string ?? "Smooth",
                IntensityPercent = (int)Math.Round(_intensity.Value),
                DurationMilliseconds = Timing("Duración (ms)"),
                DelayMilliseconds = Timing("Retardo (ms)"),
                HoldMilliseconds = Timing("Permanencia (ms, 0 = continua)")
            };
        }
        draft.Validate();
        var changed = (_scene.Width, _scene.Height, _scene.Background, _scene.ImpactOnMeet)
            != (draft.Width, draft.Height, draft.Background, draft.ImpactOnMeet);
        _scene.Width = draft.Width; _scene.Height = draft.Height; _scene.Background = draft.Background;
        _scene.ImpactOnMeet = draft.ImpactOnMeet;
        if (_selected is { } current)
        {
            var index = _scene.Layers.IndexOf(current);
            var edited = draft.Layers[index];
            changed |= (current.Name, current.Source.Body, current.Visible, current.Muted, current.Loop, current.X, current.Y, current.Width, current.Height, current.Rotation, current.Opacity, current.Volume, current.Animation)
                != (edited.Name, edited.Source.Body, edited.Visible, edited.Muted, edited.Loop, edited.X, edited.Y, edited.Width, edited.Height, edited.Rotation, edited.Opacity, edited.Volume, edited.Animation);
            _scene.Layers[index] = draft.Layers[index]; _selected = _scene.Layers[index];
            _loading = true; _layers.Items.Refresh(); _layers.SelectedItem = _selected; _loading = false;
        }
        if (changed) UpdateScrubberRange();
        return changed;
    }

    private void ApplyChoreography(string presetId) => TryAction(() =>
    {
        ApplyFields();
        if (_scene.Layers.Count == 0) throw new ArgumentException("Añade al menos un objeto o fondo primero.");
        SceneChoreography.Apply(_scene, presetId);
        _loading = true;
        _impactOnMeet.IsChecked = _scene.ImpactOnMeet;
        _loading = false;
        LoadSelection();
        RefreshPreview();
        UpdateScrubberRange();
        if (_preview.Child is ProjectionSurface surface) surface.ReplaySceneAnimations();
    });

    private void ApplyQuickFraming(string mode) => TryAction(() =>
    {
        if (_selected is null) return;
        double w = _scene.Width, h = _scene.Height;
        switch (mode)
        {
            case "full":
                _numbers["X"].Text = "0";
                _numbers["Y"].Text = "0";
                _numbers["Ancho"].Text = w.ToString(CultureInfo.InvariantCulture);
                _numbers["Alto"].Text = h.ToString(CultureInfo.InvariantCulture);
                break;
            case "logo":
                var lw = Math.Round(w * 0.45);
                var lh = Math.Round(h * 0.45);
                _numbers["Ancho"].Text = lw.ToString(CultureInfo.InvariantCulture);
                _numbers["Alto"].Text = lh.ToString(CultureInfo.InvariantCulture);
                _numbers["X"].Text = Math.Round((w - lw) / 2).ToString(CultureInfo.InvariantCulture);
                _numbers["Y"].Text = Math.Round((h - lh) / 2).ToString(CultureInfo.InvariantCulture);
                break;
            default: // center
                var cw = Read("Ancho");
                var ch = Read("Alto");
                _numbers["X"].Text = Math.Round((w - cw) / 2).ToString(CultureInfo.InvariantCulture);
                _numbers["Y"].Text = Math.Round((h - ch) / 2).ToString(CultureInfo.InvariantCulture);
                break;
        }
        ApplyAndPreview();
    });

    private void AddLogoLayer() => TryAction(() =>
    {
        ApplyFields();
        string? path = !string.IsNullOrWhiteSpace(_logoPath) && File.Exists(_logoPath) ? _logoPath : null;
        if (path is null)
        {
            var dialog = new OpenFileDialog { Title = "Elegir imagen de Logo (PNG recomendado)", Filter = MediaLibrary.ImageFileFilter, CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            path = dialog.FileName;
        }
        if (_scene.Layers.Count >= SceneComposition.MaxLayers) throw new ArgumentException("La escena admite hasta 32 capas.");
        var cue = MediaLibrary.FromFile(path);
        cue.Title = "Logo";
        var lw = Math.Round(_scene.Width * 0.48);
        var lh = Math.Round(_scene.Height * 0.48);
        var layer = new SceneLayer
        {
            Source = cue,
            Name = "Logo",
            X = Math.Round((_scene.Width - lw) / 2),
            Y = Math.Round((_scene.Height - lh) / 2),
            Width = lw,
            Height = lh,
            Animation = new SceneAnimationOptions
            {
                Entrance = "ZoomDropDown",
                Exit = "ZoomRiseUp",
                Easing = "Impact",
                IntensityPercent = 160,
                DurationMilliseconds = 480,
                HoldMilliseconds = 0
            }
        };
        _scene.Layers.Add(layer);
        RefreshLayers(layer);
    });

    private void ApplySceneTemplate() => TryAction(() =>
    {
        ApplyFields();
        if (_templates.SelectedItem is not SceneTemplate template) return;
        var background = _sources.SelectedItem is Cue { Kind: CueKind.Image or CueKind.Video } source ? source
            : _scene.Layers.FirstOrDefault(layer => layer.Source.Kind is CueKind.Image or CueKind.Video)?.Source;
        var scene = SceneTemplates.Create(template.Id, background);
        _scene.Width = scene.Width; _scene.Height = scene.Height; _scene.Background = scene.Background;
        _scene.ImpactOnMeet = scene.ImpactOnMeet; _scene.Layers = scene.Layers;
        _canvasWidth.Text = scene.Width.ToString(); _canvasHeight.Text = scene.Height.ToString(); _background.Text = scene.Background;
        RefreshLayers();
    });

    private void ReplayPreview() => TryAction(() =>
    {
        if (ApplyFields()) RefreshPreview();
        _scrubberUpdating = true;
        try { _scrubber.Value = 0; _scrubberValue.Text = "0 ms"; }
        finally { _scrubberUpdating = false; }
        if (_preview.Child is ProjectionSurface surface) surface.ReplaySceneAnimations();
        else RefreshPreview();
    });

    private void PlayExitPreview() => TryAction(() =>
    {
        if (ApplyFields()) RefreshPreview();
        if (_preview.Child is ProjectionSurface surface) surface.ReplaySceneExit();
    });

    private void ApplyAndPreview()
    {
        if (_loading) return;
        TryAction(() => { if (ApplyFields()) RefreshPreview(); });
    }

    private void Reorder(int direction) => TryAction(() =>
    {
        ApplyFields();
        if (_selected is not { } layer) return;
        var index = _scene.Layers.IndexOf(layer); var target = index + direction;
        if (target < 0 || target >= _scene.Layers.Count) return;
        _scene.Layers.RemoveAt(index); _scene.Layers.Insert(target, layer); RefreshLayers(layer);
    });

    private void AddLayer(Cue source, string? sourceId = null) => TryAction(() =>
    {
        ApplyFields();
        if (_scene.Layers.Count >= SceneComposition.MaxLayers) throw new ArgumentException("La escena admite hasta 32 capas.");
        var layer = new SceneLayer { Source = source.Copy(), Name = source.Title, Width = _scene.Width, Height = _scene.Height };
        if (sourceId is not null) layer.SourceId = sourceId;
        _scene.Layers.Add(layer); RefreshLayers(layer);
    });

    private void ChooseFile()
    {
        var dialog = new OpenFileDialog { Title = "Añadir fuente", Filter = MediaLibrary.MediaFileFilter };
        if (dialog.ShowDialog(this) == true) TryAction(() => AddLayer(MediaLibrary.FromFile(dialog.FileName)));
    }

    private void AddText()
    {
        var editor = new CueEditDialog(new Cue { Kind = CueKind.Text, Title = "Texto" }) { Owner = this };
        if (editor.ShowDialog() == true) AddLayer(new Cue { Kind = CueKind.Text, Title = editor.CueTitle, Body = editor.Body });
    }

    private void AddBrowser()
    {
        var editor = new BrowserSourceDialog(null) { Owner = this };
        if (editor.ShowDialog() == true && editor.SelectedCue is { } source) AddLayer(source);
    }

    private void Save() => TryAction(() =>
    {
        ApplyFields();
        if (string.IsNullOrWhiteSpace(_title.Text)) throw new ArgumentException("Escribe un nombre para la escena.");
        var cue = _original.Copy(); cue.Kind = CueKind.Scene; cue.Title = _title.Text.Trim(); cue.Scene = _scene.Normalize();
        SelectedCue = cue; DialogResult = true;
    });

    private void TryAction(Action action)
    {
        try { _error.Text = ""; action(); }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException)
        { _error.Text = error.Message; }
    }

    private void DisposePreview()
    {
        if (_preview.Child is IDisposable disposable) disposable.Dispose();
        _preview.Child = null;
    }

    private void RefreshPreview()
    {
        DisposePreview();
        if (_previewFactory is not null) { _preview.Child = _previewFactory(_scene.Copy()); return; }
        var canvas = new Canvas { Width = _scene.Width, Height = _scene.Height, Background = (Brush)new BrushConverter().ConvertFromString(_scene.Background)!, ClipToBounds = true };
        foreach (var layer in _scene.Layers.Where(l => l.Visible))
        {
            var visual = new Border { Width = layer.Width, Height = layer.Height, Opacity = layer.Opacity,
                BorderBrush = Brushes.LightSkyBlue, BorderThickness = new Thickness(4), Background = new SolidColorBrush(Color.FromArgb(100, 35, 65, 95)),
                RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(layer.Rotation) };
            if (layer.Source.Kind == CueKind.Image && layer.Source.FilePath is { } path && File.Exists(path))
            {
                try { var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(Path.GetFullPath(path)); bitmap.EndInit(); bitmap.Freeze(); visual.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform }; }
                catch (Exception error) when (error is IOException or NotSupportedException or ArgumentException) { visual.Child = Caption(layer); }
            }
            else visual.Child = Caption(layer);
            Canvas.SetLeft(visual, layer.X); Canvas.SetTop(visual, layer.Y); canvas.Children.Add(visual);
        }
        _preview.Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas };
    }

    private static TextBlock Caption(SceneLayer layer) => new() { Text = layer.Source.Kind is CueKind.Text or CueKind.Bible ? layer.Source.Body : layer.Name + "\n" + layer.Source.Kind,
        Foreground = Brushes.White, FontSize = 48, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12) };
}
