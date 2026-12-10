using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Culto.Core;
using Culto.Desktop.Services;

namespace Culto.Desktop.Dialogs;

public static class DialogUi
{
    public static StackPanel Panel(Window window, string title, string? description = null)
    {
        window.Style = (Style)Application.Current.FindResource(typeof(Window));
        window.Title = title; window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.SizeToContent = SizeToContent.Height; window.Width = 520; window.MinWidth = 420;
        window.MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 48);
        window.MaxWidth = Math.Max(420, SystemParameters.WorkArea.Width - 48);
        window.ResizeMode = ResizeMode.CanResize;
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 23, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        if (!string.IsNullOrWhiteSpace(description))
            panel.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16), Style = (Style)window.FindResource("MutedText") });
        window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        return panel;
    }
    public static void Label(Panel panel, string text, Control? target = null)
    {
        var label = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 5) };
        panel.Children.Add(label);
        if (target is not null) { AutomationProperties.SetName(target, text); AutomationProperties.SetLabeledBy(target, label); }
    }
    public static WrapPanel Actions(Panel panel)
    {
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        panel.Children.Add(row); return row;
    }
    public static Border Card(UIElement child) => new()
    {
        Background = (Brush)Application.Current.FindResource("PanelBrush"),
        BorderBrush = (Brush)Application.Current.FindResource("PanelBorderBrush"), BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Application.Current.FindResource("PanelRadius"), Padding = new Thickness(18), Child = child
    };
    public static Button Button(string text, Action action, bool primary = false)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 12, 0, 0), MinHeight = 40 };
        if (primary) button.Style = (Style)Application.Current.FindResource("PrimaryButton");
        button.Click += (_, _) => action(); return button;
    }
}

public sealed class PromptDialog : Window
{
    private readonly TextBox _text;
    public string Value => _text.Text.Trim();
    private PromptDialog(string title, string label, string value, bool allowEmpty)
    {
        var panel = DialogUi.Panel(this, title, label);
        _text = new TextBox { Text = value };
        AutomationProperties.SetName(_text, label);
        panel.Children.Add(_text);
        var actions = DialogUi.Actions(panel);
        var cancel = DialogUi.Button("Cancelar", () => DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(cancel);
        var accept = DialogUi.Button("Aceptar", () => { if (allowEmpty || Value.Length > 0) DialogResult = true; }, true); accept.IsDefault = true; accept.Margin = new Thickness(0); actions.Children.Add(accept);
        Loaded += (_, _) => { _text.Focus(); _text.SelectAll(); };
    }
    public static string? Ask(Window owner, string title, string label, string value, bool allowEmpty = false)
    { var dialog = new PromptDialog(title, label, value, allowEmpty) { Owner = owner }; return dialog.ShowDialog() == true ? dialog.Value : null; }
}

public sealed class CueEditDialog : Window
{
    private readonly TextBox _title, _number, _body;
    public string CueTitle => _title.Text.Trim();
    public int? HymnNumber => int.TryParse(_number.Text, out var number) && number > 0 ? number : null;
    public string Body => _body.Text;
    public CueEditDialog(Cue cue)
    {
        var privateNote = cue.Kind == CueKind.Note;
        var panel = DialogUi.Panel(this, privateNote ? "Nota privada del culto" : "Editar contenido");
        _title = new TextBox { Text = cue.Title }; _number = new TextBox { Text = cue.HymnNumber?.ToString() ?? "" };
        _title.ToolTip = privateNote ? "No se proyecta" : "Los cambios de biblioteca no alteran elementos ya añadidos al orden.";
        var fields = new Grid(); fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) }); fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var titleField = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; DialogUi.Label(titleField, "Título", _title); titleField.Children.Add(_title); fields.Children.Add(titleField);
        if (privateNote) { fields.ColumnDefinitions[1].Width = new GridLength(0); titleField.Margin = new Thickness(0); }
        else
        {
            var numberField = new StackPanel(); DialogUi.Label(numberField, "N.º de himno (opcional)", _number); numberField.Children.Add(_number); Grid.SetColumn(numberField, 1); fields.Children.Add(numberField);
        }
        panel.Children.Add(fields);
        _body = new TextBox { Text = cue.Body, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
        if (cue.Kind is CueKind.Text or CueKind.Note) { DialogUi.Label(panel, privateNote ? "Nota privada" : "Texto para proyectar", _body); panel.Children.Add(_body); }
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("AmberBrush"), Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed }; panel.Children.Add(error);
        var actions = DialogUi.Actions(panel);
        var cancel = DialogUi.Button("Cancelar", () => DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(cancel);
        var save = DialogUi.Button("Guardar cambios", () =>
        {
            if (CueTitle.Length == 0) { error.Visibility = Visibility.Visible; error.Text = "Escribe un título."; _title.Focus(); return; }
            if (!privateNote && _number.Text.Trim().Length > 0 && HymnNumber is null) { error.Visibility = Visibility.Visible; error.Text = "El número debe ser un entero positivo."; _number.Focus(); return; }
            DialogResult = true;
        }, true); save.Margin = new Thickness(0); actions.Children.Add(save);
        Loaded += (_, _) => { _title.Focus(); _title.SelectAll(); };
    }
}

