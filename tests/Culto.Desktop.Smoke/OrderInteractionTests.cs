using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AvalonDock;
using AvalonDock.Layout;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunOrderInteractionTests(MainWindow window)
    {
        var plan = Field<ObservableCollection<Cue>>(window, "_plan");
        var list = (ListBox)window.FindName("PlanList");
        var session = Field<PresentationSession>(window, "_session");
        var oldPlan = plan.ToArray();
        var a = new Cue { Title = "Orden A", Body = "Primero" };
        var b = new Cue { Title = "Orden B", Body = "Segundo" };
        var video = new Cue { Title = "Video del orden", Kind = CueKind.Video,
            FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") };
        ListBoxItem Row(Cue cue)
        {
            list.ScrollIntoView(cue); list.UpdateLayout();
            return (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(cue);
        }
        // These WPF mouse events are direct; preserve the hit row as their source.
        void DoubleClick(Cue cue) => list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = Control.MouseDoubleClickEvent, Source = Row(cue) });
        ContextMenu OpenContext(Cue cue)
        {
            var row = Row(cue);
            list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                { RoutedEvent = UIElement.PreviewMouseRightButtonUpEvent, Source = row });
            window.UpdateLayout();
            return PresentationSource.CurrentSources.Cast<PresentationSource>().Select(source => source.RootVisual)
                .OfType<System.Windows.Media.Visual>().SelectMany(Descendants).OfType<ContextMenu>()
                .Single(menu => menu.IsOpen && ReferenceEquals(menu.PlacementTarget, row));
        }
        try
        {
            plan.Clear(); plan.Add(a); plan.Add(b); plan.Add(video); Call(window, "UpdatePlanCount");
            Test("Order actions share the bottom row and dismiss on outside clicks", () =>
            {
                list.SelectedItem = a; Call(window, "ShowOrderActions", a); window.UpdateLayout();
                var actions = (FrameworkElement)window.FindName("OrderActionsPanel");
                var add = (FrameworkElement)window.FindName("AddOrderButton");
                var play = (FrameworkElement)window.FindName("OrderPlayButton");
                Check(Math.Abs(BoundsWithin(add, window).Top - BoundsWithin(play, window).Top) < 5, "Actions are not beside Add on the bottom row");
                window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseDownEvent, Source = play });
                Check(actions.Visibility == Visibility.Visible, "Clicking an action dismisses it before execution");
                window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseDownEvent, Source = window.FindName("PlanNameBox") });
                Check(actions.Visibility != Visibility.Visible, "Outside click leaves actions visible");
                Call(window, "ShowOrderActions", a);
                window.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseDownEvent, Source = list });
                Check(actions.Visibility != Visibility.Visible, "Clicking empty order space leaves actions visible");
            });
            Test("Order announcer can be assigned, shown remotely and cleared", () =>
            {
                list.SelectedItem = a;
                Call(window, "ShowOrderActions", a);
                void Edit(string name)
                {
                    window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var dialog = Application.Current.Windows.OfType<Culto.Desktop.Dialogs.PromptDialog>().Single();
                        Field<TextBox>(dialog, "_text").Text = name;
                        Descendants(dialog).OfType<Button>().Single(button => button.Content as string == "Aceptar")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                    Call(window, "EditOrderAnnouncerClick", window, new RoutedEventArgs());
                    window.UpdateLayout();
                }
                Edit("  María Pérez  ");
                Check(a.Announcer == "María Pérez", "Announcer was not saved and trimmed");
                Check(Descendants(Row(a)).OfType<TextBlock>().Any(text => text.Text == "Anuncia: María Pérez" && text.Visibility == Visibility.Visible),
                    "Announcer is missing from the order row");
                var remote = (Culto.Remote.RemoteSnapshot)Call(window, "BuildRemoteState")!;
                Check(remote.Order!.Single(cue => cue.Id == a.Id.ToString()).Announcer == "María Pérez", "Phone does not receive announcer");
                Call(window, "ShowOrderActions", a);
                Edit("");
                Check(a.Announcer == "", "Announcer cannot be removed");
                Check(!Descendants(Row(a)).OfType<TextBlock>().Any(text => text.Text == "Anuncia: " && text.Visibility == Visibility.Visible),
                    "Empty announcer leaves a visible label");
            });
            Test("Order single click previews including an already selected row without changing output", () =>
            {
                list.SelectedItem = a; Call(window, "ProjectPrepared");
                var live = session.Live;
                list.SelectedItem = b;
                Check(session.Prepared?.Id == b.Id && ReferenceEquals(live, session.Live), "Selection changed live output");
                Call(window, "PrepareCue", a, null);
                list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Source = Row(b) });
                Check(session.Prepared?.Id == b.Id && ReferenceEquals(live, session.Live), "Click on selected row did not restore its preview");
            });
            Test("Order double click projects its row instead of another prepared cue and ignores blank space", () =>
            {
                Call(window, "PrepareCue", a, null);
                DoubleClick(b);
                Check(session.Live?.Id == b.Id, "Double click did not project the clicked row");
                var live = session.Live;
                list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = Control.MouseDoubleClickEvent });
                Check(ReferenceEquals(live, session.Live), "Blank-space double click reprojected a cue");
            });
            Test("Order left click offers actions without changing output or capturing a popup", () =>
            {
                var live = session.Live;
                list.SelectedItem = a;
                list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Source = Row(a) });
                var actions = (FrameworkElement)window.FindName("OrderActionsPanel");
                Check(actions.Visibility == Visibility.Visible, "Left click did not offer row actions");
                Check(ReferenceEquals(actions.Tag, a), "Actions target a different order row");
                Check(ReferenceEquals(live, session.Live), "Opening actions projected a cue");
                Check(Mouse.Captured is not System.Windows.Controls.Primitives.Popup,
                    "Actions captured a popup and would intercept double click");
                Call(window, "PrepareCue", b, null);
                ((Button)window.FindName("OrderPlayButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(session.Live?.Id == a.Id, "Play used the prepared cue instead of the clicked order row");
                list.SelectedItem = b;
                Check(actions.Visibility == Visibility.Hidden, "Actions retained a stale row after selection changed");
            });
            Test("Order delete removes only its clicked row while live output and library remain intact", () =>
            {
                var removable = new Cue { Kind = CueKind.Video, Title = "Remove order row", FilePath = video.FilePath };
                var workspace = Field<WorkspaceData>(window, "_workspace");
                var libraryBefore = workspace.Library.ToArray();
                plan.Add(removable); list.SelectedItem = removable;
                list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Source = Row(removable) });
                var live = session.Live;
                ((Button)window.FindName("OrderDeleteButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!plan.Contains(removable) && !workspace.Plan.Items.Contains(removable), "Delete did not persist the order change");
                Check(workspace.Library.SequenceEqual(libraryBefore) && File.Exists(video.FilePath), "Delete removed library content or a media file");
                Check(ReferenceEquals(live, session.Live), "Deleting an order row changed the projected cue");
                if (list.SelectedItem is null) Check(session.PreviewFollowsLive, "Removing the selection left a stale prepared cue");
                Check(((FrameworkElement)window.FindName("OrderActionsPanel")).Visibility == Visibility.Hidden,
                    "Delete left stale row actions visible");
                var count = plan.Count;
                Call(window, "DeleteOrderActionClick", window, new RoutedEventArgs());
                Check(plan.Count == count, "A stale delete action removed another row");
            });
            Test("Delete key removes the focused order selection and preserves live output and library", () =>
            {
                Call(window, "ActivateWorkspacePanel", "order"); window.UpdateLayout();
                var removable = new Cue { Title = "Quitar con Supr", Body = "Solo del orden" };
                var workspace = Field<WorkspaceData>(window, "_workspace");
                var library = workspace.Library.ToArray();
                plan.Add(removable); list.SelectedItem = removable; Row(removable).Focus();
                var live = session.Live;
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(list), Environment.TickCount, Key.Delete)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                list.RaiseEvent(key);
                Check(key.Handled && !plan.Contains(removable) && !workspace.Plan.Items.Contains(removable), "Delete key did not remove and persist selection");
                Check(ReferenceEquals(live, session.Live) && library.SequenceEqual(workspace.Library), "Delete key changed live output or library");
                list.SelectedItem = a;
                Call(window, "SelectContentSource", 0); window.UpdateLayout();
                var search = (TextBox)window.FindName("LibrarySearch"); search.Focus();
                var count = plan.Count;
                search.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(search), Environment.TickCount, Key.Delete)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Check(plan.Count == count && plan.Contains(a), "Delete in another field removed an order cue");
            });
            Test("Order drag release and empty space do not offer actions or project", () =>
            {
                Call(window, "HideOrderActions");
                var live = session.Live;
                var actions = (FrameworkElement)window.FindName("OrderActionsPanel");
                list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
                Check(actions.Visibility == Visibility.Hidden, "Blank space offered stale actions");
                SetField(window, "_orderDragPerformed", true);
                try
                {
                    list.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Source = Row(a) });
                    Check(actions.Visibility == Visibility.Hidden, "Drag release offered actions");
                    Check(ReferenceEquals(live, session.Live), "Drag release changed output");
                }
                finally { SetField(window, "_orderDragPerformed", false); }
            });
            Test("Order add menu opens each content source without projecting", () =>
            {
                var add = window.FindName("AddOrderButton") as Button;
                Check(add?.ContextMenu is not null, "Order has no add menu");
                var live = session.Live;
                var manager = (DockingManager)window.FindName("WorkspaceDock");
                foreach (var entry in new[] { ("AddOrderLibrary", 0, "SourcesPanel"), ("AddOrderBible", 1, "BiblePanel"), ("AddOrderText", 2, "TextPanel") })
                {
                    var item = add!.ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Name == entry.Item1);
                    if (entry.Item1 == "AddOrderText")
                    {
                        var opened = false;
                        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
                        {
                            var editor = Application.Current.Windows.OfType<Culto.Desktop.Dialogs.CueEditDialog>().Single();
                            opened = true; editor.DialogResult = false;
                        }));
                        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Check(opened && ReferenceEquals(session.Live, live), "Announcement editor did not open independently of notes and live output");
                        continue;
                    }
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Check(Field<int>(window, "_activeContentSource") == entry.Item2 && ReferenceEquals(manager.ActiveContent, window.FindName(entry.Item3)),
                        "Add menu opened wrong source");
                }
                Check(ReferenceEquals(live, session.Live), "Add menu changed live output");
            });

            Test("Order text creates an editable private note and cannot change the projection", () =>
            {
                Call(window, "PrepareCue", a, null); Call(window, "ProjectPrepared");
                var live = session.Live;
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var editor = Application.Current.Windows.OfType<Culto.Desktop.Dialogs.CueEditDialog>().Single();
                    Check(editor.Title == "Nota privada del culto", "Order note opens a projection editor");
                    Check(!Descendants(editor).OfType<TextBlock>().Any(text => text.Text == "N.º de himno (opcional)"),
                        "Private note editor asks for a hymn number");
                    Field<TextBox>(editor, "_title").Text = "Recordatorio";
                    Field<TextBox>(editor, "_body").Text = "Esperar al director antes de continuar";
                    if (Environment.GetEnvironmentVariable("ELEVA_CAPTURE_NOTES_DIR") is { Length: > 0 } captureFolder)
                    {
                        Directory.CreateDirectory(captureFolder); editor.UpdateLayout();
                        CaptureDesignWindow(editor, Path.Combine(captureFolder, "nota-privada-editor.png"));
                    }
                    Descendants(editor).OfType<Button>().Single(button => button.Content as string == "Guardar cambios")
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                Call(window, "AddOrderTextClick", window, new RoutedEventArgs());
                var note = plan.Last();
                Check(note.Kind == CueKind.Note && note.Body == "Esperar al director antes de continuar", "Order note is not private or lost its text");
                Call(window, "ProjectPrepared");
                Check(ReferenceEquals(session.Live, live), "Projecting a note changed the live content");
                var output = Field<ProjectionSurface>(window, "_output");
                var displayed = output.DisplayedCue;
                output.ShowCue(note);
                Check(ReferenceEquals(output.DisplayedCue, displayed), "Renderer accepted a private note");
                Check(Field<ProjectionSurface>(window, "_preview").DisplayedCue?.Kind != CueKind.Note,
                    "Private note was rendered as a projection preview");
                Check(!((Button)window.FindName("ProjectButton")).IsEnabled, "Private note still enables Project");
                var remote = (Culto.Remote.RemoteSnapshot)Call(window, "BuildRemoteState")!;
                Check(remote.Order!.All(cue => cue.Id != note.Id.ToString()), "Private note is offered as a remote projection cue");
                var rejected = (Culto.Remote.CommandResult)Call(window, "ExecuteRemote", new Culto.Remote.RemoteCommand("cue", "private-note", CueId: note.Id.ToString()))!;
                Check(!rejected.Success && ReferenceEquals(session.Live, live), "Remote command projected a private note");
                Call(window, "ShowOrderActions", note);
                var noteMenu = OpenContext(note);
                Check(noteMenu.Items.OfType<MenuItem>().Any(item => item.Header as string == "Editar nota privada…"),
                    "Right click does not offer editing the private note");
                noteMenu.IsOpen = false;
                if (Environment.GetEnvironmentVariable("ELEVA_CAPTURE_NOTES_DIR") is { Length: > 0 } captureFolder)
                {
                    window.UpdateLayout(); CaptureDesignWindow(window, Path.Combine(captureFolder, "nota-privada-orden.png"));
                }
                Check(((Button)window.FindName("OrderPlayButton")).Content as string == "Editar nota", "Private note offers a playback action");
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var editor = Application.Current.Windows.OfType<Culto.Desktop.Dialogs.CueEditDialog>().Single();
                    Field<TextBox>(editor, "_body").Text = "Nota revisada";
                    Descendants(editor).OfType<Button>().Single(button => button.Content as string == "Guardar cambios")
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                DoubleClick(note);
                Check(note.Body == "Nota revisada" && ReferenceEquals(session.Live, live), "Double click did not edit the note privately");
                plan.Remove(note);
            });
            Test("A short private reminder can be saved with only a title", () =>
            {
                var count = plan.Count;
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var editor = Application.Current.Windows.OfType<Culto.Desktop.Dialogs.CueEditDialog>().Single();
                    Field<TextBox>(editor, "_title").Text = "Esperar al director";
                    Field<TextBox>(editor, "_body").Text = "";
                    Descendants(editor).OfType<Button>().Single(button => button.Content as string == "Guardar cambios")
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }));
                Call(window, "AddOrderTextClick", window, new RoutedEventArgs());
                Check(plan.Count == count + 1 && plan.Last() is { Kind: CueKind.Note, Title: "Esperar al director", Body: "" },
                    "Saving a title-only reminder silently discarded it");
                plan.RemoveAt(plan.Count - 1);
            });
            Test("Existing order text can become a private note without changing the library or live copy", () =>
            {
                var text = new Cue { Title = "Anotación antigua", Body = "Mantener este contenido" };
                plan.Add(text);
                Call(window, "PrepareCue", text, null); Call(window, "ProjectPrepared");
                var live = session.Live;
                list.SelectedItem = text;
                var context = OpenContext(text);
                context.Items.OfType<MenuItem>().Single(item => item.Header as string == "Convertir en nota privada")
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                context.IsOpen = false;
                Check(text.Kind == CueKind.Text && ReferenceEquals(session.Live, live),
                    "A visible text was labeled private while its projected copy remained public");
                Call(window, "PrepareCue", a, null); Call(window, "ProjectPrepared");
                live = session.Live;
                list.SelectedItem = text;
                Call(window, "ConvertOrderTextToNoteClick", window, new RoutedEventArgs());
                Check(text.Kind == CueKind.Note && text.Body == "Mantener este contenido", "Conversion changed the note text");
                Check(ReferenceEquals(session.Live, live) && session.Live?.Kind == CueKind.Text, "Conversion changed the existing live snapshot");
                Call(window, "ProjectPrepared");
                Check(ReferenceEquals(session.Live, live), "Converted note can still be projected");
                plan.Remove(text);
            });

            Test("Library double click projects its row and ignores empty space", () =>
            {
                var library = (ListBox)window.FindName("LibraryList");
                var originalSource = library.ItemsSource;
                try
                {
                    Call(window, "SelectContentSource", 0);
                    library.ItemsSource = new[] { video };
                    library.SelectedItem = video; library.ScrollIntoView(video); window.UpdateLayout();
                    var row = (ListBoxItem)library.ItemContainerGenerator.ContainerFromIndex(0);
                    Check(row is not null && row.IsVisible, "Library test row is not visible");
                    library.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        { RoutedEvent = Control.MouseDoubleClickEvent, Source = row });
                    Check(session.Live?.Id == video.Id && Field<ProjectionSurface>(window, "_output").IsTransitioning,
                        "Library double click did not send its video with a dissolve");
                    var live = session.Live;
                    Call(window, "PrepareCue", a, null);
                    library.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        { RoutedEvent = Control.MouseDoubleClickEvent });
                    Check(ReferenceEquals(session.Live, live), "Empty library space projected the prepared cue");
                    Call(window, "ProjectPrepared");
                }
                finally { library.ItemsSource = originalSource; }
            });
            Test("Video preview follows the one output player until another cue is prepared", () =>
            {
                list.SelectedItem = video;
                var preview = Field<ProjectionSurface>(window, "_preview");
                Until(() => preview.IsPlaying, "Preparing media did not start its silent preview");
                Check(preview.Volume == 0, "Prepared preview is audible");
                DoubleClick(video);
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => output.IsPlaying && output.Duration > 0, "Double click did not play output video");
                var mirror = (OutputMonitor)window.FindName("PreviewLiveMonitor");
                Check(mirror.Visibility == Visibility.Visible && session.PreviewFollowsLive, "Preview did not follow live output");
                Check(window.FindName("PreviewPauseButton") is null, "Duplicate transport remains in preview");
                var brush = Field<System.Windows.Media.VisualBrush>(mirror, "_localImage");
                Check(ReferenceEquals(brush.Visual, output), "Preview is not drawing the actual output compositor");
                Check(!preview.IsPlaying && preview.Duration == 0, "Following output started another decoder");
                list.SelectedItem = a;
                Check(mirror.Visibility == Visibility.Collapsed && session.Live?.Id == video.Id, "Preparing text replaced live playback");
                var oldPosition = output.Position;
                Call(window, "FollowLivePreviewClick", window, new RoutedEventArgs());
                Check(mirror.Visibility == Visibility.Visible && output.IsPlaying && session.Live?.Id == video.Id,
                    "Returning to output interrupted playback");
                Check(output.Position >= oldPosition - .2, "Returning to output restarted video");
                output.SetPaused(true);
                Check(ReferenceEquals(Field<System.Windows.Media.VisualBrush>(mirror, "_localImage").Visual, output),
                    "Paused preview stopped sharing the output surface");
                Call(window, "ToggleBlackout");
                Check(mirror.Visibility == Visibility.Visible && session.IsBlackout, "Blackout disconnected preview");
                Call(window, "CloseOutput");
                Check(Field<object?>(mirror, "_localImage") is null, "Closed output left a stale preview");
            });
        }
        finally
        {
            Call(window, "CloseOutput");
            plan.Clear(); foreach (var cue in oldPlan) plan.Add(cue);
            Call(window, "UpdatePlanCount");
            if (plan.Count > 0) list.SelectedIndex = 0;
        }
    }
}
