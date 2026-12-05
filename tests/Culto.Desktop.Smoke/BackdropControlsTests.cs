using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;
using Culto.Desktop.Dialogs;

internal static partial class Program
{
    private static void RunBackdropControlsTests(MainWindow window)
    {
        var session = Field<PresentationSession>(window, "_session");
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var oldBackground = workspace.BackgroundImagePath;
        var oldImages = workspace.BackgroundImages.ToList();
        var oldLogoOptions = workspace.LogoPlayback;
        var volume = (Slider)window.FindName("VolumeSlider");
        var oldVolume = volume.Value;
        var imagePath = Path.Combine(Path.GetTempPath(), "CultoChurchBackground-" + Guid.NewGuid().ToString("N") + ".png");
        var secondImagePath = Path.Combine(Path.GetTempPath(), "CultoChurchBackground-" + Guid.NewGuid().ToString("N") + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { 20, 180, 30, 255 }, 4)));
        using (var stream = File.Create(imagePath)) encoder.Save(stream);
        var secondEncoder = new PngBitmapEncoder(); secondEncoder.Frames.Add(encoder.Frames[0]);
        using (var stream = File.Create(secondImagePath)) secondEncoder.Save(stream);
        void Click(string name)
        {
            var button = window.FindName(name) as Button;
            Check(button is not null, "Backdrop control is missing: " + name);
            // Backdrop commands retain unrelated prepared content; scene mouse
            // gestures intentionally replace preview and have their own suite.
            var action = name == "BlackoutButton" ? "blackout" : "background";
            var result = (Culto.Remote.CommandResult)Call(window, "ExecuteRemote", new Culto.Remote.RemoteCommand(action, Guid.NewGuid().ToString("N")))!;
            Check(result.Success, "Backdrop command failed: " + result.Message);
        }
        ProjectionSurface StartVideo()
        {
            Call(window, "CloseOutput");
            Call(window, "PrepareCue", new Cue { Kind = CueKind.Video, Title = "Video para fondos",
                FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") }, null);
            Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            var states = new List<string>();
            try
            {
                Until(() =>
                {
                    var player = Field<LibVLCSharp.Shared.MediaPlayer?>(output, "_player");
                    var overlay = Field<Image>(output, "_dissolve");
                    var state = $"native={player?.State},position={output.Position:0.0},paused={output.IsPaused},transition={output.IsTransitioning},waitingFrame={Field<bool>(output, "_waitingForFrame")},opacity={overlay.Opacity:0.00},black={session.IsBlackout},hidden={session.IsTextHidden}";
                    if (states.LastOrDefault() != state) states.Add(state);
                    return output.IsPlaying && output.Position > .2 && !output.IsTransitioning;
                }, "Backdrop fixture did not begin local playback");
            }
            catch (Exception error) { throw new InvalidOperationException(error.Message + ": " + string.Join("; ", states.TakeLast(25)), error); }
            return output;
        }
        try
        {
            volume.Value = 0;
            Test("Black backdrop command preserves live and prepared cues and toggles back to paused content", () =>
            {
                var output = StartVideo();
                Call(window, "PrepareCue", new Cue { Kind = CueKind.Video, Title = "Previa que se conserva",
                    FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") }, null);
                var preview = Field<ProjectionSurface>(window, "_preview");
                Until(() => preview.IsPlaying, "Preparing video did not autoplay silently");
                var live = session.Live; var prepared = session.Prepared;
                var media = Field<object>(output, "_media");
                Click("BlackoutButton");
                Until(() => !output.IsTransitioning && !output.IsPlaying, "Black backdrop did not finish and pause output");
                var position = output.Position;
                Check(session.IsBlackout && !session.IsTextHidden, "Black backdrop did not select its exclusive session state");
                Check(ReferenceEquals(session.Live, live) && ReferenceEquals(session.Prepared, prepared), "Backdrop selection replaced live or prepared content");
                Check(preview.DisplayedCue?.Id == prepared?.Id && preview.Volume == 0
                    && ((FrameworkElement)window.FindName("PreviewHost")).Visibility == Visibility.Visible,
                    "Backdrop selection replaced or unmuted the prepared preview");
                Check(Field<ProjectionWindow?>(window, "_outputWindow") is null, "Local backdrop unnecessarily opened an HDMI window");
                Click("BlackoutButton");
                Until(() => !output.IsTransitioning, "Restoring content from black did not finish");
                Check(!session.IsBlackout && !session.IsTextHidden && !output.IsPlaying && output.IsPaused,
                    "Toggling the active black backdrop failed to restore paused content");
                Check(ReferenceEquals(media, Field<object>(output, "_media")) && Math.Abs(output.Position - position) < .2,
                    "Restoring from black reloaded or restarted the retained video");
            });

            Test("Church backdrop uses the saved image and switches exclusively with black and paused content", () =>
            {
                workspace.BackgroundImagePath = imagePath;
                workspace.BackgroundImages = [imagePath];
                Check((bool)Call(window, "SaveWorkspace")!, "Church background settings did not save");
                Check(workspace.BackgroundImagePath == imagePath, "Church background selection did not update the workspace");
                Check(new WorkspaceStore().Load().BackgroundImagePath == imagePath, "Saved workspace lost the church background path");
                Check(new WorkspaceStore().Load().BackgroundImages.Contains(imagePath), "Saved gallery lost its image list");
                var output = StartVideo();
                Call(window, "PrepareCue", new Cue { Title = "Texto preparado independiente", Body = "Conservar esta previa" }, null);
                var live = session.Live; var prepared = session.Prepared;
                Click("ChurchBackgroundButton");
                Check(!Application.Current.Windows.OfType<LogoSettingsDialog>().Any(), "Left-click opened the Logo editor instead of projecting");
                Check(Field<LogoSlideshow>(window, "_logoSlides").IsRunning && Field<DispatcherTimer>(window, "_logoTimer").IsEnabled,
                    "Logo did not start its slideshow");
                Until(() => !output.IsTransitioning && !output.IsPlaying, "Church backdrop did not finish and pause output");
                Check(session.IsTextHidden && !session.IsBlackout, "Church backdrop did not select its exclusive session state");
                Check(typeof(ProjectionSurface).GetProperty("BackgroundImagePath")?.GetValue(output) as string == imagePath,
                    "Opening local output did not apply the saved church background image");
                Click("BlackoutButton");
                Until(() => !output.IsTransitioning, "Switching church backdrop to black did not finish");
                Check(session.IsBlackout && !session.IsTextHidden, "Switching to black left the church backdrop active");
                Check(!Field<LogoSlideshow>(window, "_logoSlides").IsRunning && !Field<DispatcherTimer>(window, "_logoTimer").IsEnabled,
                    "Black backdrop left the Logo slideshow running");
                Click("ChurchBackgroundButton");
                Until(() => !output.IsTransitioning, "Switching black backdrop to church did not finish");
                Check(session.IsTextHidden && !session.IsBlackout, "Switching to church left black active");
                Call(window, "RestoreLogoContentClick", window, new RoutedEventArgs());
                Until(() => !output.IsTransitioning, "Restoring content from church did not finish");
                Check(!session.IsTextHidden && !session.IsBlackout && output.IsPaused && !output.IsPlaying,
                    "Toggling active church backdrop restarted playback or retained suppression");
                Check(ReferenceEquals(session.Live, live) && ReferenceEquals(session.Prepared, prepared),
                    "Backdrop switching changed the retained live or prepared cue");
            });

            Test("Logo cycles without changing the saved starting image and stops when a new cue projects", () =>
            {
                workspace.BackgroundImages = [imagePath, secondImagePath];
                workspace.BackgroundImagePath = imagePath;
                workspace.LogoPlayback = new LogoPlaybackOptions { IntervalSeconds = 1, TransitionMilliseconds = 100 };
                var oldTransitions = workspace.Transitions;
                workspace.Transitions = new TransitionOptions { Kind = "StopMotionLogos", DurationMilliseconds = 250 };
                Click("ChurchBackgroundButton");
                var output = Field<ProjectionSurface>(window, "_output");
                Check(output.Transitions.Kind == "StopMotionLogos",
                    "Entering Logo scene did not use the selected system transition");
                workspace.Transitions = oldTransitions;
                Until(() => output.BackgroundImagePath == secondImagePath && !output.IsTransitioning,
                    "Logo did not advance to the second image");
                Check(workspace.BackgroundImagePath == imagePath, "Automatic advance changed the saved starting image");
                Check(output.Transitions.DurationMilliseconds == 100 && output.Transitions.Kind == "Dissolve",
                    "Logo did not use its own transition duration");
                Call(window, "PrepareCue", new Cue { Title = "DespuÃ©s del logo", Body = "Contenido nuevo" }, null);
                Call(window, "ProjectPrepared");
                Until(() => session.Live?.Title == "DespuÃ©s del logo" && !output.IsTransitioning,
                    "New cue did not replace Logo");
                Check(!session.IsTextHidden && !session.IsBlackout && !Field<LogoSlideshow>(window, "_logoSlides").IsRunning
                    && !Field<DispatcherTimer>(window, "_logoTimer").IsEnabled, "New cue left Logo scheduled");
                Call(window, "AdvanceLogo");
                Check(session.Live?.Title == "DespuÃ©s del logo" && !session.IsTextHidden, "A stale Logo tick replaced the new cue");
            });

            Test("Removing a Logo image and saving updates its list without deleting files or changing live output", () =>
            {
                var live = session.Live;
                var output = Field<ProjectionSurface>(window, "_output");
                Exception? editFailure = null;
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var editor = Application.Current.Windows.OfType<LogoSettingsDialog>().Single();
                    try
                    {
                        var list = Field<ListBox>(editor, "_gallery");
                        list.SelectedIndex = editor.Images.IndexOf(imagePath);
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "RemoveLogoImage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception error) { editFailure = error; editor.DialogResult = false; }
                }));
                Call(window, "LogoSettingsClick", window, new RoutedEventArgs());
                if (editFailure is not null) throw editFailure;
                var saved = new WorkspaceStore().Load();
                Check(!workspace.BackgroundImages.Contains(imagePath) && !saved.BackgroundImages.Contains(imagePath)
                    && saved.BackgroundImagePath == secondImagePath && File.Exists(imagePath), "Removing a tile deleted the file or retained it in saved gallery");
                Check(ReferenceEquals(live, session.Live) && !session.IsTextHidden && !session.IsBlackout
                    && ReferenceEquals(output, Field<ProjectionSurface>(window, "_output")), "Editing gallery changed live output");
                Check(session.Prepared?.FilePath == secondImagePath && Field<bool>(window, "_independentScenePreview"),
                    "Saving Logo settings did not load the selected logo into Preview");
            });

            Test("Saving Logo settings previews without auto-projecting across blackout, animated and normal modes", () =>
            {
                var preview = Field<ProjectionSurface>(window, "_preview");
                var logoButton = (Button)window.FindName("ChurchBackgroundButton");
                void RunLogoEditor(Action<LogoSettingsDialog> action)
                {
                    Exception? editFailure = null;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        var editor = Application.Current.Windows.OfType<LogoSettingsDialog>().Single();
                        try
                        {
                            action(editor);
                            Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        catch (Exception error) { editFailure = error; editor.DialogResult = false; }
                    }));
                    Call(window, "LogoSettingsClick", window, new RoutedEventArgs());
                    if (editFailure is not null) throw editFailure;
                }

                // 1. Live on blackout -> configure Animated Logo -> stays in blackout, Preview shows Animated (never static)
                workspace.BackgroundImages = [imagePath, secondImagePath];
                workspace.BackgroundImagePath = imagePath;
                workspace.LogoPlayback = new LogoPlaybackOptions { Mode = "Images", IntervalSeconds = 1, TransitionMilliseconds = 100 };
                Call(window, "ShowLogo");
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => !output.IsTransitioning, "Initial static logo did not settle");
                Click("BlackoutButton");
                Until(() => session.IsBlackout && !output.IsTransitioning, "Blackout did not settle");

                RunLogoEditor(editor =>
                {
                    Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoModeAnimated").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                });
                Check(session.IsBlackout && !session.IsTextHidden, "Saving Animated Logo auto-projected out of blackout");
                Check(preview.ActiveAnimatedLogoView is not null && session.Prepared?.FilePath is null,
                    "Saving Animated Logo while in blackout did not preview the animated logo");

                logoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(session.IsBlackout && preview.ActiveAnimatedLogoView is not null && session.Prepared?.FilePath is null,
                    "Selecting Logo tile while Animated mode is saved showed a static logo in Preview");

                // 2. Project Animated Logo to Live -> then switch to Normal Logo picking secondImagePath -> stays Animated Live, Preview shows secondImagePath
                Call(window, "ProjectPreparedFromInput");
                Until(() => session.IsTextHidden && !session.IsBlackout && output.ActiveAnimatedLogoView is not null && !output.IsTransitioning,
                    "Projecting prepared Animated Logo did not send it live");

                RunLogoEditor(editor =>
                {
                    Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoModeImages").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var list = Field<ListBox>(editor, "_gallery");
                    list.SelectedIndex = editor.Images.IndexOf(secondImagePath);
                });
                Check(session.IsTextHidden && !session.IsBlackout && output.ActiveAnimatedLogoView is not null
                    && !Field<LogoSlideshow>(window, "_logoSlides").IsRunning,
                    "Saving Normal Logo while Animated Logo was live auto-projected onto live output");
                Check(session.Prepared?.FilePath == secondImagePath && Field<bool>(window, "_independentScenePreview")
                    && preview.ActiveAnimatedLogoView is null,
                    "Saving Normal Logo did not preview the exact selected image");

                logoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(session.Prepared?.FilePath == secondImagePath && output.ActiveAnimatedLogoView is not null,
                    "Clicking Logo tile lost the newly saved static logo preview");

                Call(window, "ProjectPreparedFromInput");
                Until(() => session.IsTextHidden && !session.IsBlackout && output.ActiveAnimatedLogoView is null
                    && output.BackgroundImagePath == secondImagePath && !output.IsTransitioning,
                    "Projecting prepared Normal Logo did not send the exact selected image to live");
                Check(Field<string?>(window, "_logoCurrentPath") == secondImagePath,
                    "Live static logo did not start on the selected image");

                // 3. Reverse: Live on Normal Logo (rotating) -> switch to Animated Logo -> stays Normal Live even across rotation, Preview shows Animated
                workspace.BackgroundImages = [imagePath, secondImagePath];
                workspace.BackgroundImagePath = imagePath;
                workspace.LogoPlayback = new LogoPlaybackOptions { Mode = "Images", IntervalSeconds = 1, TransitionMilliseconds = 100 };
                Call(window, "ShowLogo");
                Until(() => output.BackgroundImagePath == imagePath && !output.IsTransitioning, "Rotating static logo did not start on first image");

                RunLogoEditor(editor =>
                {
                    Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoModeAnimated").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                });
                Check(Field<LogoSlideshow>(window, "_logoSlides").IsRunning && output.ActiveAnimatedLogoView is null,
                    "Saving Animated Logo while Normal Logo was live auto-projected onto live output");
                Check(preview.ActiveAnimatedLogoView is not null && Field<bool>(window, "_independentScenePreview"),
                    "Saving Animated Logo while Normal Logo was live did not preview Animated Logo");

                Until(() => Field<string?>(window, "_logoCurrentPath") == secondImagePath && !output.IsTransitioning,
                    "Live static logo rotation stopped after saving Animated Logo to preview");
                Check(output.ActiveAnimatedLogoView is null && output.BackgroundImagePath == secondImagePath,
                    "Live static logo rotation accidentally triggered the pending Animated Logo");
                Check(preview.ActiveAnimatedLogoView is not null,
                    "Live static logo rotation cleared the pending Animated Logo preview");

                Call(window, "ProjectPreparedFromInput");
                Until(() => session.IsTextHidden && !session.IsBlackout && output.ActiveAnimatedLogoView is not null
                    && !Field<LogoSlideshow>(window, "_logoSlides").IsRunning && !output.IsTransitioning,
                    "Projecting prepared Animated Logo from live Normal Logo failed");
            });
            RunLogoEditorTests(window, imagePath, secondImagePath);
            RunAnimatedLogoTests(window);
        }
        finally
        {
            Call(window, "CloseOutput");
            workspace.BackgroundImagePath = oldBackground;
            workspace.BackgroundImages = oldImages;
            workspace.LogoPlayback = oldLogoOptions;
            volume.Value = oldVolume;
            Call(window, "SaveWorkspace");
            File.Delete(imagePath);
            File.Delete(secondImagePath);
        }
    }

    private static void RunAnimatedLogoTests(MainWindow window)
    {
        var session = Field<PresentationSession>(window, "_session");
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var oldBackground = workspace.BackgroundImagePath;
        var oldImages = workspace.BackgroundImages.ToList();
        var oldLogoOptions = workspace.LogoPlayback;
        try
        {
            Test("Logo animated group configures, projects sin fondo without static images, stays alive and exits cleanly", () =>
            {
                var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                Directory.CreateDirectory(captureDir);

                // 1. Switch LogoSettingsDialog to Animated group, capture UI in settled celestial state, and save
                var editor = new LogoSettingsDialog([], null, new LogoPlaybackOptions()) { Owner = window };
                Exception? dlgError = null;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoModeAnimated")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Call(editor, "StopAnimatedPreview");
                        var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                        preview.SeekForCapture(editor.Options, 1.0, 4.2);
                        editor.UpdateLayout(); PumpFor(40);
                        CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-animated.png"));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (editor.IsVisible) editor.DialogResult = false; }
                }));
                var saved = editor.ShowDialog();
                if (dlgError is not null) throw dlgError;
                Check(saved == true && editor.Options.IsAnimated && editor.Options.ChurchName == "Batey Ginebra",
                    "Animated LogoSettingsDialog did not save Animated mode");

                // 2. Open 1280x720 ProjectionWindow & project animated logo directly with ZERO static images configured!
                workspace.BackgroundImages.Clear();
                workspace.BackgroundImagePath = null;
                workspace.LogoPlayback = editor.Options with { EntranceMilliseconds = 1600 };

                Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                var outputWindow = Field<Window?>(window, "_outputWindow");
                Check(outputWindow is not null, "Animated logo test failed to open ProjectionWindow");
                outputWindow!.WindowState = WindowState.Normal;
                outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Versículo En Vivo", Body = "Lámpara es a mis pies tu palabra" }, null);
                Call(window, "ProjectPrepared");
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => !output.IsTransitioning, "Live cue before animated logo did not settle");

                Check((bool)Call(window, "ShowLogo")!, "Animated Logo failed when no static images were configured");
                Until(() => !output.IsTransitioning, "Animated logo entrance did not complete");
                var liveView = output.ActiveAnimatedLogoView;
                Check(liveView is not null && liveView.Visibility == Visibility.Visible && liveView.IsAnimating && liveView.EntranceProgress >= 0.999,
                    "Animated logo did not remain live and continuously animating after entrance");

                // 3. Deterministic 1280x720 visual captures of key frames (sin fondo rise, shake, and settled live celestial state!)
                liveView!.SeekForCapture(workspace.LogoPlayback, 0.28, 0.75);
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-live-rise.png"));

                liveView.SeekForCapture(workspace.LogoPlayback, 0.46, 1.24);
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-live-shake.png"));

                liveView.SeekForCapture(workspace.LogoPlayback, 1.0, 4.2);
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-live-settled.png"));

                // 4. Dedicated RadiantSlam exit animation runs over the incoming scene and cleans up completely
                liveView.ShowSettled(workspace.LogoPlayback);
                workspace.LogoPlayback = workspace.LogoPlayback with { UseAnimatedExit = true, ExitMilliseconds = 1150 };
                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Siguiente bloque", Body = "Contenido posterior" }, null);
                Call(window, "ProjectPrepared");
                Check(output.IsTransitioning && liveView.IsExiting && output.PresentedTransitions.DurationMilliseconds == 1150,
                    "RadiantSlam did not start its dedicated animated exit transition");
                liveView.SeekExitForCapture(workspace.LogoPlayback, 0.34, 4.2);
                outputWindow.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-radiant-open.png"));
                liveView.SeekExitForCapture(workspace.LogoPlayback, 0.64, 4.2);
                outputWindow.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-radiant-lift.png"));
                liveView.StartExit(workspace.LogoPlayback, externalProgressSync: true);
                Until(() => session.Live?.Title == "Siguiente bloque" && !output.IsTransitioning, "Next cue did not replace animated logo");
                Check(output.ActiveAnimatedLogoView is null && !liveView.IsAnimating, "Animated logo remained active after projecting next cue");

                // 5. Emergency Cut bypasses animated exit immediately
                Check((bool)Call(window, "ShowLogo")!, "Animated logo did not re-enter for Cut test");
                Until(() => !output.IsTransitioning, "Animated logo re-entry did not finish");
                var prevTransitions = workspace.Transitions;
                workspace.Transitions = new TransitionOptions { Kind = "Cut", AudioFadeInMilliseconds = 0, AudioFadeOutMilliseconds = 0 };
                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Corte rápido", Body = "Emergencia" }, null);
                Call(window, "ProjectPrepared");
                Check(!output.IsTransitioning && output.ActiveAnimatedLogoView is null, "Cut did not bypass animated logo exit immediately");
                workspace.Transitions = prevTransitions;
            });

            Test("Logo Stop-Motion 3-spin style configures, projects sin fondo, captures collage, and auto-pauses after 60s", () =>
            {
                var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                Directory.CreateDirectory(captureDir);

                // 1. Open LogoSettingsDialog, switch to Animated -> StopMotionSpin, capture UI and save
                var editor = new LogoSettingsDialog([], null, new LogoPlaybackOptions { Mode = "Animated" }) { Owner = window };
                Exception? dlgError = null;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoStyle_StopMotionSpin")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Call(editor, "StopAnimatedPreview");
                        var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                        preview.SeekForCapture(editor.Options, 1.0, 3.5);
                        editor.UpdateLayout(); PumpFor(40);
                        CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-stopmotion.png"));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (editor.IsVisible) editor.DialogResult = false; }
                }));
                var saved = editor.ShowDialog();
                if (dlgError is not null) throw dlgError;
                Check(saved == true && editor.Options.IsAnimated && editor.Options.IsStopMotion
                    && editor.Options.StopMotionPauseAfterSeconds == 60 && editor.Options.StopMotionFps == 12,
                    "StopMotionSpin did not save default 12 FPS and 60s auto-pause options");

                // 2. Project Stop-Motion animated logo live with ZERO static images
                workspace.BackgroundImages.Clear();
                workspace.BackgroundImagePath = null;
                workspace.LogoPlayback = editor.Options with { EntranceMilliseconds = 1600 };

                Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                var outputWindow = Field<Window?>(window, "_outputWindow");
                Check(outputWindow is not null, "Stop-Motion logo test failed to open ProjectionWindow");
                outputWindow!.WindowState = WindowState.Normal;
                outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Salmos 23", Body = "Jehová es mi pastor; nada me faltará." }, null);
                Call(window, "ProjectPrepared");
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => !output.IsTransitioning, "Live cue before Stop-Motion logo did not settle");

                Check((bool)Call(window, "ShowLogo")!, "Stop-Motion animated logo failed to start");
                Until(() => !output.IsTransitioning, "Stop-Motion entrance did not complete");
                var liveView = output.ActiveAnimatedLogoView;
                Check(liveView is not null && liveView.Visibility == Visibility.Visible && liveView.IsAnimating && !liveView.IsAutoPaused,
                    "Stop-Motion logo was not actively animating right after entrance");

                // 3. Deterministic 1280x720 captures: mid-3-spin (sin fondo), settled live Stop-Motion, and auto-paused after 60s
                liveView!.SeekForCapture(workspace.LogoPlayback, 0.31, 1.0);
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-stopmotion-spin.png"));

                liveView.SeekForCapture(workspace.LogoPlayback, 1.0, 3.5);
                Check(!liveView.IsAutoPaused, "Stop-Motion logo auto-paused prematurely at 3.5s");
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-stopmotion-settled.png"));

                liveView.SeekForCapture(workspace.LogoPlayback, 1.0, 61.0);
                Check(liveView.IsAutoPaused, "Stop-Motion logo did not auto-pause past 60s");
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-stopmotion-paused.png"));

                // 4. Dedicated Stop-Motion exit wakes up from auto-pause, peels collage corners, spins 2x sin fondo, and cleans up
                workspace.LogoPlayback = workspace.LogoPlayback with { UseAnimatedExit = true, ExitMilliseconds = 1150 };
                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Después de Stop-Motion", Body = "Cierre limpio" }, null);
                Call(window, "ProjectPrepared");
                Check(output.IsTransitioning && liveView.IsExiting && !liveView.IsAutoPaused && output.PresentedTransitions.DurationMilliseconds == 1150,
                    "Stop-Motion logo did not wake and launch its dedicated exit animation");
                liveView.SeekExitForCapture(workspace.LogoPlayback, 0.30, 3.5);
                outputWindow.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-stopmotion-peel.png"));
                liveView.SeekExitForCapture(workspace.LogoPlayback, 0.62, 3.5);
                outputWindow.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-stopmotion-spin.png"));
                liveView.StartExit(workspace.LogoPlayback, externalProgressSync: true);
                Until(() => session.Live?.Title == "Después de Stop-Motion" && !output.IsTransitioning, "Next cue did not replace Stop-Motion logo");
                Check(output.ActiveAnimatedLogoView is null && !liveView.IsAnimating, "Stop-Motion logo stayed active after next cue");
            });

            Test("Logo JA PaperCraft lives in independent Logos variados scene, centers sin texto, and unpacks in reverse on exit", () =>
            {
                var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                Directory.CreateDirectory(captureDir);

                // 1. Adventist Logo dialog must NOT list JaPaperCraft; Varied dialog lists JaPaperCraft with JaShowText=false
                var advEditor = new LogoSettingsDialog([], null, new LogoPlaybackOptions { Mode = "Animated" }, LogoCatalogMode.Adventist) { Owner = window };
                Check(Descendants(advEditor).OfType<Button>().All(b => b.Name != "LogoStyle_JaPaperCraft"),
                    "Adventist Logo dialog should not include JA varied style");

                var editor = new LogoSettingsDialog([], null, LogoPlaybackOptions.CreateDefaultVaried(), LogoCatalogMode.Varied) { Owner = window };
                Exception? dlgError = null;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        Check(editor.Title == "Logos variados", "Varied dialog title mismatch");
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoStyle_JaPaperCraft")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Call(editor, "StopAnimatedPreview");
                        var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                        preview.SeekForCapture(editor.Options, 1.0, 2.5);
                        editor.UpdateLayout(); PumpFor(40);
                        CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-japaper.png"));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (editor.IsVisible) editor.DialogResult = false; }
                }));
                var saved = editor.ShowDialog();
                if (dlgError is not null) throw dlgError;
                Check(saved == true && editor.Options.IsAnimated && editor.Options.IsJaPaperCraft
                    && editor.Options.JaMotionIntensity == 20 && !editor.Options.JaShowText,
                    "Logos variados JaPaperCraft did not save centered no-text defaults cleanly");

                // 2. Project Logos variados independently from Adventist Logo scene
                var oldVaried = workspace.VariedLogoPlayback;
                workspace.VariedLogoPlayback = editor.Options with { EntranceMilliseconds = 1600, UseAnimatedExit = true, ExitMilliseconds = 1150 };
                try
                {
                    Check(workspace.SceneTiles.Any(s => s.Action == "logos-variados" && s.Label == "Logos variados"),
                        "Default scene tiles missing independent Logos variados tile");

                    Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                    var outputWindow = Field<Window?>(window, "_outputWindow");
                    Check(outputWindow is not null, "Logos variados test failed to open ProjectionWindow");
                    outputWindow!.WindowState = WindowState.Normal;
                    outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                    Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "1 Timoteo 4:12", Body = "Ninguno tenga en poco tu juventud..." }, null);
                    Call(window, "ProjectPrepared");
                    var output = Field<ProjectionSurface>(window, "_output");
                    Until(() => !output.IsTransitioning, "Live cue before Logos variados did not settle");

                    Check((bool)Call(window, "ShowVariedLogo")!, "Logos variados animated logo failed to start");
                    Until(() => !output.IsTransitioning, "Logos variados entrance did not complete");
                    var liveView = output.ActiveAnimatedLogoView;
                    Check(liveView is not null && liveView.Visibility == Visibility.Visible && liveView.IsAnimating,
                        "Logos variados logo was not actively animating right after entrance");

                    liveView!.SeekForCapture(workspace.VariedLogoPlayback, 0.36, 0.72);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-japaper-entry.png"));

                    liveView.SeekForCapture(workspace.VariedLogoPlayback, 1.0, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-japaper-settled.png"));

                    // 3. Dedicated reverse unpack exit ("Desarmado en Reversa") runs sin fondo and cleans up
                    Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Después de Logos variados", Body = "Cierre limpio" }, null);
                    Call(window, "ProjectPrepared");
                    Check(output.IsTransitioning && liveView.IsExiting && output.PresentedTransitions.DurationMilliseconds == 1150,
                        "Logos variados did not launch its dedicated reverse exit animation");
                    liveView.SeekExitForCapture(workspace.VariedLogoPlayback, 0.44, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(30);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-japaper-unpack.png"));
                    liveView.SeekExitForCapture(workspace.VariedLogoPlayback, 0.72, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(30);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-exit-japaper-halves.png"));
                    liveView.StartExit(workspace.VariedLogoPlayback, externalProgressSync: true);
                    Until(() => session.Live?.Title == "Después de Logos variados" && !output.IsTransitioning, "Next cue did not replace Logos variados");
                    Check(output.ActiveAnimatedLogoView is null && !liveView.IsAnimating, "Logos variados stayed active after next cue");
                }
                finally
                {
                    workspace.VariedLogoPlayback = oldVaried;
                }
            });

            Test("Escuela Sabatica Broadcast Editorial lives in Logos variados, renders clean real-time clock, and exits cleanly", () =>
            {
                var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                Directory.CreateDirectory(captureDir);

                var advEditor = new LogoSettingsDialog([], null, new LogoPlaybackOptions { Mode = "Animated" }, LogoCatalogMode.Adventist) { Owner = window };
                Check(Descendants(advEditor).OfType<Button>().All(b => b.Name != "LogoStyle_SabbathSchoolEditorial"),
                    "Adventist Logo dialog should not include Sabbath School varied style");

                var editor = new LogoSettingsDialog([], null, LogoPlaybackOptions.CreateDefaultVaried(), LogoCatalogMode.Varied) { Owner = window };
                Exception? dlgError = null;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoStyle_SabbathSchoolEditorial")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Call(editor, "StopAnimatedPreview");
                        var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                        preview.SeekForCapture(editor.Options, 1.0, 2.5);
                        editor.UpdateLayout(); PumpFor(40);
                        CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-sabbathschool.png"));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (editor.IsVisible) editor.DialogResult = false; }
                }));
                var saved = editor.ShowDialog();
                if (dlgError is not null) throw dlgError;
                Check(saved == true && editor.Options.IsAnimated && editor.Options.IsSabbathSchoolEditorial
                    && editor.Options.SabbathSchoolTheme == "CreamNavy"
                    && editor.Options.SabbathSchoolTitle == "Programa de Escuela Sabática"
                    && editor.Options.SabbathSchoolSubtitle == "División de Clases",
                    "Logos variados SabbathSchoolEditorial did not save defaults cleanly");

                var oldVaried = workspace.VariedLogoPlayback;
                workspace.VariedLogoPlayback = editor.Options with { EntranceMilliseconds = 1800, UseAnimatedExit = true, ExitMilliseconds = 1050 };
                try
                {
                    Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                    var outputWindow = Field<Window?>(window, "_outputWindow");
                    Check(outputWindow is not null, "Sabbath School test failed to open ProjectionWindow");
                    outputWindow!.WindowState = WindowState.Normal;
                    outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                    Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Salmos 119:105", Body = "Lámpara es a mis pies tu palabra..." }, null);
                    Call(window, "ProjectPrepared");
                    var output = Field<ProjectionSurface>(window, "_output");
                    Until(() => !output.IsTransitioning, "Live cue before Sabbath School did not settle");

                    Check((bool)Call(window, "ShowVariedLogo")!, "Sabbath School animated logo failed to start");
                    Until(() => !output.IsTransitioning, "Sabbath School entrance did not complete");
                    var liveView = output.ActiveAnimatedLogoView;
                    Check(liveView is not null && liveView.Visibility == Visibility.Visible && liveView.IsAnimating,
                        "Sabbath School logo was not actively animating right after entrance");

                    liveView!.SeekForCapture(workspace.VariedLogoPlayback, 0.35, 0.65);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-sabbathschool-entry.png"));

                    liveView.SeekForCapture(workspace.VariedLogoPlayback, 1.0, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-sabbathschool-cream.png"));

                    liveView.SeekForCapture(workspace.VariedLogoPlayback with { SabbathSchoolTheme = "DeepNavy" }, 1.0, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-sabbathschool-navy.png"));

                    Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Después de Escuela Sabática", Body = "Cierre limpio" }, null);
                    Call(window, "ProjectPrepared");
                    Check(output.IsTransitioning && liveView.IsExiting && output.PresentedTransitions.DurationMilliseconds == 1050,
                        "Sabbath School did not launch its dedicated exit animation");
                    liveView.SeekExitForCapture(workspace.VariedLogoPlayback, 0.50, 2.8);
                    outputWindow.UpdateLayout(); PumpFor(30);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-sabbathschool-exit.png"));
                    liveView.StartExit(workspace.VariedLogoPlayback, externalProgressSync: true);
                    Until(() => session.Live?.Title == "Después de Escuela Sabática" && !output.IsTransitioning, "Next cue did not replace Sabbath School");
                    Check(output.ActiveAnimatedLogoView is null && !liveView.IsAnimating, "Sabbath School stayed active after next cue");
                }
                finally
                {
                    workspace.VariedLogoPlayback = oldVaried;
                }
            });
        }
        finally
        {
            Call(window, "CloseOutput");
            workspace.BackgroundImagePath = oldBackground;
            workspace.BackgroundImages = oldImages;
            workspace.LogoPlayback = oldLogoOptions;
            Call(window, "SaveWorkspace");
        }
    }
}
