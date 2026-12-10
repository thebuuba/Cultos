using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Culto.Desktop.Dialogs;

public sealed class FirstRunDialog : Window
{
    private readonly TextBox _churchName;
    public string ChurchName => _churchName.Text.Trim();

    public FirstRunDialog(string churchName = "", bool firstRun = true)
    {
        var panel = DialogUi.Panel(this, firstRun ? "Bienvenidos a Luxon" : "Datos de la iglesia");
        FontFamily = Application.Current?.TryFindResource("ConsoleFont") as FontFamily ?? new FontFamily("Segoe UI"); Width = 560;
        _churchName = new TextBox { Name = "ChurchName", MaxLength = 100, Text = churchName ?? "", MinHeight = 38 };
        DialogUi.Label(panel, "Nombre de la iglesia (opcional)", _churchName); panel.Children.Add(_churchName);
        var actions = DialogUi.Actions(panel);
        var cancel = DialogUi.Button(firstRun ? "Ahora no" : "Cancelar", () => DialogResult = false);
        cancel.Name = "CancelChurchSetup"; cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(cancel);
        var accept = DialogUi.Button(firstRun ? "Comenzar" : "Guardar", () => DialogResult = true, true);
        accept.Name = "CompleteChurchSetup"; accept.IsDefault = true; accept.Margin = new Thickness(0); actions.Children.Add(accept);
        Loaded += (_, _) => { _churchName.Focus(); _churchName.SelectAll(); };
    }
}
