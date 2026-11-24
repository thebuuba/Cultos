using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;

internal static partial class Program
{
    private static void RunReportedInputTests(MainWindow window)
    {
        ((Slider)window.FindName("VolumeSlider")).Value = 0;
        Test("Bible search can replace the entire reference through its search shortcut", () =>
        {
            Call(window, "SelectContentSource", 1);
            var query = (TextBox)window.FindName("BibleQuery");
            query.Text = "2 Tesalonicenses 3:16-18";
            Call(window, "FocusContentSourceSearch");
            Check(query.SelectedText == "2 Tesalonicenses 3:16-18", "Search shortcut selects only one reference segment");
            query.SelectedText = "Juan 1:1";
            Check(query.Text == "Juan 1:1", "Replacing the search left part of the old reference");
        });
        Test("Bible search mouse press leaves ordinary caret and drag selection available", () =>
        {
            var query = (TextBox)window.FindName("BibleQuery");
            query.Text = "Juan 3:16-17";
            query.UpdateLayout();
            var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent, Source = query };
            query.RaiseEvent(press);
            Check(!press.Handled, "Segment selection consumes the mouse press needed for dragging");
        });
        Test("Media search matches accented titles and filenames in either direction", () =>
        {
            var previous = Field<IReadOnlyList<Cue>>(window, "_folderItems");
            var query = (TextBox)window.FindName("MediaSearch");
            var oldQuery = query.Text;
            var folderRoot = Field<Dictionary<int, string>>(window, "_folderPaths")[Field<int>(window, "_activeFolderFilter")];
            var cues = new[]
            {
                new Cue { Kind = CueKind.Video, Title = "Canción de adoración", FilePath = Path.Combine(folderRoot, "cancion.mp4") },
                new Cue { Kind = CueKind.Video, Title = "Otro", FilePath = Path.Combine(folderRoot, "BENDICIÓN.mp4") },
                new Cue { Kind = CueKind.Video, Title = "Jesus", FilePath = Path.Combine(folderRoot, "normal.mp4") },
                new Cue { Kind = CueKind.Video, Title = "Sin coincidencia", FilePath = Path.Combine(folderRoot, "otro.mp4") }
            };
            try
            {
                SetField(window, "_folderItems", cues);
                foreach (var (search, expected) in new[] { ("cancion", 0), ("bendicion", 1), ("JESÚS", 2), ("adoracio\u0301n", 0) })
                {
                    query.Text = search; Call(window, "RefreshMedia");
                    var matches = Field<ObservableCollection<Cue>>(window, "_mediaView");
                    Check(matches.Count == 1 && matches[0].Id == cues[expected].Id, "Accent-insensitive search failed for " + search);
                }
            }
            finally { SetField(window, "_folderItems", previous); query.Text = oldQuery; Call(window, "RefreshMedia"); }
        });
        Test("Transition settings opening keeps presenting video frames", () =>
        {
            var session = Field<PresentationSession>(window, "_session");
            var workspace = Field<Culto.Desktop.Services.WorkspaceData>(window, "_workspace");
            workspace.Transitions = new TransitionOptions { Kind = "Cut" };
            var cue = new Cue { Kind = CueKind.Video, Title = "Continuity test", FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") };
            Call(window, "PrepareCue", cue, null); Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            output.Loop = true;
            output.PlaybackError += message => Console.WriteLine("PLAYBACK ERROR " + message);
            try { Until(() => output.IsPlaying && output.Position > .15 && !output.IsTransitioning, "Video did not start"); }
            finally { Console.WriteLine($"VIDEO displayed={output.DisplayedCue?.Title} playing={output.IsPlaying} position={output.Position} transition={output.IsTransitioning} status={((TextBlock)window.FindName("StatusText")).Text}"); }
            var video = Field<object>(output, "_compositedVideo");
            var frameEvent = video.GetType().GetEvent("FramePresented")!;
            var watch = Stopwatch.StartNew();
            var last = watch.Elapsed.TotalMilliseconds;
            var gaps = new List<double>();
            Action presented = () => { var now = watch.Elapsed.TotalMilliseconds; gaps.Add(now - last); last = now; };
            frameEvent.AddEventHandler(video, presented);
            var closed = false;
            var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            closeTimer.Tick += (_, _) =>
            {
                var dialog = Application.Current.Windows.OfType<TransitionDialog>().FirstOrDefault();
                if (dialog is null) return;
                closeTimer.Stop(); dialog.Close(); closed = true;
            };
            try
            {
                PumpFor(350); gaps.Clear(); last = watch.Elapsed.TotalMilliseconds;
                closeTimer.Start();
                Call(window, "TransitionSettingsClick", window, new RoutedEventArgs());
                PumpFor(250);
                Console.WriteLine($"TRANSITION opening frame gaps: max={gaps.DefaultIfEmpty().Max():0.0}ms frames={gaps.Count}");
                Check(closed && session.Live?.Id == cue.Id && output.IsPlaying, "Opening settings interrupted playback");
                Check(gaps.Count > 8 && gaps.Max() < 150, "Opening settings stalled displayed video for " + gaps.DefaultIfEmpty().Max().ToString("0.0") + "ms");
            }
            finally { closeTimer.Stop(); frameEvent.RemoveEventHandler(video, presented); Call(window, "CloseOutput"); }
        });
    }
}
