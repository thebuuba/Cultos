using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Culto.Remote;

internal static partial class Program
{
    private static void RunRemoteOrderTests(MainWindow window)
    {
        var plan = Field<ObservableCollection<Cue>>(window, "_plan");
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var session = Field<PresentationSession>(window, "_session");
        var oldPlan = plan.ToArray();
        var oldName = ((TextBox)window.FindName("PlanNameBox")).Text;
        var first = new Cue { Title = "Bienvenida remota", Body = "Cuerpo privado de prueba", Notes = "Notas privadas de prueba" };
        var second = new Cue { Title = "Lectura remota", Kind = CueKind.Bible, Body = "Lectura de prueba", Reference = "Juan 3:16" };
        var third = new Cue { Title = "Despedida remota", Body = "Fin" };
        var libraryOnly = new Cue { Title = "Solo biblioteca", Body = "No pertenece al orden" };
        RemoteSnapshot State() => (RemoteSnapshot)Call(window, "BuildRemoteState")!;
        CommandResult Command(string action, string? cueId = null) =>
            (CommandResult)Call(window, "ExecuteRemote", new RemoteCommand(action, Guid.NewGuid().ToString("N"), CueId: cueId))!;
        void ResetPlan()
        {
            Call(window, "CloseOutput");
            plan.Clear(); plan.Add(first); plan.Add(second); plan.Add(third);
            Call(window, "UpdatePlanCount");
            Call(window, "PrepareCue", first, null);
        }

        try
        {
            workspace.Library.Add(libraryOnly);
            Test("Closing a blacked-out projection publishes closed rather than hidden output", () =>
            {
                ResetPlan(); Call(window, "ProjectPrepared"); Call(window, "ToggleBlackout");
                Check(State().IsBlackout, "Fixture did not enter blackout");
                Call(window, "CloseOutput");
                var closed = State();
                Check(!closed.HasOutput && !closed.IsBlackout && !closed.IsBackground && closed.LiveBody is null,
                    "Closed output retains a misleading blackout or live preview");
            });
            Test("Remote snapshot follows the actual edited order and exposes only cue summaries", () =>
            {
                ResetPlan();
                ((TextBox)window.FindName("PlanNameBox")).Text = "Culto remoto de prueba";
                plan.Move(2, 0);
                Call(window, "PrepareCue", second, null);
                var state = State();
                Check(state.PlanName == "Culto remoto de prueba", "Remote plan title is stale");
                Check(state.Order is not null && state.Order.Select(c => c.Id).SequenceEqual(new[]
                    { third.Id.ToString(), first.Id.ToString(), second.Id.ToString() }), "Remote order is stale or uses the library/deck");
                Check(state.Order![1].Title == "Bienvenida remota" && state.Order[2].Kind == "Bible", "Cue summaries lost title or kind");
                Check(state.PreparedCueId == second.Id.ToString() && state.LiveCueId is null, "Prepared and closed-output markers disagree with the console");
                Check(!state.HasOutput && !state.HasExternalOutput && !state.IsBackground, "Closed output is reported as active");
                var payload = JsonSerializer.Serialize(state.Order);
                Check(!payload.Contains("Cuerpo privado") && !payload.Contains("Notas privadas") && !payload.Contains("FilePath"), "Order payload leaks cue contents or local file paths");
                plan.Remove(first);
                Check(State().Order!.Select(c => c.Id).SequenceEqual(new[] { third.Id.ToString(), second.Id.ToString() }), "Remote snapshot retained a removed cue");
            });

            Test("Remote cue activation projects the chosen plan item without HDMI", () =>
            {
                ResetPlan();
                var result = Command("cue", second.Id.ToString());
                Check(result.Success && session.Live?.Id == second.Id && session.Prepared?.Id == second.Id, "Remote cue did not prepare and project the chosen item");
                Check(Field<ProjectionSurface?>(window, "_output") is not null && Field<ProjectionWindow?>(window, "_outputWindow") is null,
                    "Remote activation requires HDMI or opened an external window");
                var state = State();
                Check(state.HasOutput && !state.HasExternalOutput && state.LiveCueId == second.Id.ToString()
                    && state.PreparedCueId == second.Id.ToString() && !state.IsBackground && !state.IsBlackout,
                    "Remote live markers do not match the local projection");
            });

            Test("Remote preparation changes preview without opening or changing live output", () =>
            {
                ResetPlan();
                Check(Command("prepare", second.Id.ToString()).Success, "Plan item could not be prepared remotely");
                Check(!State().HasOutput && session.Prepared?.Id == second.Id, "Preparing opened output or selected the wrong item");
                Check(State().PreparedBody == second.Body && State().PreparedReference == second.Reference,
                    "Prepared Bible preview omitted its text or reference");
                Check(Field<IReadOnlyList<Cue>?>(window, "_preparedReading") is null, "A plan item acquired an unrelated Bible reading");
                Check(Command("cue", first.Id.ToString()).Success, "Could not activate live fixture");
                var live = session.Live; var output = Field<ProjectionSurface>(window, "_output");
                Check(Command("prepare", second.Id.ToString()).Success && ReferenceEquals(live, session.Live)
                    && ReferenceEquals(output, Field<ProjectionSurface>(window, "_output")), "Preparing replaced the live output");
                Check(Command("prepare", third.Id.ToString()).Success, "Could not simulate another operator changing the preview");
                SetField(window, "_preparedScene", ((string Id, Guid? CueId)?)("blackout", third.Id));
                Check(!Command("project", second.Id.ToString()).Success && ReferenceEquals(live, session.Live)
                    && session.Prepared?.Id == third.Id && !State().IsBlackout
                    && Field<object?>(window, "_preparedScene") is not null,
                    "A stale project request activated the changed preview or consumed its scene intent");
                Call(window, "PrepareCue", third, null);
                Check(Command("project", third.Id.ToString()).Success && session.Live?.Id == third.Id,
                    "Project rejected the current prepared ID");
                Check(Command("prepare", second.Id.ToString()).Success && Command("project").Success && session.Live?.Id == second.Id,
                    "Legacy project without an expected ID stopped working");
            });

            Test("Remote preparation rejects unknown missing and private items without changing preview", () =>
            {
                ResetPlan();
                var note = new Cue { Title = "Consejo confidencial para mañana", Kind = CueKind.Note, Body = "Secreto", Reference = "Privado" };
                var missing = new Cue { Title = "Video ausente", Kind = CueKind.Video,
                    FilePath = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "absent.mp4") };
                plan.Add(note); plan.Add(missing);
                var prepared = session.Prepared;
                foreach (var id in new[] { (string?)null, "invalid", Guid.NewGuid().ToString(), note.Id.ToString(), missing.Id.ToString() })
                    Check(!Command("prepare", id).Success && ReferenceEquals(prepared, session.Prepared) && !State().HasOutput,
                        "Rejected preparation changed preview or opened output");
                Call(window, "PrepareCue", note, null);
                Check(State().PreparedTitle == "Nota privada" && State().PreparedBody is null && State().PreparedReference is null,
                    "Private note title or text leaked into prepared content");
                Check(!Command("project", note.Id.ToString()).Success && !State().HasOutput, "A prepared private note was projected");
            });

            Test("Remote next and previous follow reordered plan boundaries", () =>
            {
                ResetPlan(); plan.Move(2, 1); // first, third, second
                Check(Command("cue", third.Id.ToString()).Success, "Could not activate middle cue");
                Check(Command("next").Success && session.Live?.Id == second.Id, "Next ignored the edited order");
                var live = session.Live;
                Check(!Command("next").Success && ReferenceEquals(session.Live, live), "Next at the end changed output or reported success");
                Check(Command("previous").Success && session.Live?.Id == third.Id, "Previous ignored the edited order");
                Check(Command("previous").Success && session.Live?.Id == first.Id, "Previous missed the first item");
                live = session.Live;
                Check(!Command("previous").Success && ReferenceEquals(session.Live, live), "Previous at the start changed output or reported success");
            });

            Test("Remote navigation follows an overlaid clock without replacing the visible cue", () =>
            {
                ResetPlan();
                var clock = new Cue { Title = "Reloj del orden", Clock = new() { Overlay = true } };
                plan.Insert(1, clock);
                Check(Command("cue", first.Id.ToString()).Success, "Could not project the first item");
                Check(Command("next").Success, "Advancing to a clock overlay was incorrectly reported as unchanged");
                var state = State();
                Check(state.LiveCueId == first.Id.ToString() && state.NavigationCueId == clock.Id.ToString(),
                    "Clock overlay lost the visible cue or failed to publish its navigation position");
                Check(Command("previous").Success && session.Live?.Id == first.Id && State().NavigationCueId == first.Id.ToString(),
                    "Returning from the overlay to its unchanged base cue was incorrectly rejected");
                Check(Command("next").Success && State().NavigationCueId == clock.Id.ToString(), "Could not return to the clock");
                Check(Command("next").Success && session.Live?.Id == second.Id && State().NavigationCueId == second.Id.ToString(),
                    "Next repeated the clock instead of advancing from its position");
                Check(Command("previous").Success && State().NavigationCueId == clock.Id.ToString() && State().LiveCueId == second.Id.ToString(),
                    "Previous did not navigate to the overlay while preserving the current image");

                Call(window, "PrepareCue", libraryOnly, null); Call(window, "ProjectPrepared");
                Check(Command("cue", clock.Id.ToString()).Success, "Could not overlay the clock on library content");
                state = State();
                Check(state.LiveCueId == libraryOnly.Id.ToString() && state.NavigationCueId == clock.Id.ToString(),
                    "A clock over content outside the order has no remote navigation position");
                Check(Command("next").Success && session.Live?.Id == second.Id, "A clock over library content could not advance through the order");
                Call(window, "CloseOutput");
                Check(State().NavigationCueId is null, "Closed output kept a navigation cursor");
                session.RestoreOutput(null, false, false);
                Check(Command("cue", clock.Id.ToString()).Success && State().LiveCueId is null && State().NavigationCueId == clock.Id.ToString(),
                    "A clock projected before other content did not publish its position");
                Check(Command("previous").Success && session.Live?.Id == first.Id, "A clock with no base cue could not go to the previous order item");
                Call(window, "CloseOutput"); session.RestoreOutput(null, false, false);
                Check(Command("cue", clock.Id.ToString()).Success, "Could not project a clock without a base cue");
                Check(Command("next").Success && session.Live?.Id == second.Id, "A clock with no base cue repeated itself instead of advancing");
            });

            Test("Clock order navigation takes priority over a program title behind it", () =>
            {
                ResetPlan();
                var image = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "remote-title.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 30, 80, 40, 255 }, 4)));
                using (var stream = File.Create(image)) encoder.Save(stream);
                var title = new Cue { Title = "Tema del programa", Kind = CueKind.Image, FilePath = image, ProgramTitle = new(image, image) };
                var clock = new Cue { Title = "Reloj del orden", Clock = new() { Overlay = true } };
                plan.Clear(); plan.Add(title); plan.Add(clock); plan.Add(second);
                Check(Command("cue", title.Id.ToString()).Success && State().ProgramTitlePage == 0, "Program title fixture did not reach the output");
                Check(Command("cue", clock.Id.ToString()).Success, "Could not overlay the clock on the title");
                Check(State().NavigationCueId == clock.Id.ToString() && State().ProgramTitlePage is null,
                    "The remote still offers title pages instead of the active clock's order navigation");
                Check(Command("next").Success && session.Live?.Id == second.Id, "Clock navigation advanced the title page instead of the order");
            });

            Test("Remote invalid deleted and library-only cue IDs preserve live and prepared output", () =>
            {
                ResetPlan();
                Check(Command("cue", second.Id.ToString()).Success, "Could not activate fixture");
                plan.Remove(third);
                foreach (var id in new[] { (string?)null, "not-a-guid", Guid.NewGuid().ToString(), third.Id.ToString(), libraryOnly.Id.ToString() })
                {
                    var live = session.Live; var prepared = session.Prepared;
                    var output = Field<ProjectionSurface>(window, "_output");
                    Check(!Command("cue", id).Success, "Invalid or unavailable order cue was accepted");
                    Check(ReferenceEquals(live, session.Live) && ReferenceEquals(prepared, session.Prepared)
                        && ReferenceEquals(output, Field<ProjectionSurface>(window, "_output")), "Rejected cue changed live or prepared output");
                }
            });

            Test("Remote unavailable media fails without replacing current projection", () =>
            {
                ResetPlan();
                Check(Command("cue", first.Id.ToString()).Success, "Could not activate fixture");
                var missing = new Cue { Title = "Archivo ausente", Kind = CueKind.Video,
                    FilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.mp4") };
                plan.Add(missing);
                var live = session.Live; var prepared = session.Prepared;
                Check(!Command("cue", missing.Id.ToString()).Success, "Missing media was reported as projected");
                Check(ReferenceEquals(live, session.Live) && ReferenceEquals(prepared, session.Prepared), "Missing media changed output or preview");
            });

            Test("Existing deck cue buttons still project library content outside the order", () =>
            {
                ResetPlan();
                var oldDeck = workspace.Deck;
                try
                {
                    workspace.Deck = [new DeckButton("remote-library-test", "Biblioteca", "#43D9BE", "cue", libraryOnly.Id.ToString())];
                    var command = new RemoteCommand("deck", Guid.NewGuid().ToString("N"), ButtonId: "remote-library-test");
                    var result = (CommandResult)Call(window, "ExecuteRemote", command)!;
                    Check(result.Success && session.Live?.Id == libraryOnly.Id, "Order-only validation broke an existing deck button");
                    Check(State().Order!.All(cue => cue.Id != libraryOnly.Id.ToString()), "Deck activation inserted library content into the order");
                }
                finally { workspace.Deck = oldDeck; }
            });

            Test("Remote catalog searches PC hymns and Bible without preparing until projection", () =>
            {
                ResetPlan();
                var hymn = new Cue { Title = "014 Himno de prueba", HymnNumber = 14, Kind = CueKind.Text, Body = "Himno" };
                workspace.Library.Add(hymn);
                var task = (Task<IReadOnlyList<RemoteCue>>)Call(window, "SearchRemoteCatalog", "hymns", "014")!;
                Wait(task); var result = task.Result.Single(item => item.Id == hymn.Id.ToString());
                Check(session.Live?.Id != hymn.Id, "Searching projected an item");
                Check(Command("prepare", result.Id).Success && session.Prepared?.Id == hymn.Id && !State().HasOutput
                    && State().PreparedBody == hymn.Body, "Catalog preparation omitted the preview or opened output");
                Check(Command("library", result.Id).Success && session.Live?.Id == hymn.Id, "Catalog result did not project");
                var live = session.Live;
                Check(!Command("library", Guid.NewGuid().ToString()).Success && ReferenceEquals(live, session.Live), "Unknown catalog ID replaced output");
                JsonFileStore.Save(Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "biblia.json"), new BibleDocument
                { Name = "Prueba", Attribution = "Sintético", Verses = [new BibleVerse("Juan", 3, 16, "Texto sintético para el mando")] });
                Call(window, "LoadSavedBible");
                var partial = (Task<IReadOnlyList<RemoteCue>>)Call(window, "SearchRemoteCatalog", "bible", "Juan 3:")!; Wait(partial);
                Check(partial.Result.Count == 0, "An unfinished Bible reference failed instead of waiting for more input");
                var bible = (Task<IReadOnlyList<RemoteCue>>)Call(window, "SearchRemoteCatalog", "bible", "Juan 3:16")!; Wait(bible);
                Check(bible.Result.Single().Body == "Texto sintético para el mando", "Bible search has no readable verse");
                var reading = Field<IReadOnlyList<Cue>>(window, "_bibleReading");
                Check(Command("prepare", bible.Result.Single().Id).Success
                    && ReferenceEquals(reading, Field<IReadOnlyList<Cue>?>(window, "_preparedReading")), "Catalog Bible preparation lost its reading context");
                try
                {
                    SetField(window, "_bibleReading", new LazyBibleReading(new BibleCatalog(new BibleDocument
                    { Name = "Vacía", Verses = [new BibleVerse("Génesis", 1, 1, "Otro versículo")] })));
                    Check(Command("prepare", bible.Result.Single().Id).Success && Field<IReadOnlyList<Cue>?>(window, "_preparedReading") is null,
                        "An older catalog verse acquired another Bible version's reading context");
                }
                finally { SetField(window, "_bibleReading", reading); }
                Check(Command("library", bible.Result.Single().Id).Success && session.Live?.Kind == CueKind.Bible, "Remote Bible failed to project");
                workspace.Library.Remove(hymn);
            });

            Test("Remote live hymn search matches number prefixes and unaccented titles", () =>
            {
                var hymns = new[]
                {
                    new Cue { Title = "Himno largo de prueba", HymnNumber = 120 },
                    new Cue { Title = "Cántico Áureo de prueba remota", HymnNumber = 12 },
                    new Cue { Title = "Otro himno de prueba", HymnNumber = 212 }
                };
                workspace.Library.AddRange(hymns);
                try
                {
                    var prefix = (Task<IReadOnlyList<RemoteCue>>)Call(window, "SearchRemoteCatalog", "hymns", "012")!; Wait(prefix);
                    var fixtureMatches = prefix.Result.Where(item => hymns.Any(hymn => hymn.Id.ToString() == item.Id));
                    Check(fixtureMatches.Select(item => item.Id).SequenceEqual(new[] { hymns[1].Id.ToString(), hymns[0].Id.ToString() }),
                        "Number prefixes lost a match, included an unrelated number, or failed to rank the exact hymn first");
                    var title = (Task<IReadOnlyList<RemoteCue>>)Call(window, "SearchRemoteCatalog", "hymns", "cantico aureo de prueba remota")!; Wait(title);
                    Check(title.Result.Single().Id == hymns[1].Id.ToString(), "Typing without accents did not find the hymn title");
                }
                finally { foreach (var hymn in hymns) workspace.Library.Remove(hymn); }
            });

            Test("Remote video searches share a complete snapshot and refresh expired or changed roots", () =>
            {
                var directory = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "remote-catalog");
                var firstFolder = Path.Combine(directory, "first");
                var secondFolder = Path.Combine(directory, "second");
                Directory.CreateDirectory(firstFolder); Directory.CreateDirectory(secondFolder);
                File.WriteAllText(Path.Combine(firstFolder, "Primero.mp4"), "fixture");
                File.WriteAllText(Path.Combine(secondFolder, "Segundo.mp4"), "fixture");
                Task<Cue[]> Scan(string path) => (Task<Cue[]>)Call(window, "GetRemoteVideoFiles", (object)new[] { path })!;
                var first = Scan(firstFolder);
                var overlapping = Scan(firstFolder);
                Check(ReferenceEquals(first, overlapping), "Overlapping keystrokes started duplicate folder scans");
                Wait(Task.WhenAll(first, overlapping));
                Check(first.Result.Single().Title == "Primero", "Initial searches returned an empty or incomplete snapshot");
                var firstId = first.Result.Single().Id;
                File.WriteAllText(Path.Combine(firstFolder, "Nuevo.mp4"), "fixture");
                var cached = Scan(firstFolder); Wait(cached);
                Check(ReferenceEquals(first, cached) && cached.Result.Length == 1, "A successive keystroke rescanned the folder");
                SetField(window, "_remoteVideoExpiresAt", DateTime.MinValue);
                var refreshed = Scan(firstFolder); Wait(refreshed);
                Check(refreshed.Result.Length == 2 && refreshed.Result.Single(item => item.Title == "Primero").Id == firstId,
                    "Expired snapshots missed new files or changed stable catalog IDs");
                var changedRoot = Scan(secondFolder); Wait(changedRoot);
                Check(changedRoot.Result.Single().Title == "Segundo", "Changing the configured folder reused stale catalog results");
            });

