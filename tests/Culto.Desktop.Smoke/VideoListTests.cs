using System.IO;
using System.Windows;
using System.Windows.Controls;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Services;
using Culto.Desktop.Projection;

internal static partial class Program
{
    private static void RunVideoListTests(MainWindow window)
    {
        if (Environment.GetCommandLineArgs().Contains("--playlist-audio")) { RunPlaylistAudioTests(window); return; }
        window.Topmost = true; window.Activate();
        var workspace=Field<WorkspaceData>(window,"_workspace");
        var session=Field<PresentationSession>(window,"_session");
        Cue Video(string title)=>new(){Kind=CueKind.Video,Title=title,FilePath=Path.Combine(AppContext.BaseDirectory,"fixtures","test.mkv")};
        var a=Video("List A");var b=Video("List B");var external=Video("External");
        var set=new SavedSet{Name="Saved playlist",Items=[a,b]};
        workspace.VideoCollections.Add(set);Call(window,"RefreshVideoLists",set);
        ((Slider)window.FindName("VolumeSlider")).Value=0;
        var items=Field<ListBox>(window,"_videoListItems");
        var after=Field<CheckBox>(window,"_videoListAfter");
        Test("Video list appears in source tabs and supports persistent remove and reorder",()=>
        {
            Call(window,"ActivateWorkspacePanel","playlists");window.UpdateLayout();
            Check(items.IsVisible,"Playlist tab is unavailable");
            items.SelectedItem=b;Call(window,"EditVideoList",-1,false);
            Check(set.Items[0].Id==b.Id,"Reorder failed");
            Call(window,"EditVideoList",1,false);
            var disposable=Video("Remove me");set.Items.Add(disposable);Call(window,"RefreshVideoListItems");items.SelectedItem=disposable;
            Call(window,"EditVideoList",0,true);
            Check(set.Items.Count==2 && new WorkspaceStore().Load().VideoCollections.Single(s=>s.Id==set.Id).Items.Count==2,"Remove was not persisted");
        });
        Test("Playlist drag reorders persist without changing playback or duplicating videos", () =>
        {
            Check(items.AllowDrop, "Playlist does not accept drag reordering");
            SetField(window, "_videoListDragCue", a); SetField(window, "_videoListDragList", set.Id);
            var data = new DataObject("CultoStudio.VideoListMove", a.Id.ToString());
            Check((bool)Call(window, "DropVideoListItem", data, new Point(10, items.ActualHeight - 2))!, "Playlist rejected an internal drag");
            Check(!(bool)Call(window, "DropVideoListItem", new DataObject(DataFormats.Text, "foreign"), new Point())!, "Playlist accepted an unrelated drag");
            SetField(window, "_videoListDragCue", null); SetField(window, "_videoListDragList", null);
            Check(set.Items.Select(cue => cue.Id).SequenceEqual(new[] { b.Id, a.Id }), "Drag did not move the earlier item below the current position");
            Check(new WorkspaceStore().Load().VideoCollections.Single(list => list.Id == set.Id).Items.Select(cue => cue.Id).SequenceEqual(new[] { b.Id, a.Id }), "Drag order was not saved");
            Call(window, "MoveVideoListItem", a, 0);
            Check(set.Items.Count == 2 && set.Items[0].Id == a.Id, "Drag duplicated or lost an item");
        });
        Test("Media context menu directly appends the clicked video without choosing a list",()=>
        {
            var before=session.Live;var prepared=session.Prepared;
            var menu=(ContextMenu)Call(window,"BuildMediaPlaylistMenu",external)!;
            var add=menu.Items.OfType<MenuItem>().Single(item => item.Header?.ToString() == "Añadir a lista de reproducción");
            Check(add.Header?.ToString()=="Añadir a lista de reproducción","Missing media playlist action");
            menu.PlacementTarget=window;menu.IsOpen=true;menu.UpdateLayout();
            Check(!add.HasItems,"Adding to the queue still requires choosing or creating a list");
            add.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen=false;
            Check(set.Items.Count==3 && set.Items.Last().FilePath==external.FilePath && set.Items.Last().Id!=external.Id,"Wrong file or shared identity added");
            Check(ReferenceEquals(before,session.Live) && ReferenceEquals(prepared,session.Prepared),"Adding media changed playback or preview");
            Check(new WorkspaceStore().Load().VideoCollections.Single(s=>s.Id==set.Id).Items.Count==3,"Context addition was not saved");
            Check(((MenuItem)((ContextMenu)Call(window,"BuildMediaPlaylistMenu",new Cue{Kind=CueKind.Image})!).Items[0]).IsEnabled==false,"Nonvideo can enter playlist");
            set.Items.RemoveAt(2);Call(window,"SaveWorkspace");Call(window,"RefreshVideoListItems");
        });
        Test("Empty library automatically gets one reusable queue without a name prompt",()=>
        {
            var saved=workspace.VideoCollections.ToList();
            workspace.VideoCollections.Clear();Call(window,"RefreshVideoLists",new object?[]{null});
            var menu=(ContextMenu)Call(window,"BuildMediaPlaylistMenu",external)!;
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(workspace.VideoCollections.Count==1 && workspace.VideoCollections[0].Items.Count==2,"Queue was not automatically created and reused");
            Check(new WorkspaceStore().Load().VideoCollections.Single().Items.Count==2,"Automatic queue was not persisted");
            workspace.VideoCollections=saved;Call(window,"RefreshVideoLists",set);Call(window,"SaveWorkspace");
        });
        Test("Playlist advances once at natural video end and stops at its last video",()=>
        {
            items.SelectedItem=a;Call(window,"PlaySelectedVideoListItem");
            var output=Field<ProjectionSurface>(window,"_output");
            Until(()=>output.IsPlaying && !output.IsTransitioning,"List A did not start");
            output.Seek(.9);
            Until(()=>session.Live?.Id==b.Id && output.IsPlaying && !output.IsTransitioning,"List did not advance to B");
            Check(((OrderListBox)items).IsCuePlayed(a.Id), "Finished video A was not marked as played");
            Check(!((OrderListBox)items).IsCuePlayed(b.Id), "Currently playing video B was prematurely marked as played");
            items.UpdateLayout();
            var rowA = (ListBoxItem)items.ItemContainerGenerator.ContainerFromItem(a);
            Check(OrderListBox.GetIsPlayed(rowA) && !OrderListBox.GetIsLive(rowA), "Row A did not expose played visual state");
            var rootA = Descendants(rowA).OfType<Grid>().FirstOrDefault(g => g.Name == "OrderItemRoot");
            var titleA = Descendants(rowA).OfType<TextBlock>().FirstOrDefault(t => t.Name == "OrderTitle");
            Check(rootA is { Opacity: < 0.7 }, "Played row A was not dimmed");
            Check(titleA?.TextDecorations.Any(d => d.Location == TextDecorationLocation.Strikethrough) == true, "Played row A title was not struck through");
            output.Seek(.9);Until(()=>output.HasEnded || session.IsBlackout,"List B did not end");
            Call(window,"AdvanceVideoListIfEnded");Check(session.Live?.Id==b.Id,"List restarted after its last video");
            Until(()=>session.IsBlackout && output.DisplayedBlackout && !output.IsTransitioning,"Last list video did not transition to black");
            Check(((OrderListBox)items).IsCuePlayed(b.Id), "Last playlist video B was not marked as played");
            Check(((OrderListBox)items).LiveCueId is null, "Finished last video B kept live highlight over played styling");
            Check(output.PresentedTransitions.Kind==workspace.Transitions.Normalize().Kind,"End of list ignored configured transition");
            Call(window,"AdvanceVideoListIfEnded");
            Check(session.IsBlackout,"Repeated end check restored the picture");
        });
        Test("Moving an already played video below the live item queues it again without restarting playback", () =>
        {
            var c = Video("List C");
            set.Items = [a, b, c]; Call(window, "RefreshVideoListItems");
            try
            {
                items.SelectedItem = a; Call(window, "PlaySelectedVideoListItem");
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => output.IsPlaying && !output.IsTransitioning, "Requeue fixture did not start");
                output.Seek(.9);
                Until(() => session.Live?.Id == b.Id && output.IsPlaying && !output.IsTransitioning, "Requeue fixture did not advance to B");
                Check(((OrderListBox)items).IsCuePlayed(a.Id), "Video A was not marked played before reordering");
                var decoder = output.ActiveSurface;
                Call(window, "MoveVideoListItem", a, 1);
                Check(!((OrderListBox)items).IsCuePlayed(a.Id), "Re-queued video A kept its played mark after moving below live");
                Check(ReferenceEquals(decoder, output.ActiveSurface) && output.IsPlaying && session.Live?.Id == b.Id,
                    "Reordering interrupted or replaced the currently playing video");
                Call(window, "UpdateUsabilityState"); window.UpdateLayout();
                Check(((OrderListBox)items).LiveCueId == b.Id, "Playlist does not distinguish the live video from the dragged selection");
                output.Seek(.9);
                Until(() => session.Live?.Id == a.Id && output.IsPlaying && !output.IsTransitioning, "Moved video did not play again after B");
                output.Seek(.9);
                Until(() => session.Live?.Id == c.Id && output.IsPlaying && !output.IsTransitioning, "Playback did not continue in the edited order");
            }
            finally { Call(window, "CloseOutput"); set.Items = [a, b]; Call(window, "SaveWorkspace"); Call(window, "RefreshVideoListItems"); }
        });
        Test("Clear list button empties the active playlist, resets played marks and preserves live output", () =>
        {
            var clearButton = Field<Button>(window, "_videoListClearButton");
            Check(clearButton is not null && clearButton.Content?.ToString() == "Limpiar lista" && clearButton.IsEnabled, "Clear list button missing or disabled");
            Call(window, "PrepareCue", external, null); Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            Until(() => output.IsPlaying && !output.IsTransitioning && output.DisplayedCue?.Id == external.Id, "External live video did not start before clear test");
            Check((bool)Call(window, "ClearVideoList")!, "ClearVideoList returned false");
            Check(set.Items.Count == 0 && items.Items.Count == 0, "Playlist was not emptied");
            Check(!clearButton!.IsEnabled, "Clear list button stayed enabled when playlist was empty");
            Check(new WorkspaceStore().Load().VideoCollections.Single(s => s.Id == set.Id).Items.Count == 0, "Cleared playlist was not persisted");
            Check(session.Live?.Id == external.Id && output.IsPlaying, "Clearing the playlist interrupted the live output");
            set.Items = [a, b]; Call(window, "SaveWorkspace"); Call(window, "RefreshVideoListItems");
            Check(clearButton.IsEnabled, "Clear list button did not re-enable after repopulating");
        });
        Test("External projection cancels the list until explicitly enabled for its ending",()=>
        {
            items.SelectedItem=a;Call(window,"PlaySelectedVideoListItem");
            Call(window,"PrepareCue",external,null);Call(window,"ProjectPrepared");
            var output=Field<ProjectionSurface>(window,"_output");
            Until(()=>output.IsPlaying && !output.IsTransitioning && output.DisplayedCue?.Id==external.Id,"External video did not start");
            Check(Field<VideoListPlayback>(window,"_videoListPlayback").ListId is null,"External video did not cancel continuation");
            items.SelectedItem=b;after.IsChecked=true;
            Check(after.IsChecked==true,"After-current option could not arm");
            items.SelectedItem = a; Call(window, "MoveVideoListItem", a, 1);
            Check(after.IsChecked == true && Field<VideoListPlayback>(window, "_videoListPlayback").ExpectedId == external.Id,
                "Moving another row cancelled the explicitly queued continuation");
            Call(window,"AppendToVideoQueue",Video("Queued while waiting"));
            Check(after.IsChecked==true && Field<VideoListPlayback>(window,"_videoListPlayback").ExpectedId==external.Id,
                "Appending to the queue cancelled the explicit continuation");
            output.Seek(.9);Until(()=>session.Live?.Id==b.Id,"Explicit continuation after external video did not run");
        });
        Test("A standalone media video also transitions to black at its end",()=>
        {
            var unrelated=Video("Unrelated ending");
            Call(window,"PrepareCue",unrelated,null);Call(window,"ProjectPrepared");
            var output=Field<ProjectionSurface>(window,"_output");
            Until(()=>output.DisplayedCue?.Id==unrelated.Id && output.IsPlaying && !output.IsTransitioning,"Unrelated video did not start");
            output.Seek(.9);Until(()=>output.HasEnded || session.IsBlackout,"Unrelated video did not finish");
            Call(window,"AdvanceVideoListIfEnded");
            Until(()=>session.IsBlackout && output.DisplayedBlackout && !output.IsTransitioning,"Standalone video kept its last frame");
        });
        Test("Closing archives the active video queue into saved lists, empties it, avoids duplicates, and supports load/delete", () =>
        {
            var savedCollections = workspace.VideoCollections.ToList();
            var savedActiveId = workspace.ActiveVideoListId;
            try
            {
                var working = SavedSet.Capture("Lista de reproducci\u00f3n", [Video("Close A"), Video("Close B")]);
                workspace.VideoCollections = [working];
                workspace.ActiveVideoListId = working.Id;
                Call(window, "RefreshVideoLists", working);
                Call(window, "SaveWorkspace");

                Call(window, "ArchiveAndClearActiveVideoListOnClose");
                Call(window, "SaveWorkspace");

                Check(working.Items.Count == 0 && items.Items.Count == 0, "Working queue was not cleared on close");
                Check(workspace.ActiveVideoListId == working.Id, "ActiveVideoListId did not stay on the empty working queue");
                var archived = workspace.VideoCollections.SingleOrDefault(s => s.Id != working.Id);
                Check(archived is not null && archived.Name.StartsWith("Lista de videos \u00b7 ", StringComparison.Ordinal),
                    "Archived saved list was not created with timestamped name");
                Check(archived!.Items.Select(c => c.Title).SequenceEqual(new[] { "Close A", "Close B" }),
                    "Archived saved list did not preserve the videos in order");

                var reloaded = new WorkspaceStore().Load();
                Check(reloaded.ActiveVideoListId == working.Id
                    && reloaded.VideoCollections.Single(s => s.Id == working.Id).Items.Count == 0
                    && reloaded.VideoCollections.Single(s => s.Id == archived.Id).Items.Count == 2,
                    "Archived list and empty queue were not persisted to workspace.json");

                Check((bool)Call(window, "LoadSavedVideoListIntoQueue", archived.Id)!, "Loading archived list into active queue failed");
                Check(working.Items.Count == 2 && items.Items.Count == 2, "Loaded archived list did not populate the active queue");
                Check(working.Items[0].Id != archived.Items[0].Id && archived.Items.Count == 2,
                    "Loading archived list mutated or shared cue instances with the saved list");

                Call(window, "ArchiveAndClearActiveVideoListOnClose");
                Call(window, "SaveWorkspace");
                Check(working.Items.Count == 0, "Reloaded queue was not cleared on second close");
                Check(workspace.VideoCollections.Count == 2, "Second close created a duplicate saved list for the same video sequence");

                Check((bool)Call(window, "DeleteSavedVideoList", archived.Id, false)!, "Deleting saved list returned false");
                Check(workspace.VideoCollections.All(s => s.Id != archived.Id), "Saved list was not removed from workspace");
                Check(new WorkspaceStore().Load().VideoCollections.All(s => s.Id != archived.Id), "Deleted saved list remained in workspace.json");
            }
            finally
            {
                workspace.VideoCollections = savedCollections;
                workspace.ActiveVideoListId = savedActiveId;
                Call(window, "RefreshVideoLists", set);
                Call(window, "SaveWorkspace");
            }
        });
        Call(window,"CloseOutput");
        Call(window,"ActivateWorkspacePanel","playlists");window.UpdateLayout();
        CaptureDesignWindow(window,Path.Combine(Environment.CurrentDirectory,".tools","video-list.png"));
    }
}
