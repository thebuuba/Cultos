using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Core;
using static Culto.Desktop.Dialogs.TransitionEditorUi;

namespace Culto.Desktop.Dialogs;

public sealed partial class TransitionDialog
{
    private List<TransitionPreset> _presets = [];
    private ComboBox _presetPicker = null!;
    private ListBox _presetList = null!;
    private TextBox _presetName = null!;
    private Button _removePresetButton = null!;
    private TextBlock _presetFeedback = null!;
    private MoveSettingsEditor _moveIn = null!, _moveOut = null!;
    private Action<TransitionOptions> _loadOptions = null!;
    private TransitionOptions _currentOptions = new();
    private bool _loadingPresets;
    private string? _selectedPresetId;
    public IReadOnlyList<TransitionPreset> Presets => _presets.Select(p => p with { Options = p.Options.Normalize() }).ToArray();
    public string? ActivePresetId => _selectedPresetId;
    private void UpdateMoveDraft() => _draft.Move = new MoveOptions { In = _moveIn.Options, Out = _moveOut.Options };

    private void BuildPresetControls(Panel parent, IEnumerable<TransitionPreset>? presets, string? active)
    {
        _presets = (presets ?? []).Select(p => p with { Options = p.Options.Normalize() }).ToList();
        _selectedPresetId = _presets.Any(p => p.Id == active) ? active : null;

        var section = new StackPanel();
        var headerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _presetFeedback = Text("", 11.5, Muted);
        _presetFeedback.VerticalAlignment = VerticalAlignment.Center;
        _presetFeedback.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(_presetFeedback, Dock.Right);
        headerRow.Children.Add(_presetFeedback);
        headerRow.Children.Add(Text("Mis transiciones guardadas", 13, bold: true));
        section.Children.Add(headerRow);

        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _presetPicker = new ComboBox { Name = "TransitionPresets", SelectedValuePath = "Tag", Height = 34, MinHeight = 34, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(_presetPicker, "Seleccionar preset de transición");
        bar.Children.Add(_presetPicker);

        _presetName = new TextBox { Name = "TransitionPresetName", MaxLength = 80, Text = "Nueva transición", Height = 34, MinHeight = 34, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(10, 0, 10, 0), ToolTip = "Nombre del preset al guardar o crear uno nuevo" };
        System.Windows.Automation.AutomationProperties.SetName(_presetName, "Nombre de la transición");
        Grid.SetColumn(_presetName, 2);
        bar.Children.Add(_presetName);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var add = Button("+ Guardar como nuevo", "AddTransitionPreset", AddPreset);
        add.Height = 34; add.MinHeight = 34; add.Padding = new Thickness(11, 0, 11, 0);
        var duplicate = Button("Duplicar", "DuplicateTransitionPreset", () => { CommitPreset(); AddPreset(); });
        duplicate.Height = 34; duplicate.MinHeight = 34; duplicate.Padding = new Thickness(10, 0, 10, 0); duplicate.Margin = new Thickness(6, 0, 0, 0);
        _removePresetButton = Button("Eliminar", "RemoveTransitionPreset", RemovePreset);
        _removePresetButton.Height = 34; _removePresetButton.MinHeight = 34; _removePresetButton.Padding = new Thickness(11, 0, 11, 0); _removePresetButton.Margin = new Thickness(6, 0, 0, 0);
        actions.Children.Add(add); actions.Children.Add(duplicate); actions.Children.Add(_removePresetButton);
        Grid.SetColumn(actions, 3);
        bar.Children.Add(actions);

        // Kept hidden for backward compatibility with smoke tests referencing TransitionLibrary.
        _presetList = new ListBox { Name = "TransitionLibrary", SelectedValuePath = "Tag", Visibility = Visibility.Collapsed };
        _presetList.SelectionChanged += (_, _) => { if (!_loadingPresets) { _presetPicker.SelectedValue = _presetList.SelectedValue; SetActiveView(false); } };
        section.Children.Add(_presetList);
        section.Children.Add(bar);

        var card = Card(section, 14);
        card.Margin = new Thickness(0, 0, 0, 14);
        parent.Children.Add(card);

        RefreshPresetPicker();
    }

    private void RefreshPresetPicker()
    {
        _loadingPresets = true;
        try
        {
            _presetPicker.Items.Clear(); _presetList.Items.Clear();
            AddChoice("Principal (del sistema)", "", "Transición del sistema");
            foreach (var preset in _presets) AddChoice(preset.Name, preset.Id, $"{TransitionCatalog.ShortName(preset.Options.Kind)} · {preset.Options.DurationMilliseconds / 1000d:0.00} s");
            _presetPicker.SelectedValue = _selectedPresetId ?? ""; _presetList.SelectedValue = _selectedPresetId ?? "";
            _presetName.Text = _presets.FirstOrDefault(p => p.Id == _selectedPresetId)?.Name ?? "Nueva transición";
            if (_removePresetButton is not null)
            {
                bool canDelete = _selectedPresetId is not null;
                _removePresetButton.IsEnabled = canDelete;
                _removePresetButton.Background = canDelete ? Brush("#4A2028") : RaisedBg;
                _removePresetButton.Foreground = canDelete ? Brush("#FCA5A5") : Muted;
                _removePresetButton.ToolTip = canDelete
                    ? "Eliminar la transición guardada seleccionada"
                    : "Selecciona una transición guardada para eliminarla";
            }
        }
        finally { _loadingPresets = false; }
        void AddChoice(string title, string id, string detail)
        {
            _presetPicker.Items.Add(new ComboBoxItem { Content = title, Tag = id });
            var item = new ListBoxItem { Content = title, Tag = id };
            _presetList.Items.Add(item);
        }
    }

    private void CommitPreset()
    {
        var index = _presets.FindIndex(p => p.Id == _selectedPresetId);
        if (index < 0) { _currentOptions = Options; return; }
        _presets[index] = _presets[index] with { Name = string.IsNullOrWhiteSpace(_presetName.Text) ? _presets[index].Name : _presetName.Text.Trim(), Options = Options };
    }

    private void SelectPreset()
    {
        if (_loadingPresets) return;
        CommitPreset(); _selectedPresetId = _presetPicker.SelectedValue as string;
        if (_selectedPresetId == "") _selectedPresetId = null;
        var selected = _presets.FirstOrDefault(p => p.Id == _selectedPresetId);
        _presetName.Text = selected?.Name ?? "Nueva transición";
        if (_presetFeedback is not null) _presetFeedback.Visibility = Visibility.Collapsed;
        _loadOptions((selected?.Options ?? _currentOptions).Normalize());
        RefreshPresetPicker();
    }

    private void AddPreset()
    {
        var name = _presetName.Text.Trim(); if (string.IsNullOrEmpty(name)) name = "Nueva transición";
        var baseName = name; var suffix = 1;
        while (_presets.Any(p => p.Name == name)) { name = baseName + (suffix == 1 ? " (copia)" : $" (copia {suffix})"); suffix++; }
        var preset = new TransitionPreset { Name = name, Options = Options };
        _presets.Add(preset); _selectedPresetId = preset.Id;
        if (_presetFeedback is not null)
        {
            _presetFeedback.Text = $"Guardada «{preset.Name}» en la lista.";
            _presetFeedback.Visibility = Visibility.Visible;
        }
        SetActiveView(false); RefreshPresetPicker(); RefreshRoutingUi(); RefreshVisuals();
    }

    private void RemovePreset()
    {
        var removed = _presets.FirstOrDefault(p => p.Id == _selectedPresetId);
        _presets.RemoveAll(p => p.Id == _selectedPresetId);
        _selectedPresetId = null; _currentOptions = Options;
        if (_presetFeedback is not null && removed is not null)
        {
            _presetFeedback.Text = $"Transición «{removed.Name}» eliminada. Pulsa Guardar para confirmar.";
            _presetFeedback.Visibility = Visibility.Visible;
        }
        RefreshPresetPicker(); RefreshRoutingUi(); RefreshVisuals();
    }
}