            Test("Remote background blackout and closed-output states match the console", () =>
            {
                var oldImages = workspace.BackgroundImages; var oldImage = workspace.BackgroundImagePath;
                var image = Path.Combine(Field<WorkspaceStore>(window, "_store").DirectoryPath, "remote-logo.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 30, 80, 40, 255 }, 4)));
                using (var stream = File.Create(image)) encoder.Save(stream);
                workspace.BackgroundImages = [image]; workspace.BackgroundImagePath = image;
                try
                {
                ResetPlan();
                Check(Command("background").Success && State().HasOutput && State().IsBackground, "Logo cannot start from closed output");
                Check(Command("cue", first.Id.ToString()).Success, "Could not activate fixture");
                Check(Command("background").Success, "Background command failed");
                var state = State();
                Check(state.HasOutput && state.IsBackground && !state.IsBlackout && state.LiveCueId == first.Id.ToString(), "Background state lost active cue or output status");
                Check(Command("blackout").Success && State().IsBlackout, "Blackout was not reflected in snapshot");
                Check(Command("cue", second.Id.ToString()).Success && !State().IsBackground && !State().IsBlackout, "New cue did not clear background and blackout flags");
                Call(window, "CloseOutput");
                state = State();
                Check(!state.HasOutput && !state.HasExternalOutput && state.LiveCueId is null && !state.IsBackground, "Closed output retained a live marker");
                }
                finally { workspace.BackgroundImages = oldImages; workspace.BackgroundImagePath = oldImage; }
            });

            Test("Authenticated HTTP commands dispatch to local video playback and publish native state", () =>
            {
                ResetPlan();
                ((CheckBox)window.FindName("LoopCheck")).IsChecked = true;
                var video = new Cue { Title = "Video remoto de prueba", Kind = CueKind.Video,
                    FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") };
                plan.Insert(1, video);
                var volume = (Slider)window.FindName("VolumeSlider");
                var oldVolume = volume.Value;
                var host = new RemoteHost();
                T Receive<T>(Task<T> task) { Wait(task); return task.GetAwaiter().GetResult(); }
                try
                {
                    volume.Value = 0;
                    Wait(host.StartAsync(0,
                        () => (RemoteSnapshot)Call(window, "GetRemoteState")!,
                        command => (Task<CommandResult>)Call(window, "HandleRemote", command)!, loopbackOnly: true));
                    using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{host.Port}"), Timeout = TimeSpan.FromSeconds(10) };
                    void Post(string action, string? id = null)
                    {
                        using var response = Receive(client.PostAsJsonAsync("/api/command",
                            new RemoteCommand(action, Guid.NewGuid().ToString("N"), CueId: id)));
                        Check(response.IsSuccessStatusCode, $"HTTP {action} failed with {response.StatusCode}");
                        Check(Receive(response.Content.ReadFromJsonAsync<CommandResult>())?.Success == true, $"Native {action} reported failure");
                    }
                    RemoteSnapshot ReadState() => Receive(client.GetFromJsonAsync<RemoteSnapshot>("/api/state"))!;

                    Post("cue", video.Id.ToString());
                    Check(session.Live?.Id == video.Id, "Authenticated cue did not reach the native session");
                    var output = Field<ProjectionSurface>(window, "_output");
                    Until(() => output.IsPlaying && output.Duration > 0 && !output.IsTransitioning,
                        "HTTP cue did not start native video playback and finish the dissolve");
                    var state = ReadState();
                    Check(state.HasOutput && !state.HasExternalOutput && state.LiveCueId == video.Id.ToString()
                        && state.PreparedCueId == video.Id.ToString() && state.Duration > 0,
                        "HTTP state does not report the playing local video");
                    Post("pause");
                    Until(() => !output.IsPlaying, "HTTP pause did not pause the native video");
                    Check(ReadState().IsPaused, "HTTP state did not report native pause");
                    Post("next");
                    Check(session.Live?.Id == second.Id && ReadState().LiveCueId == second.Id.ToString(),
                        "HTTP next did not advance from video to the following actual plan item");
                }
                finally
                {
                    Wait(host.DisposeAsync().AsTask());
                    Call(window, "CloseOutput");
                    volume.Value = oldVolume;
                }
            });
            RunRemoteThumbnailTests(window);
        }
        finally
        {
            Call(window, "CloseOutput");
            workspace.Library.Remove(libraryOnly);
            plan.Clear(); foreach (var cue in oldPlan) plan.Add(cue);
            ((TextBox)window.FindName("PlanNameBox")).Text = oldName;
            Call(window, "UpdatePlanCount");
            if (plan.Count > 0) ((ListBox)window.FindName("PlanList")).SelectedIndex = 0;
        }
    }
}
