using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private readonly ObservableCollection<Cue> _mediaView = [];
    private sealed record MediaDirectory(string Name, string Path);
    private readonly ObservableCollection<MediaDirectory> _mediaDirectoriesView = [];
    private string? _mediaNavigationPath;
    private string CurrentMediaPath => _mediaNavigationPath ?? CurrentFolderPath;
    private bool _refreshingMedia;
    private bool _mediaPanelWasActive;

    private void ToggleResetMediaFolderClick(object sender, RoutedEventArgs e)
    {
        var previous = _workspace.ResetMediaFolderOnReturn;
        _workspace.ResetMediaFolderOnReturn = ResetMediaFolderMenu.IsChecked;
        if (!SaveWorkspace()) { _workspace.ResetMediaFolderOnReturn = previous; ResetMediaFolderMenu.IsChecked = previous; }
    }

    private void ResetMediaFolderWhenReturning()
    {
        var active = ReferenceEquals(WorkspaceDock.ActiveContent, MediaPanel);
        var returning = active && !_mediaPanelWasActive;
        _mediaPanelWasActive = active;
        if (_ready && returning && _workspace.ResetMediaFolderOnReturn)
        {
            MediaFolders.SelectedValue = "2";
            NavigateMediaFolder(CurrentFolderPath);
        }
    }

    private void InitializeMediaBrowser()
    {
        MediaList.ItemsSource = _mediaView;
        MediaSubfolders.ItemsSource = _mediaDirectoriesView;
        if (MediaList.Parent is FrameworkElement mediaArea)
            mediaArea.SizeChanged += (_, _) => UpdateMediaFolderLayout();
        ResetMediaFolderMenu.IsChecked = _workspace.ResetMediaFolderOnReturn;
        _mediaPanelWasActive = ReferenceEquals(WorkspaceDock.ActiveContent, MediaPanel);
        foreach (var list in new[] { MediaList, LibraryList, PlanList, PowerPointFiles, _videoListItems })
        list.PreviewMouseRightButtonUp += (_, e) =>
        {
            var row = ContentRowAt(list, e.OriginalSource);
            if (row?.DataContext is not Cue cue) return;
            var menu = BuildMediaPlaylistMenu(cue);
            if (list == PlanList)
            {
                menu.Items.Add(new Separator());
                var paste = new MenuItem { Header = "Pegar enlace de YouTube", InputGestureText = "Ctrl+V" };
                paste.Click += PasteYouTubeLinkClick; menu.Items.Add(paste);
                AddOrderNoteMenuItems(menu, cue);
            }
            menu.PlacementTarget = row;
            menu.IsOpen = true; e.Handled = true;
        };
        if (!string.IsNullOrWhiteSpace(_workspace.MediaCustomFolderPath))
        {
            _folderPaths[8] = _workspace.MediaCustomFolderPath;
        }
        SetMediaView(_workspace.MediaViewMode, save: false);
        var folder = IsFolderFilter(_workspace.MediaFolderFilter) ? _workspace.MediaFolderFilter : 2;
        if (folder == 8 && !_folderPaths.ContainsKey(8)) folder = 2;
        MediaFolders.SelectedValue = folder.ToString();
        UpdateMediaSortButton();
    }

    private void MediaFolderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || !int.TryParse(MediaFolders.SelectedValue as string, out var filter)) return;
        MediaSearch.Clear();
        _workspace.MediaFolderFilter = filter;
        SetLibraryFolder(filter);
        RefreshMedia();
        SaveWorkspace();
    }

    private void ChooseMediaFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Carpeta de medios", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return;
        MediaSearch.Clear();
        _workspace.MediaCustomFolderPath = dialog.FolderName;
        _folderPaths[8] = dialog.FolderName;
        if (_activeFolderFilter == 8) SetLibraryFolder(-1);
        MediaFolders.SelectedValue = "8";
        SetLibraryFolder(8);
        _workspace.MediaFolderFilter = 8;
        RefreshMedia(); SaveWorkspace();
    }

    private void RefreshMedia()
    {
        if (!_ready) return;
        // A folder can disappear while the file watcher refreshes the source.
        // Keep browsing at its nearest surviving parent instead of a stale path.
        while (!_folderLoading && _mediaNavigationPath is { } location
            && !_folderDirectories.Contains(location, StringComparer.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(location);
            _mediaNavigationPath = parent is null || SameMediaPath(parent, CurrentFolderPath) ? null : parent;
        }
        var query = MediaSearch.Text.Trim();
        var selectedId = (MediaList.SelectedItem as Cue)?.Id;
        var selectedFolder = (MediaSubfolders.SelectedItem as MediaDirectory)?.Path;
        bool Matches(string text) => query.Length == 0 || System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, query,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
        var filtered = _folderItems.Where(cue => cue.FilePath is { } path
            && IsInMediaFolder(path, recursive: query.Length > 0)
            && (Matches(cue.Title) || Matches(Path.GetFileName(path))));
        var directories = _folderDirectories.Where(path => IsInMediaFolder(path, recursive: query.Length > 0))
            .Select(path => new MediaDirectory(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)), path))
            .Where(directory => Matches(directory.Name));
        var sorted = _workspace.MediaSortDescending
            ? filtered.OrderByDescending(cue => cue.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(cue => cue.FilePath)
            : filtered.OrderBy(cue => cue.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(cue => cue.FilePath);
        _refreshingMedia = true;
        try
        {
            _mediaView.Clear();
            foreach (var cue in sorted) _mediaView.Add(cue);
            _mediaDirectoriesView.Clear();
            foreach (var directory in _workspace.MediaSortDescending
                ? directories.OrderByDescending(directory => directory.Name, StringComparer.CurrentCultureIgnoreCase)
                : directories.OrderBy(directory => directory.Name, StringComparer.CurrentCultureIgnoreCase))
                _mediaDirectoriesView.Add(directory);
            MediaList.SelectedItem = _mediaView.FirstOrDefault(cue => cue.Id == selectedId);
            MediaSubfolders.SelectedItem = _mediaDirectoriesView.FirstOrDefault(directory => directory.Path == selectedFolder);
        }
        finally { _refreshingMedia = false; }
        MediaFolderPathText.Text = CurrentMediaPath;
        MediaFolderUpButton.IsEnabled = MediaFolderHomeButton.IsEnabled = _mediaNavigationPath is not null;
        MediaSubfolders.Visibility = _mediaDirectoriesView.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMediaFolderLayout();
        ChooseMediaFolderButton.ToolTip = _activeFolderFilter == 8 ? CurrentFolderPath : "Elegir carpeta";
        ChooseMediaFolderButton.Foreground = (Brush)FindResource(_activeFolderFilter == 8 ? "AccentTextBrush" : "MutedBrush");
        MediaCountText.Text = (_mediaDirectoriesView.Count > 0 ? $"{_mediaDirectoriesView.Count:N0} carpetas · " : "")
            + $"{_mediaView.Count:N0} archivos" + (_folderLoading ? " · Buscando…" : "");
        MediaCountText.ToolTip = _folderError;
        MediaEmptyText.Text = _folderLoading ? "Cargando archivos…" : _folderError
            ?? (query.Length > 0 ? "Sin resultados" : "No hay archivos multimedia en esta carpeta");
        MediaEmptyText.Visibility = _mediaView.Count == 0 && _mediaDirectoriesView.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AddMediaToPlanButton.IsEnabled = MediaList.SelectedItem is Cue;
    }

    private static bool SameMediaPath(string left, string right) => string.Equals(
        Path.TrimEndingDirectorySeparator(left), Path.TrimEndingDirectorySeparator(right), StringComparison.OrdinalIgnoreCase);

    private void UpdateMediaFolderLayout()
    {
        var foldersOnly = _mediaDirectoriesView.Count > 0 && _mediaView.Count == 0;
        var availableHeight = (MediaList.Parent as FrameworkElement)?.ActualHeight ?? 0;
        MediaSubfoldersRow.Height = foldersOnly ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        MediaSubfoldersRow.MaxHeight = foldersOnly ? double.PositiveInfinity : Math.Clamp(availableHeight * .3, 36, 120);
        MediaFilesRow.Height = new GridLength(foldersOnly ? 0 : 1, GridUnitType.Star);
    }

    private bool IsInMediaFolder(string path, bool recursive) => recursive
        ? path.StartsWith(Path.EndsInDirectorySeparator(CurrentMediaPath) ? CurrentMediaPath : CurrentMediaPath + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase)
        : SameMediaPath(Path.GetDirectoryName(path) ?? "", CurrentMediaPath);

    private static bool IsMediaUpKey(KeyEventArgs e) => e.Key == Key.Back && Keyboard.Modifiers == ModifierKeys.None
        || (e.Key == Key.System ? e.SystemKey : e.Key) == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt;

    private void NavigateMediaFolder(string path)
    {
        if (!SameMediaPath(path, CurrentFolderPath) && !_folderDirectories.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
        _mediaNavigationPath = SameMediaPath(path, CurrentFolderPath) ? null : path;
        MediaSearch.Clear();
        RefreshMedia();
    }

    private void MediaFolderHomeClick(object sender, RoutedEventArgs e) => NavigateMediaFolder(CurrentFolderPath);
    private void MediaFolderUpClick(object sender, RoutedEventArgs e)
    {
        if (_mediaNavigationPath is not null) NavigateMediaFolder(Path.GetDirectoryName(_mediaNavigationPath) ?? CurrentFolderPath);
    }
    private void MediaSubfolderSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingMedia || MediaSubfolders.SelectedItem is null) return;
        MediaList.SelectedItem = null;
    }
    private void MediaSubfolderDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || e.ChangedButton != MouseButton.Left
            || ContentRowAt(MediaSubfolders, e.OriginalSource)?.DataContext is not MediaDirectory directory) return;
        e.Handled = true;
        NavigateMediaFolder(directory.Path);
    }
    private void MediaSubfolderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && MediaSubfolders.SelectedItem is MediaDirectory directory)
        { e.Handled = true; NavigateMediaFolder(directory.Path); }
        else if (IsMediaUpKey(e))
        { e.Handled = true; MediaFolderUpClick(sender, e); }
    }

    private void MediaSearchChanged(object sender, TextChangedEventArgs e)
    {
        CancelSearchReset(MediaSearch);
        RefreshMedia();
    }
    private void MediaSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (!_ready) return;
        if (IsMediaUpKey(e) && e.Key != Key.Back) { e.Handled = true; MediaFolderUpClick(sender, e); return; }
        if (e.Key == Key.Escape) { MediaSearch.Clear(); e.Handled = true; return; }
        if (e.Key is not (Key.Enter or Key.Down)) return;
        e.Handled = true;
        if (_mediaView.Count == 0)
        {
            if (_mediaDirectoriesView.Count == 0) return;
            MediaSubfolders.SelectedIndex = 0;
            MediaSubfolders.ScrollIntoView(MediaSubfolders.SelectedItem); MediaSubfolders.UpdateLayout();
            if (MediaSubfolders.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem folderRow) folderRow.Focus();
            return;
        }
        MediaList.SelectedItem ??= _mediaView[0];
        MediaList.ScrollIntoView(MediaList.SelectedItem);
        MediaList.UpdateLayout();
        if (MediaList.ItemContainerGenerator.ContainerFromItem(MediaList.SelectedItem) is ListBoxItem row) row.Focus();
    }
    private void MediaSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _refreshingMedia) return;
        AddMediaToPlanButton.IsEnabled = MediaList.SelectedItem is Cue;
        if (MediaList.SelectedItem is not Cue cue) return;
        MediaSubfolders.SelectedItem = null;
        if (_contentDragSource == MediaList && _contentDragCue is not null && Mouse.LeftButton == MouseButtonState.Pressed) return;
        PrepareCue(cue);
    }
    private void MediaDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || e.ChangedButton != MouseButton.Left || ContentRowAt(MediaList, e.OriginalSource)?.DataContext is not Cue cue) return;
        e.Handled = true;
        PrepareCue(cue); PlayFileFromInput();
    }
    private void MediaListKeyDown(object sender, KeyEventArgs e)
    {
        if (IsMediaUpKey(e))
        { e.Handled = true; MediaFolderUpClick(sender, e); return; }
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        { MediaSearch.Focus(); MediaSearch.SelectAll(); e.Handled = true; return; }
        if (_workspace.MediaViewMode != "List" && Keyboard.Modifiers == ModifierKeys.None && MediaList.Items.Count > 0)
        {
            var panel = DragVisualChild<MediaTilePanel>(MediaList);
            var columns = Math.Max(1, panel?.Columns ?? 1);
            var current = MediaList.SelectedIndex;
            var page = columns * Math.Max(1, (int)((panel?.ViewportHeight ?? 160) / (panel?.ItemHeight ?? 160)));
            int? next = e.Key switch { Key.Left => current - 1, Key.Right => current + 1,
                Key.Up => current - columns, Key.Down => current + columns, Key.Home => 0,
                Key.End => MediaList.Items.Count - 1, Key.PageUp => current - page, Key.PageDown => current + page, _ => null };
            if (next is not null)
            {
                e.Handled = true;
                MediaList.SelectedIndex = Math.Clamp(current < 0 && e.Key != Key.End ? 0 : next.Value, 0, MediaList.Items.Count - 1);
                MediaList.ScrollIntoView(MediaList.SelectedItem); MediaList.UpdateLayout();
                if (MediaList.ItemContainerGenerator.ContainerFromItem(MediaList.SelectedItem) is ListBoxItem row) row.Focus();
                return;
            }
        }
        if (e.Key != Key.Enter || e.IsRepeat || MediaList.SelectedItem is not Cue cue) return;
        e.Handled = true; PrepareCue(cue); PlayFileFromInput();
    }
    private void AddMediaToPlanClick(object sender, RoutedEventArgs e)
    { if (MediaList.SelectedItem is Cue cue) AddToPlan(cue); }

    private void MediaViewClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string mode }) SetMediaView(mode, save: true); }
    private void SetMediaView(string? mode, bool save)
    {
        var thumbnails = mode != "List";
        _workspace.MediaViewMode = thumbnails ? "Thumbnails" : "List";
        MediaList.ItemsPanel = (ItemsPanelTemplate)FindResource(thumbnails ? "MediaTilesPanel" : "MediaRowsPanel");
        MediaList.ItemTemplate = (DataTemplate)FindResource(thumbnails ? "MediaTileTemplate" : "MediaRowTemplate");
        MediaList.ItemContainerStyle = (Style)FindResource(thumbnails ? "MediaTileItem" : "CompactCueRow");
        MediaTilesViewButton.Background = (Brush)FindResource(thumbnails ? "SelectedBrush" : "CanvasBrush");
        MediaTilesViewButton.Foreground = (Brush)FindResource(thumbnails ? "AccentTextBrush" : "MutedBrush");
        MediaListViewButton.Background = (Brush)FindResource(thumbnails ? "CanvasBrush" : "SelectedBrush");
        MediaListViewButton.Foreground = (Brush)FindResource(thumbnails ? "MutedBrush" : "AccentTextBrush");
        if (save) SaveWorkspace();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!_closing && MediaList.SelectedItem is { } selected) MediaList.ScrollIntoView(selected);
        });
    }
    private void MediaSortClick(object sender, RoutedEventArgs e)
    {
        _workspace.MediaSortDescending = !_workspace.MediaSortDescending;
        UpdateMediaSortButton(); RefreshMedia(); SaveWorkspace();
    }
    private void UpdateMediaSortButton() => MediaSortButton.Content = _workspace.MediaSortDescending ? "Z–A" : "A–Z";

    private void MediaPanelSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (MediaList is null) return;
        var narrow = e.NewSize.Width < 260;
        Grid.SetColumnSpan(MediaSearch, narrow ? 4 : 1);
        Grid.SetColumnSpan(MediaSearchHint, narrow ? 4 : 1);
        foreach (var button in new[] { MediaListViewButton, MediaTilesViewButton, MediaRefreshButton })
            Grid.SetRow(button, narrow ? 1 : 0);
    }
}
