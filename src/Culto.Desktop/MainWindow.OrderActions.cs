using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Culto.Core;
using Culto.Desktop.Dialogs;

namespace Culto.Desktop;

public partial class MainWindow
{
    private Cue? _orderActionCue;

    private void EditOrderAnnouncerClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _orderActionCue is not Cue cue || !_plan.Contains(cue)) return;
        var name = PromptDialog.Ask(this, "Quién anuncia · " + cue.Title,
            "Nombre de quien anuncia o presenta (vacío para quitar)", cue.Announcer, allowEmpty: true);
        if (name is null) return;
        var previous = cue.Announcer;
        cue.Announcer = name;
        if (!SaveWorkspace()) cue.Announcer = previous;
        PlanList.Items.Refresh();
    }

    private void ClearOrderClick(object sender, RoutedEventArgs e)
    {
        if (_plan.Count == 0 || MessageBox.Show(this, $"¿Eliminar los {_plan.Count} elementos del orden del culto? La salida actual continuará.",
            "Eliminar todo el orden", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ClearOrder();
    }

    private void ClearOrder()
    {
        _plan.Clear(); HideOrderActions(); UpdatePlanCount();
        if (SaveWorkspace()) SetStatus("Se eliminaron todos los elementos del orden. La salida actual continúa.");
    }

    private void InitializeOrderActions()
    {
        PreviewMouseDown += (_, e) =>
        {
            if (_orderActionCue is null) return;
            var source = e.OriginalSource as DependencyObject;
            while (source is FrameworkContentElement content) source = content.Parent;
            if (source is not null && (ReferenceEquals(source, OrderActionsPanel) || OrderActionsPanel.IsAncestorOf(source))) return;
            if (OrderCueAt(e.OriginalSource) is null) HideOrderActions();
        };
        var pasteMenu = new ContextMenu();
        var paste = new MenuItem { Header = "Pegar enlace de YouTube", InputGestureText = "Ctrl+V" };
        paste.Click += PasteYouTubeLinkClick; pasteMenu.Items.Add(paste); PlanList.ContextMenu = pasteMenu;
        pasteMenu.Opened += (_, _) =>
        {
            while (pasteMenu.Items.Count > 1) pasteMenu.Items.RemoveAt(1);
            if (PlanList.SelectedItem is Cue cue) AddOrderNoteMenuItems(pasteMenu, cue);
        };
        PlanList.PreviewKeyDown += (_, e) =>
        {
            if (!_ready || e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control || e.OriginalSource is TextBoxBase) return;
            e.Handled = true;
            if (!e.IsRepeat) PasteYouTubeLinkClick(PlanList, new RoutedEventArgs());
        };
        PlanList.PreviewKeyDown += (_, e) =>
        {
            if (!_ready || e.Key != Key.Delete || Keyboard.Modifiers != ModifierKeys.None
                || !PlanList.IsKeyboardFocusWithin || e.OriginalSource is TextBoxBase) return;
            e.Handled = true;
            if (!e.IsRepeat) RemoveCueClick(PlanList, new RoutedEventArgs());
        };
        PlanList.SelectionChanged += (_, _) =>
        {
            if (!ReferenceEquals(PlanList.SelectedItem, _orderActionCue)) HideOrderActions();
        };
        _plan.CollectionChanged += (_, _) =>
        {
            if (_orderActionCue is not null && !_plan.Contains(_orderActionCue)) HideOrderActions();
        };
    }

    private void ShowOrderActions(Cue cue)
    {
        if (!_plan.Contains(cue)) return;
        _orderActionCue = cue;
        OrderActionsPanel.Tag = cue;
        OrderActionsPanel.ToolTip = cue.Title;
        OrderPlayButton.Content = cue.Kind == CueKind.Note ? "Editar nota" : "Reproducir";
        OrderTransitionButton.Visibility = cue.Kind == CueKind.Note ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(OrderPlayButton,
            cue.Kind == CueKind.Note ? "Editar nota privada del culto" : "Reproducir elemento del orden");
        // Reserve the same space while hidden so the first click cannot move the
        // clicked row before a second click or the start of a drag.
        OrderActionsPanel.Visibility = Visibility.Visible;
    }

    private void OrderTransitionActionClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _orderActionCue is not Cue cue || !_plan.Contains(cue) || cue.Kind == CueKind.Note) return;
        var menu = new ContextMenu { PlacementTarget = OrderTransitionButton, Placement = PlacementMode.Bottom };
        PopulateCueTransitionMenuItems(menu.Items, cue);
        menu.IsOpen = true;
    }

    private void HideOrderActions()
    {
        _orderActionCue = null;
        OrderActionsPanel.Tag = null;
        OrderActionsPanel.ToolTip = null;
        OrderActionsPanel.Visibility = Visibility.Hidden;
    }

    private void PlayOrderActionClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _orderActionCue is not Cue cue || !_plan.Contains(cue)) return;
        PlanList.SelectedItem = cue;
        if (cue.Kind == CueKind.Note) { EditOrderNote(cue); return; }
        if (_session.Prepared?.Id != cue.Id || _preparedScene is not null || _session.IsTextHidden || _session.IsBlackout) PrepareCue(cue);
        ProjectPreparedFromInput();
    }

    private void EditOrderNote(Cue cue)
    {
        if (cue.Kind != CueKind.Note || !_plan.Contains(cue)) return;
        var dialog = new CueEditDialog(cue) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var previous = (cue.Title, cue.Body);
        cue.Title = dialog.CueTitle; cue.Body = dialog.Body;
        if (!SaveWorkspace()) (cue.Title, cue.Body) = previous;
        PlanList.Items.Refresh(); PrepareCue(cue); ShowOrderActions(cue);
    }

    private void AddOrderNoteMenuItems(ContextMenu menu, Cue cue)
    {
        if (!_plan.Contains(cue)) return;
        if (cue.Kind == CueKind.Note)
        {
            var edit = new MenuItem { Header = "Editar nota privada…" };
            edit.Click += (_, _) => EditOrderNote(cue);
            menu.Items.Add(edit);
        }
        else if (cue is { Kind: CueKind.Text, Clock: null, ProgramTitle: null })
        {
            var convert = new MenuItem { Header = "Convertir en nota privada" };
            convert.Click += (sender, e) => { PlanList.SelectedItem = cue; ConvertOrderTextToNoteClick(sender!, e); };
            menu.Items.Add(convert);
        }
        if (cue.Kind != CueKind.Note)
        {
            var transitionSubmenu = new MenuItem { Header = "Transición" };
            PopulateCueTransitionMenuItems(transitionSubmenu.Items, cue);
            menu.Items.Add(transitionSubmenu);
        }
    }

    private void ConvertOrderTextToNoteClick(object sender, RoutedEventArgs e)
    {
        if (PlanList.SelectedItem is not Cue { Kind: CueKind.Text, Clock: null, ProgramTitle: null } cue) return;
        if (_session.Live?.Id == cue.Id)
        {
            SetStatus("Cambia el contenido en pantalla antes de convertir este texto en nota privada.");
            return;
        }
        cue.Kind = CueKind.Note;
        if (!SaveWorkspace()) { cue.Kind = CueKind.Text; return; }
        PlanList.Items.Refresh(); PrepareCue(cue); ShowOrderActions(cue);
        SetStatus("Convertido en nota privada. Su contenido se conserva y ya no se proyectará.");
    }

    private void DeleteOrderActionClick(object sender, RoutedEventArgs e)
    {
        if (!_ready || _orderActionCue is not Cue cue || !_plan.Contains(cue)) return;

        _plan.Remove(cue);
        HideOrderActions();
        UpdatePlanCount();
        if (SaveWorkspace()) SetStatus("Elemento retirado del orden.");
    }
}
