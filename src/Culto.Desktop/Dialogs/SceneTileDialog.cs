using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;
using Microsoft.Win32;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed class SceneTileDialog : Window
{
    private readonly SceneTile _original;
    private readonly TextBox _label, _color;
    private readonly TextBox _programTheme, _programPurpose, _programThemeText, _programPurposeText;
    private readonly StackPanel _programFields;
    private readonly List<string> _imagePages = [];
    private readonly StackPanel _imageGalleryFields;
    private readonly ListBox _imageGalleryList;
    private readonly TextBlock _imageGalleryCount;
    private readonly Button _imageMoveUp, _imageMoveDown, _imageRemove, _imageClear;
    private bool _syncingImageGallery;
    private readonly Guid _programCueId;
    private readonly ComboBox _action, _content;
    private readonly ComboBox _transition;
    private readonly Border _preview;
    private readonly Button _browse;
    private readonly TextBlock _error;
    private readonly Cue[] _sources;
    private string? _imageData;
    private Cue? _fileCue;
    private readonly Func<SceneComposition, FrameworkElement>? _scenePreviewFactory;
    private readonly string? _logoPath;
    public SceneTile? Result { get; private set; }

    public SceneTileDialog(SceneTile? scene, IEnumerable<Cue> sources, IEnumerable<TransitionPreset>? transitions = null,
        Func<SceneComposition, FrameworkElement>? scenePreviewFactory = null, string? logoPath = null)
    {
        _scenePreviewFactory = scenePreviewFactory;
        _logoPath = logoPath;
        _original = scene ?? new SceneTile();
        _imageData = _original.ImageData;
        _fileCue = _original.Cue?.Copy();
        _programCueId = _original.Cue?.Id ?? Guid.NewGuid();
        if (_original.Action == "image" && _original.Cue is { } initialImageCue)
        {
            if (initialImageCue.ImagePages is { Count: > 0 } pages)
                _imagePages.AddRange(pages.Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => path.Trim()));
            else if (initialImageCue.Kind == CueKind.Image && !string.IsNullOrWhiteSpace(initialImageCue.FilePath))
                _imagePages.Add(initialImageCue.FilePath.Trim());
        }
        _sources = sources.DistinctBy(c => c.Id).ToArray();
        ConfigureTheme();
        Title = scene is null ? "Añadir escena" : "Editar escena";
        Width = Math.Min(980, SystemParameters.WorkArea.Width - 48);
        Height = Math.Min(800, SystemParameters.WorkArea.Height - 48);
        MinWidth = Math.Min(760, Width); MinHeight = Math.Min(600, Height);
        MaxHeight = SystemParameters.WorkArea.Height - 24;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = CanvasBg; Foreground = TextInk;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = root;
        var header = new StackPanel { Margin = new Thickness(28, 24, 28, 0) };
        header.Children.Add(Text(Title, 27, bold: true));
        root.Children.Add(header);

        var body = new Grid { Margin = new Thickness(28, 22, 28, 24) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1); root.Children.Add(scroll);

        var appearance = new StackPanel();
        appearance.Children.Add(Text("Vista previa del botón", 17, bold: true));
        _preview = new Border { Name = "ScenePreview", Width = 144, Height = 144, Padding = new Thickness(12),
            CornerRadius = new CornerRadius(24), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 22) };
        appearance.Children.Add(_preview);
        var artwork = new WrapPanel(); appearance.Children.Add(artwork);
        var chooseArtwork = Button("Cambiar imagen…", "SceneArtwork", ChooseArtwork);
        chooseArtwork.Margin = new Thickness(0, 0, 8, 8); artwork.Children.Add(chooseArtwork);
        var removeArtwork = Button("Quitar", "RemoveSceneArtwork", () => { _imageData = null; UpdatePreview(); });
        removeArtwork.Margin = new Thickness(0, 0, 0, 8); artwork.Children.Add(removeArtwork);
        chooseArtwork.ToolTip = "Imagen del botón; no cambia el contenido proyectado";
        _color = new TextBox { Name = "SceneColor", Text = _original.Color, MaxLength = 7 };
        DialogUi.Label(appearance, "Color del botón · #RRGGBB", _color); appearance.Children.Add(_color);
        var colors = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; appearance.Children.Add(colors);
        foreach (var color in new[] { "#FFFFFF", "#F2FAF6", "#E3F2FD", "#E6F1FE", "#EAEFFF", "#FFF4DF", "#FFEDE4", "#FFF1F3", "#F3E8FF", "#161B24" })
        {
            var swatch = Button("", "", () => _color.Text = color);
            swatch.Width = 36; swatch.Height = 36; swatch.MinHeight = 36; swatch.Padding = new Thickness(0);
            swatch.Background = SceneTileVisual.Background(color); swatch.BorderBrush = LineBorder;
            swatch.ToolTip = color; swatch.Margin = new Thickness(0, 0, 10, 10);
            AutomationProperties.SetName(swatch, "Color " + color); colors.Children.Add(swatch);
        }
        var previewCard = Card(appearance, 20); previewCard.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(previewCard);

        var settings = new StackPanel(); Grid.SetColumn(settings, 2); body.Children.Add(settings);
        var contentFields = new StackPanel();
        contentFields.Children.Add(Text("Contenido de la escena", 17, bold: true));
        _label = new TextBox { Name = "SceneLabel", Text = _original.Label, MaxLength = 80 };
        DialogUi.Label(contentFields, "Nombre del botón (opcional)", _label); contentFields.Children.Add(_label);
        _action = new ComboBox { Name = "SceneAction", SelectedValuePath = "Tag" };
        foreach (var (id, title) in new[] { ("logo", "Mostrar logo"), ("logos-variados", "Logos variados"), ("blackout", "Fondo negro / restaurar"),
            ("image", "Proyectar imagen"), ("video", "Reproducir video"), ("audio", "Reproducir audio"),
            ("powerpoint", "Proyectar PowerPoint"), ("youtube", "YouTube"), ("browser", "Navegador"),
            ("scene", "Escena por capas"), ("program", "Título del programa · Tema y propósito"), ("cue", "Contenido guardado") })
            _action.Items.Add(new ComboBoxItem { Tag = id, Content = title });
        _action.SelectedValue = _original.Action;
        DialogUi.Label(contentFields, "Acción", _action); contentFields.Children.Add(_action);
        _content = new ComboBox { Name = "SceneContent" };
        DialogUi.Label(contentFields, "Contenido", _content); contentFields.Children.Add(_content);
        _browse = Button("Elegir archivo…", "ChooseSceneContent", ChooseContent);
        _browse.HorizontalAlignment = HorizontalAlignment.Stretch; _browse.Margin = new Thickness(0, 12, 0, 10);
        contentFields.Children.Add(_browse);
        _imageGalleryFields = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var galleryHeader = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        galleryHeader.ColumnDefinitions.Add(new ColumnDefinition());
        galleryHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        galleryHeader.Children.Add(Text("Imágenes de la escena", 13, Muted, bold: true));
        _imageGalleryCount = Text("", 12, PrimaryText, bold: true);
        Grid.SetColumn(_imageGalleryCount, 1);
        galleryHeader.Children.Add(_imageGalleryCount);
        _imageGalleryFields.Children.Add(galleryHeader);
        _imageGalleryList = new ListBox
        {
            Name = "SceneImageGallery",
            MinHeight = 96,
            MaxHeight = 190,
            Background = InputBg,
            Foreground = TextInk,
            BorderBrush = LineBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4)
        };
        AutomationProperties.SetName(_imageGalleryList, "Imágenes de la escena");
        _imageGalleryList.SelectionChanged += (_, _) => UpdateImageGalleryButtons();
        _imageGalleryFields.Children.Add(_imageGalleryList);
        var galleryActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var addImages = Button("+ Añadir imágenes…", "AddSceneImages", ChooseMultiImages, primary: true);
        addImages.Margin = new Thickness(0, 0, 8, 6);
        galleryActions.Children.Add(addImages);
        _imageMoveUp = Button("↑", "MoveSceneImageUp", () => MoveSelectedImage(-1));
        _imageMoveUp.MinWidth = 38; _imageMoveUp.Padding = new Thickness(10, 6, 10, 6);
        _imageMoveUp.Margin = new Thickness(0, 0, 6, 6); _imageMoveUp.ToolTip = "Subir imagen";
        AutomationProperties.SetName(_imageMoveUp, "Subir imagen seleccionada");
        galleryActions.Children.Add(_imageMoveUp);
        _imageMoveDown = Button("↓", "MoveSceneImageDown", () => MoveSelectedImage(1));
        _imageMoveDown.MinWidth = 38; _imageMoveDown.Padding = new Thickness(10, 6, 10, 6);
        _imageMoveDown.Margin = new Thickness(0, 0, 6, 6); _imageMoveDown.ToolTip = "Bajar imagen";
        AutomationProperties.SetName(_imageMoveDown, "Bajar imagen seleccionada");
        galleryActions.Children.Add(_imageMoveDown);
        _imageRemove = Button("Quitar", "RemoveSceneImage", RemoveSelectedImage);
        _imageRemove.Margin = new Thickness(0, 0, 6, 6);
        galleryActions.Children.Add(_imageRemove);
        _imageClear = Button("Vaciar", "ClearSceneImages", ClearImages);
        _imageClear.Margin = new Thickness(0, 0, 0, 6);
        galleryActions.Children.Add(_imageClear);
        _imageGalleryFields.Children.Add(galleryActions);
        contentFields.Children.Add(_imageGalleryFields);
        _programFields = new StackPanel();
        _programTheme = new TextBox { Name = "ProgramTheme", Text = _original.Cue?.ProgramTitle?.ThemeImagePath ?? "", IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        _programPurpose = new TextBox { Name = "ProgramPurpose", Text = _original.Cue?.ProgramTitle?.PurposeImagePath ?? "", IsReadOnly = true, TextWrapping = TextWrapping.Wrap };
        _programThemeText = new TextBox { Name = "ProgramThemeText", Text = _original.Cue?.ProgramTitle?.ThemeText ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76 };
        _programPurposeText = new TextBox { Name = "ProgramPurposeText", Text = _original.Cue?.ProgramTitle?.PurposeText ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76 };
        DialogUi.Label(_programFields, "1 · Texto del tema (si no usas imagen)", _programThemeText); _programFields.Children.Add(_programThemeText);
        DialogUi.Label(_programFields, "1 · Imagen del tema", _programTheme); _programFields.Children.Add(_programTheme);
        _programFields.Children.Add(Button("Elegir imagen del tema…", "ChooseProgramTheme", () => ChooseProgramImage(_programTheme)));
        _programFields.Children.Add(Button("Usar solo texto del tema", "ClearProgramTheme", () => _programTheme.Clear()));
        DialogUi.Label(_programFields, "2 · Texto del propósito (si no usas imagen)", _programPurposeText); _programFields.Children.Add(_programPurposeText);
        DialogUi.Label(_programFields, "2 · Imagen del propósito", _programPurpose); _programFields.Children.Add(_programPurpose);
        _programFields.Children.Add(Button("Elegir imagen del propósito…", "ChooseProgramPurpose", () => ChooseProgramImage(_programPurpose)));
        _programFields.Children.Add(Button("Usar solo texto del propósito", "ClearProgramPurpose", () => _programPurpose.Clear()));
        contentFields.Children.Add(_programFields);
        settings.Children.Add(Card(contentFields, 20));

        var transitionFields = new StackPanel();
        transitionFields.Children.Add(Text("Transición", 17, bold: true));
        _transition = new ComboBox { Name = "SceneTransitionPreset", SelectedValuePath = "Tag" };
        var tileCategory = TransitionRouting.CategoryForSceneAction(_original.Action, _original.Cue);
        var inheritText = tileCategory == TransitionRuleCategory.System
            ? "Usar transición del sistema"
            : $"Automático · usar regla de {TransitionRouting.CategoryLabel(tileCategory)}";
        _transition.Items.Add(new ComboBoxItem { Content = inheritText, Tag = "" });
        foreach (var preset in transitions ?? []) _transition.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Id });
        _transition.SelectedValue = _transition.Items.OfType<ComboBoxItem>().Any(i => i.Tag as string == _original.TransitionPresetId) ? _original.TransitionPresetId : "";
        DialogUi.Label(transitionFields, "Al mostrar esta escena", _transition); transitionFields.Children.Add(_transition);
        var transitionCard = Card(transitionFields, 20); transitionCard.Margin = new Thickness(0, 16, 0, 0);
        settings.Children.Add(transitionCard);

        var footer = new Grid { Margin = new Thickness(24, 16, 24, 16) };
        footer.ColumnDefinitions.Add(new ColumnDefinition()); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _error = Text("", 12, Brush("#F3C779")); _error.Margin = new Thickness(0, 0, 16, 0);
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Polite);
        footer.Children.Add(_error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = Button("Cancelar", "CancelScene", () => DialogResult = false); cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 10, 0); actions.Children.Add(cancel);
        var save = Button("Guardar escena", "SaveScene", Save, true); save.IsDefault = true; actions.Children.Add(save);
        Grid.SetColumn(actions, 1); footer.Children.Add(actions);
        var footerHost = new Border { Background = PanelBg, BorderBrush = LineBorder,
            BorderThickness = new Thickness(0, 1, 0, 0), Child = footer };
        Grid.SetRow(footerHost, 2); root.Children.Add(footerHost);
        _action.SelectionChanged += (_, _) =>
        {
            _error.Text = "";
            _fileCue = null;
            if (SelectedAction != "image") _imagePages.Clear();
            FillContent(); UpdatePreview();
        };
        _content.SelectionChanged += (_, _) =>
        {
            _error.Text = "";
            if (SelectedAction == "image" && !_syncingImageGallery)
            {
                if (SelectedCue is { Kind: CueKind.Image, FilePath: { Length: > 0 } path })
                {
                    if (_imagePages.Count <= 1) { _imagePages.Clear(); _imagePages.Add(path); }
                    else if (!_imagePages.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)))
                        _imagePages.Add(path);
                }
                else if (SelectedCue is null && _imagePages.Count <= 1)
                {
                    _imagePages.Clear();
                }
                RefreshImageGallery();
            }
            UpdatePreview();
        };
        _label.TextChanged += (_, _) => UpdatePreview(); _color.TextChanged += (_, _) => UpdatePreview();
        foreach (var field in new[] { _programTheme, _programPurpose, _programThemeText, _programPurposeText })
            field.TextChanged += (_, _) => { _error.Text = ""; UpdatePreview(); };
        FillContent(); UpdatePreview();
        Loaded += (_, _) => { _label.Focus(); _label.SelectAll(); };
    }

    private void ConfigureTheme()
    {
        Style = (Style)Application.Current.FindResource(typeof(Window));
        Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/CultoStudio;component/Dialogs/TransitionEditorTheme.xaml", UriKind.Relative) });
        Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/CultoStudio;component/Dialogs/SceneTileDialogTheme.xaml", UriKind.Relative) });
        foreach (var type in new[] { typeof(TextBox), typeof(ComboBox) })
        {
            var style = new Style(type, (Style)Application.Current.FindResource(type));
            style.Setters.Add(new Setter(Control.BackgroundProperty, type == typeof(TextBox) ? InputBg : RaisedBg));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextInk));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, LineBorder));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 40d));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13d));
            var focus = new Trigger { Property = IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BackgroundProperty, type == typeof(TextBox) ? InputBg : RaisedBg));
            focus.Setters.Add(new Setter(Control.ForegroundProperty, TextInk));
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, Primary));
            style.Triggers.Add(focus);
            if (type == typeof(TextBox))
            {
                style.Setters.Add(new Setter(TextBox.CaretBrushProperty, Primary));
                style.Setters.Add(new Setter(TextBox.SelectionBrushProperty, Primary));
                style.Setters.Add(new Setter(TextBox.SelectionTextBrushProperty, Brushes.White));
            }
            else
            {
                style.Setters.Add(new Setter(Control.TemplateProperty, FindResource("SceneEditorComboTemplate")));
                style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, FindResource("SceneEditorOption")));
            }
            Resources[type] = style;
        }
    }

    private string SelectedAction => _action.SelectedValue as string ?? "image";
    private Cue? SelectedCue => (_content.SelectedItem as ComboBoxItem)?.Tag as Cue;
    private bool Matches(Cue cue) => SelectedAction switch
    {
        "image" => cue.Kind == CueKind.Image, "video" => cue.Kind == CueKind.Video, "audio" => cue.Kind == CueKind.Audio,
        "browser" => cue.Kind == CueKind.BrowserSource, "youtube" => cue.Kind == CueKind.WindowCapture,
        "scene" => cue.Kind == CueKind.Scene, "powerpoint" => cue.Kind == CueKind.PowerPoint,
        "cue" => cue.Kind != CueKind.Note, _ => false
    };
    private void FillContent()
    {
        _content.Items.Clear();
        _content.Items.Add(new ComboBoxItem { Content = SelectedAction == "program" ? "Tema → Propósito (dos pantallas)" : SelectedAction == "powerpoint"
            ? "Volver al PowerPoint iniciado en Luxon" : "Usar la selección actual del equipo" });
        foreach (var cue in (_fileCue is null ? _sources : new[] { _fileCue }.Concat(_sources)).Where(Matches).DistinctBy(c => c.Id))
            _content.Items.Add(new ComboBoxItem { Content = cue.Title, Tag = cue });
        _content.SelectedItem = _content.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as Cue)?.Id == _fileCue?.Id && i.Tag is not null)
            ?? _content.Items[0];
        _content.IsEnabled = SelectedAction is not ("logo" or "logos-variados" or "blackout" or "program");
        _programFields.Visibility = SelectedAction == "program" ? Visibility.Visible : Visibility.Collapsed;
        _imageGalleryFields.Visibility = SelectedAction == "image" ? Visibility.Visible : Visibility.Collapsed;
        _browse.Visibility = SelectedAction is "program" or "image" ? Visibility.Collapsed : Visibility.Visible;
        _browse.IsEnabled = SelectedAction is not ("logo" or "logos-variados" or "blackout" or "youtube");
        _browse.Content = SelectedAction switch { "scene" => "Editar capas…", "browser" => "Crear navegador…",
            "powerpoint" => "Elegir presentación…", _ => "Elegir archivo…" };
        _content.ToolTip = SelectedAction switch
        {
            "powerpoint" => "Sin archivo fijo, retoma la presentación y su diapositiva actual",
            "image" => "Puedes elegir una imagen guardada o añadir varias en la lista de abajo",
            _ => null
        };
        if (SelectedAction == "image") RefreshImageGallery();
    }
    private Cue? BuildDraftCue()
    {
        if (SelectedAction == "program")
        {
            return new Cue
            {
                Id = _programCueId,
                Kind = string.IsNullOrWhiteSpace(_programTheme.Text) ? CueKind.Text : CueKind.Image,
                Title = string.IsNullOrWhiteSpace(_label.Text) ? "Título del programa" : _label.Text.Trim(),
                FilePath = string.IsNullOrWhiteSpace(_programTheme.Text) ? null : _programTheme.Text.Trim(),
                Body = string.IsNullOrWhiteSpace(_programTheme.Text) ? _programThemeText.Text.Trim() : "",
                ProgramTitle = new(_programTheme.Text.Trim(), _programPurpose.Text.Trim(), _programThemeText.Text.Trim(), _programPurposeText.Text.Trim())
            };
        }
        if (SelectedAction == "image" && _imagePages.Count > 0)
        {
            var first = _imagePages[0];
            var cueId = _original.Cue?.Kind == CueKind.Image ? _original.Cue.Id : _fileCue?.Id ?? Guid.NewGuid();
            var title = string.IsNullOrWhiteSpace(_label.Text) ? Path.GetFileNameWithoutExtension(first) : _label.Text.Trim();
            return new Cue
            {
                Id = cueId,
                Kind = CueKind.Image,
                Title = title,
                FilePath = first,
                ImagePages = _imagePages.Count > 1 ? [.. _imagePages] : null
            };
        }
        return SelectedCue?.Copy();
    }
    private SceneTile Draft() => _original with { Label = SelectedAction == "program" && string.IsNullOrWhiteSpace(_label.Text) ? "Título del programa" : _label.Text.Trim(), Action = SelectedAction, Color = _color.Text.Trim(),
        ImageData = _imageData, Cue = BuildDraftCue(),
        TransitionPresetId = _transition.SelectedValue as string is { Length: > 0 } id ? id : null };
    private void UpdatePreview()
    {
        var scene = Draft();
        _preview.Background = SceneTileVisual.Background(scene.Color);
        System.Windows.Documents.TextElement.SetForeground(_preview, SceneTileVisual.Ink(scene.Color));
        _preview.Child = SceneTileVisual.Content(scene);
    }
    private void ChooseArtwork()
    {
        var dialog = new OpenFileDialog { Title = "Imagen del botón", Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
        if (dialog.ShowDialog(this) != true) return;
        try { _imageData = SceneArtwork.Import(dialog.FileName); _error.Text = ""; UpdatePreview(); }
        catch (Exception error) { _error.Text = "No se pudo abrir la imagen: " + error.Message; }
    }
    private void RefreshImageGallery(int? selectIndex = null)
    {
        var previousIndex = selectIndex ?? _imageGalleryList.SelectedIndex;
        _imageGalleryList.Items.Clear();
        for (var i = 0; i < _imagePages.Count; i++)
        {
            var path = _imagePages[i];
            var fileName = Path.GetFileName(path);
            var label = string.IsNullOrWhiteSpace(fileName) ? path : fileName;
            _imageGalleryList.Items.Add(new ListBoxItem
            {
                Content = $"{i + 1} · {label}",
                Tag = path,
                ToolTip = path,
                Foreground = File.Exists(path) ? TextInk : Brush("#FCA5A5"),
                Padding = new Thickness(8, 5, 8, 5)
            });
        }
        if (_imagePages.Count > 0)
            _imageGalleryList.SelectedIndex = Math.Clamp(previousIndex < 0 ? 0 : previousIndex, 0, _imagePages.Count - 1);
        _imageGalleryCount.Text = _imagePages.Count switch
        {
            0 => "Opcional · usa la imagen elegida al momento",
            1 => "1 imagen",
            _ => $"{_imagePages.Count} imágenes · navega con flechas"
        };
        UpdateImageGalleryButtons();
    }
    private void UpdateImageGalleryButtons()
    {
        var idx = _imageGalleryList.SelectedIndex;
        _imageMoveUp.IsEnabled = idx > 0;
        _imageMoveDown.IsEnabled = idx >= 0 && idx < _imagePages.Count - 1;
        _imageRemove.IsEnabled = idx >= 0 && idx < _imagePages.Count;
        _imageClear.IsEnabled = _imagePages.Count > 0;
    }
    private void ChooseMultiImages()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Añadir imágenes a la escena",
            Filter = MediaLibrary.ImageFileFilter,
            Multiselect = true,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true || dialog.FileNames.Length == 0) return;
        var firstAddedIndex = _imagePages.Count;
        foreach (var file in dialog.FileNames)
        {
            if (string.IsNullOrWhiteSpace(file)) continue;
            var full = Path.GetFullPath(file);
            _imagePages.Add(full);
            if (_fileCue is null)
            {
                try { _fileCue = MediaLibrary.FromFile(full); }
                catch { }
            }
        }
        if (_label.Text == "Nueva escena" && _imagePages.Count > 0)
            _label.Text = Path.GetFileNameWithoutExtension(_imagePages[0]);
        RefreshImageGallery(Math.Min(firstAddedIndex, Math.Max(0, _imagePages.Count - 1)));
        UpdatePreview();
        _error.Text = "";
    }
    private void MoveSelectedImage(int delta)
    {
        var idx = _imageGalleryList.SelectedIndex;
        var target = idx + delta;
        if (idx < 0 || target < 0 || target >= _imagePages.Count) return;
        (_imagePages[idx], _imagePages[target]) = (_imagePages[target], _imagePages[idx]);
        RefreshImageGallery(target);
        UpdatePreview();
    }
    private void RemoveSelectedImage()
    {
        var idx = _imageGalleryList.SelectedIndex;
        if (idx < 0 || idx >= _imagePages.Count) return;
        _imagePages.RemoveAt(idx);
        if (_imagePages.Count == 0)
        {
            _syncingImageGallery = true;
            try { _content.SelectedIndex = 0; }
            finally { _syncingImageGallery = false; }
        }
        RefreshImageGallery(Math.Min(idx, Math.Max(0, _imagePages.Count - 1)));
        UpdatePreview();
    }
    private void ClearImages()
    {
        _imagePages.Clear();
        _fileCue = null;
        _syncingImageGallery = true;
        try { _content.SelectedIndex = 0; }
        finally { _syncingImageGallery = false; }
        RefreshImageGallery();
        UpdatePreview();
    }
    private void ChooseProgramImage(TextBox target)
    {
        var dialog = new OpenFileDialog { Title = target == _programTheme ? "Imagen del tema" : "Imagen del propósito",
            Filter = MediaLibrary.ImageFileFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        target.Text = dialog.FileName;
        _error.Text = "";
    }
    private void ChooseContent()
    {
        if (SelectedAction is "logo" or "logos-variados" or "blackout") { _error.Text = "Esta acción no necesita un archivo. Usa Imagen del botón para personalizarla."; return; }
        if (SelectedAction == "scene")
        {
            var editor = new SceneLayersDialog(SelectedCue, _sources, _scenePreviewFactory, _logoPath) { Owner = this };
            if (editor.ShowDialog() != true || editor.SelectedCue is not { } cue) return;
            _fileCue = cue;
        }
        else if (SelectedAction == "browser")
        {
            var editor = new BrowserSourceDialog(SelectedCue) { Owner = this };
            if (editor.ShowDialog() != true || editor.SelectedCue is not { } cue) return;
            _fileCue = cue;
        }
        else
        {
            var dialog = new OpenFileDialog { Title = "Contenido de la escena", Filter = SelectedAction switch
            {
                "image" => MediaLibrary.ImageFileFilter, "video" => MediaLibrary.VideoFileFilter,
                "audio" => MediaLibrary.AudioFileFilter,
                "powerpoint" => "PowerPoint|*.pptx;*.ppt;*.ppsx;*.pps",
                _ => MediaLibrary.FileFilter
            } };
            if (SelectedAction == "youtube") { _error.Text = "Elige una ventana de YouTube detectada en la lista."; return; }
            if (dialog.ShowDialog(this) != true) return;
            try { _fileCue = MediaLibrary.FromFile(dialog.FileName); }
            catch (Exception error) { _error.Text = error.Message; return; }
        }
        if (_label.Text == "Nueva escena") _label.Text = _fileCue.Title;
        FillContent(); UpdatePreview(); _error.Text = "";
    }
    private void Save()
    {
        if (SelectedAction == "program" && (!ProgramPageReady(_programTheme, _programThemeText) || !ProgramPageReady(_programPurpose, _programPurposeText)))
        { _error.Text = "Escribe el tema y el propósito o elige imágenes disponibles para ambas pantallas."; return; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(_color.Text.Trim(), "^#[0-9a-fA-F]{6}$"))
        { _error.Text = "Escribe un color como #24B27E."; return; }
        if (SelectedAction == "image" && _imagePages.Any(path => !File.Exists(path)))
        {
            var missing = _imagePages.First(path => !File.Exists(path));
            _error.Text = "No se encuentra la imagen «" + Path.GetFileName(missing) + "». Quítala o vuelve a elegirla.";
            return;
        }
        if (SelectedCue is null && SelectedAction is "cue" or "audio" or "scene")
        { _error.Text = "Elige el contenido que quieres proyectar."; return; }
        if (SelectedCue?.FilePath is { } path && !File.Exists(path)) { _error.Text = "No se encuentra el archivo de esta escena."; return; }
        Result = Draft(); DialogResult = true;
    }

    private static bool ProgramPageReady(TextBox image, TextBox text) => string.IsNullOrWhiteSpace(image.Text)
        ? !string.IsNullOrWhiteSpace(text.Text) : File.Exists(image.Text.Trim());
}
