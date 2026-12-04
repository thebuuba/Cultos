using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Diagnostics;
using AvalonDock.Layout;
using Culto.Core;
using Culto.Desktop.Dialogs;
using Microsoft.Win32;

namespace Culto.Desktop;

public partial class MainWindow
{
    private const string WorkingVideoQueueName = "Lista de reproducci\u00f3n";
    private readonly VideoListPlayback _videoListPlayback = new();
    private readonly OrderListBox _videoListItems = new();
    private readonly CheckBox _videoListAfter = new() { Content = "Después de este video, iniciar la lista", Margin = new Thickness(0,8,0,8) };
    private readonly Dictionary<Guid, HashSet<Guid>> _playedVideoListItems = [];
    private (Guid ListId, Guid CueId)? _activeVideoListItem;
    private Button? _videoListClearButton;
    private bool _refreshingVideoLists;
    private SavedSet? SelectedVideoList { get; set; }
    private ContextMenu BuildMediaPlaylistMenu(Cue cue)
    {
        var menu = new ContextMenu();
        var add = new MenuItem { Header = "Añadir a lista de reproducción", IsEnabled = cue.Kind == CueKind.Video };
        menu.Items.Add(add);
        add.Click += (_,_)=>AppendToVideoQueue(cue);
        if (cue.Kind is CueKind.Video or CueKind.Audio or CueKind.Image or CueKind.Bible or CueKind.Text)
        {
            var split = new MenuItem { Header = cue.Kind is CueKind.Video or CueKind.Audio
                ? "Solo audio · conservar imagen" : "Mostrar conservando audio" };
            split.Click += (_, _) => { PrepareCue(cue); ProjectPreparedPreservingOther(); };
            menu.Items.Add(split);
        }
        if (!string.IsNullOrWhiteSpace(cue.FilePath))
        {
            menu.Items.Add(new Separator());
            var location = new MenuItem { Header = "Abrir ubicación del archivo", IsEnabled = File.Exists(cue.FilePath) };
            location.Click += (_, _) => OpenContentFileLocation(cue);
            menu.Items.Add(location);
        }
        return menu;
    }
    private void OpenContentFileLocation(Cue cue)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(cue.FilePath) || !File.Exists(cue.FilePath))
            { SetStatus("El archivo ya no está disponible en esa ubicación.", true); return; }
            var path = Path.GetFullPath(cue.FilePath);
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception)
        { SetStatus("No se pudo abrir la ubicación del archivo. " + error.Message, true); }
    }
    private void InitializeVideoListsPanel()
    {
        _videoListItems.Style = (Style)FindResource(typeof(ListBox));
        _videoListItems.ItemTemplate = (DataTemplate)FindResource("OrderItemTemplate");
        _videoListItems.ItemContainerStyle = (Style)FindResource("OrderRow");
        InitializeVideoListDrag();
        var grid = new Grid();
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new());
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var moreButton = new Button
        {
            Content = "⋯", Width = 32, Height = 30, MinWidth = 32, MinHeight = 30,
            Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), FontSize = 16,
            ToolTip = "Listas guardadas y opciones"
        };
        System.Windows.Automation.AutomationProperties.SetName(moreButton, "Opciones de lista de reproducción");
        moreButton.Click += (_, _) =>
        {
            var menu = new ContextMenu();
            var savedHeader = new MenuItem { Header = "Listas guardadas" };
            var savedLists = _workspace.VideoCollections
                .Where(s => s.Items.Count > 0 && !string.Equals(s.Name, WorkingVideoQueueName, StringComparison.OrdinalIgnoreCase))
                .Reverse()
                .ToArray();
            foreach (var saved in savedLists)
            {
                var listId = saved.Id;
                var item = new MenuItem { Header = $"{saved.Name} ({saved.Items.Count})" };
                var loadItem = new MenuItem { Header = "Cargar en lista actual" };
                loadItem.Click += (_, _) => { _videoListAfter.IsChecked = false; LoadSavedVideoListIntoQueue(listId); };
                var deleteItem = new MenuItem { Header = "Eliminar lista…" };
                deleteItem.Click += (_, _) => DeleteSavedVideoList(listId, confirm: true);
                item.Items.Add(loadItem);
                item.Items.Add(deleteItem);
                savedHeader.Items.Add(item);
            }
            if (savedHeader.Items.Count == 0) savedHeader.Items.Add(new MenuItem { Header = "No hay listas guardadas", IsEnabled = false });
            menu.Items.Add(savedHeader);
            var saveCurrentItem = new MenuItem
            {
                Header = "Guardar lista actual…",
                IsEnabled = SelectedVideoList?.Items.Count > 0
            };
            saveCurrentItem.Click += (_, _) => SaveCurrentVideoListAsClick();
            menu.Items.Add(saveCurrentItem);
            menu.Items.Add(new Separator());
            var resetItem = new MenuItem
            {
                Header = "Restablecer videos vistos",
                IsEnabled = SelectedVideoList is { } currentList && _playedVideoListItems.TryGetValue(currentList.Id, out var playedSet) && playedSet.Count > 0
            };
            resetItem.Click += (_, _) => { if (SelectedVideoList is { } list) ResetPlayedVideoListItems(list.Id); };
            menu.Items.Add(resetItem);
            menu.PlacementTarget = moreButton;
            menu.IsOpen = true;
        };
        DockPanel.SetDock(moreButton, Dock.Right);
        header.Children.Add(moreButton);
        var addVideosButton = new Button { Content = "+ Videos", Padding = new Thickness(10, 4, 10, 4), MinHeight = 30, FontSize = 12 };
        addVideosButton.Click += (_, _) => AddPlaylistFiles();
        DockPanel.SetDock(addVideosButton, Dock.Right);
        header.Children.Add(addVideosButton);
        header.Children.Add(new TextBlock { Text = "Lista de reproducci\u00f3n", FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var controlsBar = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
        var playButton = new Button
        {
            Content = "Reproducir", Style = (Style)FindResource("PrimaryButton"),
            Padding = new Thickness(14, 5, 14, 5), MinHeight = 32, FontSize = 12, Margin = new Thickness(0, 0, 8, 0)
        };
        playButton.Click += (_, _) => PlaySelectedVideoListItem();
        DockPanel.SetDock(playButton, Dock.Left);
        controlsBar.Children.Add(playButton);

        var secondaryActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Button CompactAction(string label, string tooltip, Action click)
        {
            var button = new Button { Content = label, Padding = new Thickness(8, 4, 8, 4), MinHeight = 30, MinWidth = 30, FontSize = 12, Margin = new Thickness(4, 2, 0, 2), ToolTip = tooltip };
            button.Click += (_, _) => click();
            secondaryActions.Children.Add(button);
            return button;
        }
        CompactAction("↑", "Subir video seleccionado", () => EditVideoList(delta: -1));
        CompactAction("↓", "Bajar video seleccionado", () => EditVideoList(delta: 1));
        CompactAction("Quitar", "Quitar video seleccionado", () => EditVideoList(remove: true));
        _videoListClearButton = CompactAction("Limpiar lista", "Vaciar toda la lista de reproducción", ClearVideoListClick);
        _videoListClearButton.Name = "ClearVideoListButton";
        _videoListClearButton.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 166, 166));
        System.Windows.Automation.AutomationProperties.SetName(_videoListClearButton, "Limpiar lista de reproducción");
        DockPanel.SetDock(secondaryActions, Dock.Right);
        controlsBar.Children.Add(secondaryActions);

        var listMenu = new ContextMenu();
        var unmarkSelected = new MenuItem { Header = "Desmarcar como reproducido" };
        unmarkSelected.Click += (_, _) =>
        {
            if (SelectedVideoList is { } list && _videoListItems.SelectedItem is Cue cue)
                ClearPlayedVideoListItem(list.Id, cue.Id);
        };
        var resetPlayed = new MenuItem { Header = "Restablecer videos vistos" };
        resetPlayed.Click += (_, _) => { if (SelectedVideoList is { } list) ResetPlayedVideoListItems(list.Id); };
        var clearMenu = new MenuItem { Header = "Limpiar lista…" };
        clearMenu.Click += (_, _) => ClearVideoListClick();
        listMenu.Items.Add(unmarkSelected);
        listMenu.Items.Add(resetPlayed);
        listMenu.Items.Add(new Separator());
        listMenu.Items.Add(clearMenu);
        listMenu.Opened += (_, _) =>
        {
            var list = SelectedVideoList;
            var hasPlayed = list is not null && _playedVideoListItems.TryGetValue(list.Id, out var played) && played.Count > 0;
            unmarkSelected.IsEnabled = list is not null && _videoListItems.SelectedItem is Cue cue && _videoListItems.IsCuePlayed(cue.Id);
            resetPlayed.IsEnabled = hasPlayed;
            clearMenu.IsEnabled = list?.Items.Count > 0;
        };
        _videoListItems.ContextMenu = listMenu;
        var footer = new StackPanel(); footer.Children.Add(_videoListAfter);
        var hint = new TextBlock { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush") };
        footer.Children.Add(hint);
        _videoListAfter.Checked += (_,_)=>
        {
            if (SelectedVideoList is not { } list || _videoListItems.SelectedItem is not Cue next
                || _session.Live is not { Kind: CueKind.Video } live || list.Items.Any(c=>c.Id==live.Id)
                || _output is null || _output.HasEnded) { _videoListAfter.IsChecked = false; return; }
            _videoListPlayback.After(list.Id,live.Id,next.Id); LoopCheck.IsChecked = false;
            hint.Text = "Al terminar: " + next.Title;
            hint.Visibility = Visibility.Visible;
        };
        _videoListAfter.Unchecked += (_,_)=> { _videoListPlayback.Cancel(); hint.Visibility = Visibility.Collapsed; };
        // Selecting or moving a row does not cancel an explicitly queued continuation.
        _videoListItems.MouseDoubleClick += (_,e)=> { if(e.ChangedButton==MouseButton.Left) PlaySelectedVideoListItem(); };
        _videoListItems.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.Modifiers == ModifierKeys.Alt && key is Key.Up or Key.Down)
            { EditVideoList(delta: key == Key.Up ? -1 : 1); e.Handled = true; }
            else if (key == Key.Delete) { EditVideoList(remove: true); e.Handled = true; }
            else if (key == Key.Enter) { PlaySelectedVideoListItem(); e.Handled = true; }
        };
        grid.Children.Add(header);
        Grid.SetRow(_videoListItems, 1); grid.Children.Add(_videoListItems);
        Grid.SetRow(controlsBar, 2); grid.Children.Add(controlsBar);
        Grid.SetRow(footer, 3); grid.Children.Add(footer);
        var body = new Border { Background = (System.Windows.Media.Brush)FindResource("PanelBrush"),
            Padding = (Thickness)FindResource("SourcePanelPadding"), Child = grid };
        var source = WorkspaceDock.Layout.Descendents().OfType<LayoutAnchorable>().Single(p=>p.ContentId=="sources");
        ((LayoutAnchorablePane)source.Parent).Children.Add(new LayoutAnchorable { Title = "Lista de videos", ContentId = "playlists", Content = body, CanClose = false, CanHide = true, CanAutoHide = false });
    }
    private void RefreshVideoLists(SavedSet? selected = null)
    {
        selected ??= SelectedVideoList ?? _workspace.VideoCollections.FirstOrDefault(s=>s.Id==_workspace.ActiveVideoListId);
        _refreshingVideoLists = true;
        try
        {
            SelectedVideoList = _workspace.VideoCollections.FirstOrDefault(s=>s.Id==selected?.Id) ?? _workspace.VideoCollections.FirstOrDefault();
            _workspace.ActiveVideoListId = SelectedVideoList?.Id;
            RefreshVideoListItems();
        }
        finally { _refreshingVideoLists = false; }
    }
    private bool AppendToVideoQueue(Cue cue)
    {
        if (cue.Kind != CueKind.Video || !CheckMedia(cue)) return false;
        var list = SelectedVideoList ?? _workspace.VideoCollections.FirstOrDefault(s=>s.Id==_workspace.ActiveVideoListId)
            ?? _workspace.VideoCollections.FirstOrDefault();
        var created = list is null;
        list ??= SavedSet.Capture("Lista de reproducci\u00f3n",[]);
        if (created) _workspace.VideoCollections.Add(list);
        var copy = CopyCue(cue,true); list.Items.Add(copy);
        var previousId = _workspace.ActiveVideoListId;
        _workspace.ActiveVideoListId = list.Id;
        if (!SaveWorkspace())
        {
            list.Items.Remove(copy); if(created)_workspace.VideoCollections.Remove(list);
            _workspace.ActiveVideoListId = previousId; return false;
        }
        RefreshVideoLists(list); SetStatus("A\u00f1adido a la cola: " + cue.Title); return true;
    }
    private void RefreshVideoListItems()
    {
        var refreshing = _refreshingVideoLists; _refreshingVideoLists = true;
        try
        {
            var id = (_videoListItems.SelectedItem as Cue)?.Id;
            _videoListItems.ItemsSource = null; _videoListItems.ItemsSource = SelectedVideoList?.Items;
            _videoListItems.SelectedItem = SelectedVideoList?.Items.FirstOrDefault(c=>c.Id==id) ?? SelectedVideoList?.Items.FirstOrDefault();
            SyncPlayedVideoListVisuals();
        }
        finally { _refreshingVideoLists = refreshing; }
    }
    private HashSet<Guid> PlayedVideoSet(Guid listId)
    {
        if (!_playedVideoListItems.TryGetValue(listId, out var played))
        {
            played = [];
            _playedVideoListItems[listId] = played;
        }
        return played;
    }
    private void SyncPlayedVideoListVisuals()
    {
        var list = SelectedVideoList;
        _videoListItems.SetPlayedCueIds(list is not null && _playedVideoListItems.TryGetValue(list.Id, out var played) ? played : null);
        if (_videoListClearButton is not null) _videoListClearButton.IsEnabled = list?.Items.Count > 0;
    }
    private void MarkVideoListItemPlayed(Guid listId, Guid cueId)
    {
        PlayedVideoSet(listId).Add(cueId);
        SyncPlayedVideoListVisuals();
    }
    private void ClearPlayedVideoListItem(Guid listId, Guid cueId)
    {
        if (_playedVideoListItems.TryGetValue(listId, out var played) && played.Remove(cueId))
            SyncPlayedVideoListVisuals();
    }
    private void ResetPlayedVideoListItems(Guid listId)
    {
        if (_playedVideoListItems.Remove(listId)) SyncPlayedVideoListVisuals();
    }
    private void AddPlaylistFiles()
    {
        var dialog = new OpenFileDialog { Multiselect=true, Filter=MediaLibrary.VideoFileFilter };
        if(dialog.ShowDialog(this)!=true)return;
        foreach(var path in dialog.FileNames) { var cue=MediaLibrary.FromFile(path); if(cue.Kind==CueKind.Video) AppendToVideoQueue(cue); }
    }
    private void EditVideoList(int delta = 0, bool remove = false)
    {
        if(SelectedVideoList is not {} list || _videoListItems.SelectedItem is not Cue cue)return;
        if (!remove) { MoveVideoListItem(cue, list.Items.IndexOf(cue) + delta); return; }
        var old = list.Items.ToList();
        list.Items.Remove(cue);
        if (!SaveWorkspace()) list.Items = old;
        else ClearPlayedVideoListItem(list.Id, cue.Id);
        RefreshVideoListItems();
        if (list.Items.Contains(cue)) _videoListItems.SelectedItem = cue;
    }
    private void ClearVideoListClick()
    {
        if (SelectedVideoList is not { Items.Count: > 0 } list) return;
        if (MessageBox.Show(this, $"¿Limpiar los {list.Items.Count} videos de «{list.Name}»? La salida actual continuará.",
            "Limpiar lista de reproducción", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ClearVideoList();
    }
    private bool ClearVideoList()
    {
        if (SelectedVideoList is not { Items.Count: > 0 } list) return false;
        var old = list.Items.ToList();
        list.Items.Clear();
        if (!SaveWorkspace()) { list.Items = old; RefreshVideoListItems(); return false; }
        if (_videoListPlayback.ListId == list.Id)
        {
            _videoListPlayback.Cancel();
            _videoListAfter.IsChecked = false;
        }
        if (_activeVideoListItem?.ListId == list.Id) _activeVideoListItem = null;
        ResetPlayedVideoListItems(list.Id);
        RefreshVideoListItems();
        SetStatus("Lista de reproducción vaciada. La salida actual continúa.");
        return true;
    }
    private void PlaySelectedVideoListItem()
    {
        if(SelectedVideoList is not {} list || _videoListItems.SelectedItem is not Cue {Kind:CueKind.Video} cue || !CheckMedia(cue))return;
        if (_activeVideoListItem is { } previous && previous.CueId != cue.Id && _output is not null && _session.Live?.Id == previous.CueId)
            MarkVideoListItemPlayed(previous.ListId, previous.CueId);
        ClearPlayedVideoListItem(list.Id, cue.Id);
        _activeVideoListItem = (list.Id, cue.Id);
        _videoListAfter.IsChecked=false; _videoListPlayback.Start(list.Id,cue.Id); LoopCheck.IsChecked=false;
        PrepareCue(cue); ProjectPrepared();
    }
    private void ObserveVideoListProjection()
    {
        if (_activeVideoListItem is { } active && _session.Live?.Id != active.CueId)
        {
            MarkVideoListItemPlayed(active.ListId, active.CueId);
            _activeVideoListItem = null;
        }
        _videoListPlayback.Observe(_session.Live?.Id);
        if(_videoListPlayback.ListId is null && _videoListAfter.IsChecked==true)_videoListAfter.IsChecked=false;
    }
    private void AdvanceVideoListIfEnded()
    {
        if(_output is null || !_output.HasEnded || _output.IsTransitioning || _session.IsBlackout || _session.IsTextHidden
            || _session.Live is not {Kind:CueKind.Video} live || _output.DisplayedCue?.Id!=live.Id)return;
        var list=_workspace.VideoCollections.FirstOrDefault(s=>s.Id==_videoListPlayback.ListId);
        var endedFromList = list is not null && list.Items.Any(c => c.Id == live.Id)
            ? list.Id
            : _activeVideoListItem is { } active && active.CueId == live.Id ? active.ListId : (Guid?)null;
        var next=_videoListPlayback.Complete(live.Id,list);
        if (endedFromList is { } playedListId) MarkVideoListItemPlayed(playedListId, live.Id);
        if(next is null)
        {
            _activeVideoListItem = null;
            _session.ShowBlackout();
            ApplyBackdropTransition();
            return;
        }
        // Clearing the one-shot option must not cancel the newly armed list.
        var listId=_videoListPlayback.ListId!.Value;
        ClearPlayedVideoListItem(listId, next.Id);
        _activeVideoListItem = (listId, next.Id);
        _videoListAfter.IsChecked=false; _videoListPlayback.Start(listId,next.Id);
        if(!CheckMedia(next)){_videoListPlayback.Cancel(); _activeVideoListItem = null; return;}
        PrepareCue(next); ProjectPrepared();
    }

    private SavedSet FindOrCreateWorkingVideoQueue()
    {
        var working = _workspace.VideoCollections.FirstOrDefault(s =>
            string.Equals(s.Name, WorkingVideoQueueName, StringComparison.OrdinalIgnoreCase));
        if (working is null)
        {
            working = SavedSet.Capture(WorkingVideoQueueName, []);
            _workspace.VideoCollections.Add(working);
        }
        return working;
    }

    private static bool SameVideoSequence(IReadOnlyList<Cue> first, IReadOnlyList<Cue> second)
    {
        if (first.Count != second.Count) return false;
        for (var i = 0; i < first.Count; i++)
        {
            if (!string.Equals(first[i].FilePath, second[i].FilePath, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(first[i].Title, second[i].Title, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private (List<SavedSet> Collections, Guid? ActiveId)? ArchiveAndClearActiveVideoListOnClose()
    {
        var active = SelectedVideoList ?? _workspace.VideoCollections.FirstOrDefault(s => s.Id == _workspace.ActiveVideoListId);
        if (active is not { Items.Count: > 0 }) return null;

        var snapshot = (
            Collections: _workspace.VideoCollections
                .Select(s => new SavedSet { Id = s.Id, Name = s.Name, Items = s.Items.ToList() })
                .ToList(),
            ActiveId: _workspace.ActiveVideoListId);

        if (string.Equals(active.Name, WorkingVideoQueueName, StringComparison.OrdinalIgnoreCase))
        {
            var alreadyArchived = _workspace.VideoCollections.Any(s =>
                s.Id != active.Id
                && !string.Equals(s.Name, WorkingVideoQueueName, StringComparison.OrdinalIgnoreCase)
                && SameVideoSequence(s.Items, active.Items));
            if (!alreadyArchived)
            {
                var archiveName = $"Lista de videos · {DateTime.Now:dd/MM/yyyy HH:mm}";
                var archive = SavedSet.Capture(archiveName, active.Items.Select(c => CopyCue(c, true)));
                _workspace.VideoCollections.Add(archive);
            }
            active.Items.Clear();
            _workspace.ActiveVideoListId = active.Id;
            SelectedVideoList = active;
        }
        else
        {
            // Keep named saved playlists intact and reset the active session queue to an empty list.
            var working = FindOrCreateWorkingVideoQueue();
            working.Items.Clear();
            _workspace.ActiveVideoListId = working.Id;
            SelectedVideoList = working;
        }

        _videoListPlayback.Cancel();
        _activeVideoListItem = null;
        _playedVideoListItems.Clear();
        RefreshVideoListItems();
        return snapshot;
    }

    private void RestoreVideoListCloseSnapshot((List<SavedSet> Collections, Guid? ActiveId)? snapshot)
    {
        if (snapshot is not { } s) return;
        _workspace.VideoCollections = s.Collections;
        _workspace.ActiveVideoListId = s.ActiveId;
        RefreshVideoLists();
    }

    private void SaveCurrentVideoListAsClick()
    {
        if (SelectedVideoList is not { Items.Count: > 0 } list)
        {
            SetStatus("La lista de videos está vacía.");
            return;
        }
        var defaultName = $"Lista de videos · {DateTime.Now:dd/MM/yyyy}";
        var name = PromptDialog.Ask(this, "Guardar lista de videos", "Nombre", defaultName);
        if (string.IsNullOrWhiteSpace(name)) return;
        var saved = SavedSet.Capture(name.Trim(), list.Items.Select(c => CopyCue(c, true)));
        _workspace.VideoCollections.Add(saved);
        if (!SaveWorkspace())
        {
            _workspace.VideoCollections.Remove(saved);
            return;
        }
        SetStatus($"Lista guardada: {saved.Name}.");
    }

    private bool LoadSavedVideoListIntoQueue(Guid savedId)
    {
        var saved = _workspace.VideoCollections.FirstOrDefault(s => s.Id == savedId);
        if (saved is null || saved.Items.Count == 0) return false;
        var working = FindOrCreateWorkingVideoQueue();
        var oldItems = working.Items.ToList();
        var oldActive = _workspace.ActiveVideoListId;
        working.Items = saved.Items.Select(c => CopyCue(c, true)).ToList();
        _workspace.ActiveVideoListId = working.Id;
        if (!SaveWorkspace())
        {
            working.Items = oldItems;
            _workspace.ActiveVideoListId = oldActive;
            RefreshVideoLists();
            return false;
        }
        if (_videoListPlayback.ListId == working.Id)
        {
            _videoListPlayback.Cancel();
            _videoListAfter.IsChecked = false;
        }
        if (_activeVideoListItem?.ListId == working.Id) _activeVideoListItem = null;
        ResetPlayedVideoListItems(working.Id);
        RefreshVideoLists(working);
        SetStatus($"Lista cargada: {saved.Name}.");
        return true;
    }

    private bool DeleteSavedVideoList(Guid savedId, bool confirm = true)
    {
        var saved = _workspace.VideoCollections.FirstOrDefault(s => s.Id == savedId);
        if (saved is null) return false;
        if (confirm && MessageBox.Show(this, $"¿Eliminar la lista guardada «{saved.Name}»?",
            "Eliminar lista de videos", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;

        var oldCollections = _workspace.VideoCollections.ToList();
        var oldActive = _workspace.ActiveVideoListId;
        _workspace.VideoCollections.Remove(saved);
        if (_workspace.ActiveVideoListId == savedId)
            _workspace.ActiveVideoListId = _workspace.VideoCollections.FirstOrDefault()?.Id;
        if (!SaveWorkspace())
        {
            _workspace.VideoCollections = oldCollections;
            _workspace.ActiveVideoListId = oldActive;
            RefreshVideoLists();
            return false;
        }
        _playedVideoListItems.Remove(savedId);
        RefreshVideoLists();
        SetStatus($"Lista eliminada: {saved.Name}.");
        return true;
    }
}
