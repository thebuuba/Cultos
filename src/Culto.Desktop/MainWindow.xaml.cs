using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Culto.Desktop.Dialogs;
using Culto.Remote;

namespace Culto.Desktop;

public partial class MainWindow : Window
{
    private readonly WorkspaceStore _store = new();
    private WorkspaceData _workspace = new();
    private readonly ObservableCollection<Cue> _plan = [];
    private readonly ObservableCollection<Cue> _libraryView = [];
    private readonly PresentationSession _session = new();
    private ProjectionSurface _preview = null!;
    private ProjectionSurface? _output;
    private ProjectionSurface? _standbyOutput;
    private ProjectionWindow? _outputWindow;
    private DisplayInfo? _outputDisplay;
    private bool _outputIsTest;
    private BibleCatalog? _bible;
    private IReadOnlyList<Cue>? _preparedReading;
    private IReadOnlyList<Cue>? _liveReading;
    private RemoteHost? _remote;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private bool _ready;
    private bool _closing;
    private bool _workspaceRecoveryBlocked;
    private bool _isPaused;
    private int _displayTick;
    private Point _dragStart;

    public MainWindow()
    {
        InitializeComponent();
        InitializeWorkspacePaneStyle();
        PowerPointPanel.IsVisibleChanged += PowerPointPanelVisibilityChanged;
        InitializeWorkspaceHeader();
        InitializeBibleReferenceInput();
        InitializeOrderActions();
        InitializePlayerControls();
        InitializeUsabilityShortcuts();
        InitializeContentDragDrop();
        _plan.CollectionChanged += (_, _) =>
        {
            if (!_ready) return;
            UpdateUsabilityState();
            RefreshPowerPointFiles();
        };
        Loaded += (_, _) => InitializeWorkspace();
        Closing += OnWindowClosing;
        _browserCaptureResizeTimer.Tick+=RefreshBrowserCaptureAfterResize;
        SizeChanged += (_, _) => BrowserCaptureLayoutChanged();
        StateChanged += (_, _) => BrowserCaptureLayoutChanged();
        Activated += (_, _) => BrowserCaptureActivated();
        Deactivated += (_, _) => BrowserCaptureLayoutChanged();
        InputBindings.Add(new KeyBinding(new ActionCommand(ProjectPrepared), Key.F5, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new ActionCommand(() => ProjectPreparedPreservingOther()), Key.F5, ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new ActionCommand(() => AdvancePresentation(1)), Key.F6, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new ActionCommand(() => AdvancePresentation(-1)), Key.F7, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new ActionCommand(ToggleBlackout), Key.F8, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new ActionCommand(() => SavePlanClick(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
    }

    private void InitializeWorkspace()
    {
        _ = CultoPackageManager.Instance;
        var workspacePath = Path.Combine(_store.DirectoryPath, "workspace.json");
        var hadWorkspace = File.Exists(workspacePath) || File.Exists(workspacePath + ".bak");
        string? recoveryMessage = null;
        try
        {
            _workspace = _store.Load();
            _workspaceSaveOkay = File.Exists(Path.Combine(_store.DirectoryPath, "workspace.json")) ? true : null;
        }
        catch (Exception ex)
        {
            _workspaceRecoveryBlocked = true;
            recoveryMessage = "No se pudo recuperar el culto guardado. Exporta los cambios con Guardar. " + ex.Message;
            if (ex is InvalidDataException)
            {
                try
                {
                    _store.ArchiveDamagedFile("workspace.json");
                    _workspace = _store.Load();
                    _workspaceRecoveryBlocked = false;
                    recoveryMessage = "El culto dañado se conservó en archivos .recovery. Puedes preparar y guardar un culto nuevo.";
                }
                catch (Exception recoveryError)
                { recoveryMessage += " No se pudieron archivar los archivos: " + recoveryError.Message; }
            }
        }
        foreach (var cue in _workspace.Plan.Items) _plan.Add(cue);
        PlanList.ItemsSource = _plan;
        LibraryList.ItemsSource = _libraryView;
        PlanNameBox.Text = _workspace.Plan.Name;
        VolumeSlider.Value = _workspace.Volume;
        LoopCheck.IsChecked = _workspace.Loop;
        UpdateAutoLogoAfterVideoUi();
        _preview = new ProjectionSurface(preview: true) { BibleStyle = _workspace.BibleStyle.Normalize() };
        _preview.PlaybackError += message => Dispatcher.BeginInvoke(() => SetStatus(message, true));
        PreviewHost.Content = _preview;
        SyncOpenBibleToggle();
        InitializeVideoListsPanel();
        InitializeDocking();
        _session.Changed += UpdateSessionLabels;
        _ready = true;
        InitializeNotes();
        InitializeOfrenda30();
        RefreshVideoLists();
        InitializeYouTube();
        InitializeScenes();
        InitializeMediaBrowser();
        InitializeSplitMediaActions();
        SetupPresenterHotkeys();
        SetupStreamDeckHotkeys();
        RefreshLibrary();
        LoadSavedBible();
        UpdatePlanCount();
        _timer.Tick += TimerTick;
        _timer.Start();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // Warm native codecs without selecting or starting saved media.
        _standbyOutput = new ProjectionSurface(smoothTransitions: true);
        _standbyOutput.PreparePlaybackEngine();
        ShowStartupLogo();
        if (recoveryMessage is not null) SetStatus(recoveryMessage, true);
        else if (_startupPresenterError is not null) SetStatus(_startupPresenterError, true);
        ScheduleFirstRunSetup(hadWorkspace);
        _ = ApplyStreamDeckPluginSettingsAsync();
        _ = InitializeUpdatesAsync();
    }

    private void PrepareCue(Cue cue, IReadOnlyList<Cue>? reading = null)
    {
        SelectClockForPanel(cue);
        if (_session.Prepared?.Id != cue.Id) _youTubeLinkProjection?.Cancel();
        _preparedScene = null;
        _independentScenePreview = false;
        _previewAnimatedLogo = false;
        _preparedReading = reading;
        ResetPreviewStartOverride();
        if (cue.Kind == CueKind.PowerPoint) _currentPowerPointFile = cue;
        EnrichBiblePageContext(cue);
        _session.Prepare(cue);
        if (cue.Kind == CueKind.PowerPoint) RefreshPowerPointFiles();
        if (cue.Kind == CueKind.PowerPoint) LoadPowerPointSlides(cue);
        RenderPreparedPreview();
        PreparedTitleText.Text = cue.Title;
        UpdateUsabilityState();
        SyncPreviewSource();
        UpdateBackgroundAudioState();
        UpdateBrowserCaptureCompatibility();
        RefreshSceneChoices();
        SetStatus(cue.Kind == CueKind.Note ? $"Nota privada: {cue.Title}" : $"Vista previa: {cue.Title}");
    }

    private static string FormatMultiPageLabel(Cue? cue)
    {
        if (cue is null || !cue.HasMultiplePages) return "";
        if (cue.ProgramTitle is not null)
            return cue.ProgramTitlePage == 1 ? "2 / 2 · Propósito" : "1 / 2 · Tema";
        if (cue.ImagePages is { Count: > 1 } pages)
        {
            var index = Math.Clamp(cue.ProgramTitlePage, 0, pages.Count - 1);
            var name = Path.GetFileNameWithoutExtension(pages[index]);
            return string.IsNullOrWhiteSpace(name) ? $"{index + 1} / {pages.Count}" : $"{index + 1} / {pages.Count} · {name}";
        }
        return "";
    }

    private void UpdatePreviewPagesControls()
    {
        var prepared = _session.Prepared;
        var multiPagePreview = prepared?.HasMultiplePages == true && !PreviewFollowsOutput;
        PreviewPagesControls.Visibility = multiPagePreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewPagePrevious.IsEnabled = multiPagePreview && prepared!.ProgramTitlePage > 0;
        PreviewPageNext.IsEnabled = multiPagePreview && prepared!.ProgramTitlePage < prepared.PageCount - 1;
        PreviewPageText.Text = multiPagePreview ? FormatMultiPageLabel(prepared) : "";
    }

    private void UpdateSessionLabels()
    {
        SyncLogoPlayback();
        PreparedTitleText.Text = _session.Prepared?.Title ?? "Sin contenido";
        var live = _output is null ? null : _session.Live;
        var programTitle = live?.HasMultiplePages == true && !_session.IsBlackout && !_session.IsTextHidden;
        ProgramTitleControls.Visibility = programTitle ? Visibility.Visible : Visibility.Collapsed;
        ProgramTitlePrevious.IsEnabled = programTitle && live!.ProgramTitlePage > 0;
        ProgramTitleNext.IsEnabled = programTitle && live!.ProgramTitlePage < live.PageCount - 1;
        ProgramTitlePageText.Text = programTitle ? FormatMultiPageLabel(live) : "";
        UpdatePreviewPagesControls();
        UpdateOutputSwitchLabel();
        if (_outputWindow is null) OutputStatusText.Text = _output is null ? "HDMI apagado" : "Solo en esta PC · HDMI apagado";
        LiveTitleText.Text = _output is not null && _session.IsTextHidden && !_session.IsBlackout ? "Logo" : live?.Title ?? "Sin contenido";
        LiveReferenceText.Text = _session.IsTextHidden && !_session.IsBlackout
            ? (ActiveLiveLogoOptions.IsAnimated
                ? (CultoPackageManager.Instance.FindLogoStyle(ActiveLiveLogoOptions.AnimatedStyle)?.TransitionLabel ?? "Logo animado")
                : Path.GetFileNameWithoutExtension(CurrentBackgroundPath) ?? "")
            : _session.IsBlackout || live is null ? "" : string.Join(" · ", new[] { live.Reference, live.Version }.Where(s => !string.IsNullOrWhiteSpace(s)));
        LiveBodyText.Text = _output is null ? "La salida está cerrada." : _session.IsBlackout ? "Pantalla en negro" : _session.IsTextHidden ? "Fondo sin contenido" : live?.Kind switch
        {
            CueKind.Video => "VIDEO EN SALIDA\n" + live.Title,
            CueKind.Audio => "AUDIO EN SALIDA\n" + live.Title,
            CueKind.Image => "IMAGEN EN SALIDA\n" + live.Title,
            _ => live?.Body ?? "Salida preparada"
        };
        OutputModeText.Text = _output is null ? "SIN SALIDA"
            : _session.IsBlackout ? "NEGRO"
            : _session.IsTextHidden ? "LOGO"
            : _outputWindow is null ? "LOCAL" : _outputIsTest ? "ENSAYO" : "ACTIVA";
        OutputModeText.Foreground = (Brush)FindResource(_output is not null && (_session.IsBlackout || _session.IsTextHidden) ? "AmberBrush" : "MutedBrush");
        BlackoutButton.ToolTip = _session.IsBlackout ? "Restaurar contenido" : "Fondo negro";
        ChurchBackgroundButton.ToolTip = "Logo";
        UpdateSceneActiveStates();
        UpdatePresenterContextCache();
        UpdateNoteProjectionButton();
        RefreshSceneChoices();
        UpdateUsabilityState();
        SyncPreviewSource();
        UpdateBrowserCaptureCompatibility();
    }

    private bool _statusHasError;

    private void SetStatus(string message, bool error = false)
    {
        _statusHasError = error;
        StatusText.Text = message;
        StatusText.Foreground = error ? new SolidColorBrush(Color.FromRgb(255, 171, 171)) : (Brush)FindResource("MutedBrush");
        StatusText.ToolTip = message;
        StatusText.Visibility = error ? Visibility.Visible : Visibility.Collapsed;
        UpdateBottomStatusBarVisibility();
    }

    private void UpdateBottomStatusBarVisibility()
    {
        BottomStatusBar.Visibility = _statusHasError || UpdateAvailableButton.Visibility == Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private bool SaveWorkspace()
    {
        if (!_ready || _closing) return true;
        _workspace.Plan.Name = string.IsNullOrWhiteSpace(PlanNameBox.Text) ? "Culto sin título" : PlanNameBox.Text.Trim();
        _workspace.Plan.Items = _plan.ToList();
        _workspace.Volume = (int)VolumeSlider.Value;
        _workspace.Loop = LoopCheck.IsChecked == true;
        if (_workspaceRecoveryBlocked)
        {
            SetStatus("No se puede guardar sobre los archivos sin recuperar. Exporta el culto con Guardar antes de cerrar.", true);
            return false;
        }
        try { _store.Save(_workspace); _workspaceSaveOkay = true; return true; }
        catch (Exception ex)
        {
            _workspaceSaveOkay = false;
            SetStatus("No se pudo guardar. Exporta el culto con Guardar. " + ex.Message, true);
            return false;
        }
    }

    private void UpdatePlanCount()
    {
        PlanCountText.Text = _plan.Count.ToString();
        PlanEmptyText.Visibility = _plan.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateUsabilityState();
    }
    private void PlanNameChanged(object sender, RoutedEventArgs e) => SaveWorkspace();
    private void PlanSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;

        if (PlanList.SelectedItem is Cue cue) PrepareCue(cue);
        else FollowLivePreview();
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_closing) return;
        e.Cancel = true;

        var videoListCloseSnapshot = ArchiveAndClearActiveVideoListOnClose();
        if (!SaveWorkspace())
        {
            if (_pendingUpdateInstaller is not null)
            {
                RestoreVideoListCloseSnapshot(videoListCloseSnapshot);
                _pendingUpdateInstaller = null;
                SetStatus("No se puede instalar la actualización porque no se pudo guardar el culto.", true);
                return;
            }
            if (new UnsavedChangesDialog { Owner = this }.ShowDialog() != true)
            {
                RestoreVideoListCloseSnapshot(videoListCloseSnapshot);
                SetStatus("La consola sigue abierta. Usa Guardar para exportar el orden o corrige el almacenamiento antes de cerrar.", true);
                return;
            }
        }
        SaveDockLayout();
        _closing = true; _timer.Stop();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _updateCancellation.Cancel();
        UpdateBrowserCaptureCompatibility();
        DisposePresenterHotkeys();
        DisposeStreamDeckHotkeys();
        try { await DisposeStreamDeckPluginAsync(); }
        catch (Exception) { /* Continue releasing media even if local bridge cleanup fails. */ }
        _bibleSearchTimer?.Stop();
        DisposeLibraryFolders();
        DisposeOfrenda30();
        try { if (_remote is not null) await _remote.DisposeAsync(); }
        catch (Exception) { /* Closing must still release the native media players. */ }
        DisposeYouTube();
        _outputPlayerWindow?.Close();
        _previewViewer?.Close();
        _clockPanelWindow?.Close();
        CloseOutput();
        ProjectionSurface.ClearStagedWindowCaptureHandoff();
        ObsWindowCaptureClient.DisposeStandby();
        PowerPointStaWorker.Shutdown();
        _preview?.Dispose();
        PreviewLiveMonitor.Dispose();
        LiveMonitor.Dispose();
        OpenPendingUpdateInstaller();
        Application.Current.Shutdown();
    }
}

public sealed class ActionCommand(Action execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute();
}