public sealed class DisplayDialog : Window
{
    private readonly ComboBox _screens;
    public DisplayInfo? SelectedDisplay => _screens.SelectedItem as DisplayInfo;
    public bool CloseOutput { get; private set; }
    public DisplayDialog(IReadOnlyList<DisplayInfo> displays, string? selectedDevice, bool capture = false)
    {
        var panel = DialogUi.Panel(this, capture ? "Capturar pantalla" : "Pantalla de la iglesia",
            capture ? "La consola se minimizará durante 1,5 segundos para tomar la captura."
                : displays.Count == 0 ? "Sin pantalla externa disponible" : null);
        _screens = new ComboBox { ItemsSource = displays, DisplayMemberPath = "Label", Margin = new Thickness(0, 0, 0, 12) };
        _screens.SelectedItem = displays.FirstOrDefault(d => d.DeviceName == selectedDevice) ?? displays.FirstOrDefault(d => !d.IsPrimary) ?? displays.FirstOrDefault();
        DialogUi.Label(panel, "Pantalla de salida", _screens);
        panel.Children.Add(_screens);
        var actions = DialogUi.Actions(panel);
        if (!capture)
        {
            var close = DialogUi.Button("Cerrar salida actual", () => { CloseOutput = true; DialogResult = true; }); close.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(close);
        }
        var cancel = DialogUi.Button("Cancelar", () => DialogResult = false); cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(cancel);
        var open = DialogUi.Button(capture ? "Tomar captura" : "Abrir salida", () => { if (SelectedDisplay is not null) DialogResult = true; }, true); open.IsDefault = true; open.IsEnabled = SelectedDisplay is not null; open.Margin = new Thickness(0, 0, 0, 8); actions.Children.Add(open);
    }
}

public sealed class DarkMessageDialog : Window
{
    private DarkMessageDialog(Window? owner, string title, string message, string confirmLabel, bool showCancel, bool destructive)
    {
        if (owner is not null && owner.IsLoaded) Owner = owner;
        var panel = DialogUi.Panel(this, title);
        panel.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("TextBrush"),
            FontSize = 13.5,
            LineHeight = 20,
            Margin = new Thickness(0, 2, 0, 4)
        });
        var actions = DialogUi.Actions(panel);
        if (showCancel)
        {
            var cancel = DialogUi.Button("Cancelar", () => DialogResult = false);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetName(cancel, "Cancelar");
            actions.Children.Add(cancel);
        }
        var confirm = DialogUi.Button(confirmLabel, () => DialogResult = true, primary: !destructive);
        confirm.IsDefault = !destructive;
        if (!showCancel) confirm.IsCancel = true;
        confirm.Margin = new Thickness(0);
        if (destructive)
        {
            confirm.Background = (Brush)FindResource("DangerSurfaceBrush");
            confirm.BorderBrush = (Brush)FindResource("DangerBrush");
            confirm.BorderThickness = new Thickness(1);
            confirm.Foreground = (Brush)FindResource("DangerTextBrush");
        }
        AutomationProperties.SetName(confirm, confirmLabel);
        actions.Children.Add(confirm);
    }

    public static void Show(Window? owner, string title, string message)
    {
        var dialog = new DarkMessageDialog(owner, title, message, "Aceptar", showCancel: false, destructive: false);
        dialog.ShowDialog();
    }

    public static bool Confirm(Window? owner, string title, string message, string confirmLabel = "Eliminar", bool destructive = false)
    {
        var dialog = new DarkMessageDialog(owner, title, message, confirmLabel, showCancel: true, destructive: destructive);
        return dialog.ShowDialog() == true;
    }
}
