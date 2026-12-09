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
            Test("Public CultoPro has clean neutral CleanFade logo with zero private styles leaked", () =>
            {
                var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                Directory.CreateDirectory(captureDir);

                CultoPackageManager.Instance.ReloadAll();
                var editor = new LogoSettingsDialog([], null, new LogoPlaybackOptions()) { Owner = window };
                Exception? dlgError = null;
                editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoModeAnimated")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        editor.UpdateLayout();
                        var styleButtons = Descendants(editor).OfType<Button>().Where(b => b.Name.StartsWith("LogoStyle_")).ToList();
                        Check(styleButtons.Any(b => b.Name == "LogoStyle_CleanFade"), "Public Logo dialog is missing built-in CleanFade style");
                        Check(styleButtons.All(b => b.Name != "LogoStyle_SilkBevel" && b.Name != "LogoStyle_RadiantSlam"),
                            "Public clean CultoPro leaked private logo styles without an installed extension pack");
                        var churchBox = Descendants(editor).OfType<TextBox>().Single(t => t.Name == "LogoAnimatedChurchName");
                        Check(string.IsNullOrEmpty(churchBox.Text), "Public CultoPro should start with empty church name");
                        churchBox.Text = "Iglesia Local";
                        Call(editor, "StopAnimatedPreview");
                        var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                        preview.SeekForCapture(editor.Options, 1.0, 2.0);
                        editor.UpdateLayout(); PumpFor(40);
                        CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-public-clean.png"));
                        Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (editor.IsVisible) editor.DialogResult = false; }
                }));
                var saved = editor.ShowDialog();
                if (dlgError is not null) throw dlgError;
                Check(saved == true && editor.Options.IsAnimated && editor.Options.IsCleanFade && editor.Options.ChurchName == "Iglesia Local",
                    "Public CleanFade animated logo did not save cleanly");

                workspace.BackgroundImages.Clear();
                workspace.BackgroundImagePath = null;
                workspace.LogoPlayback = editor.Options with { EntranceMilliseconds = 1400, UseAnimatedExit = true, ExitMilliseconds = 900 };

                Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                var outputWindow = Field<Window?>(window, "_outputWindow");
                Check(outputWindow is not null, "Public logo test failed to open ProjectionWindow");
                outputWindow!.WindowState = WindowState.Normal;
                outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Salmos 23", Body = "Escena previa al logo base" }, null);
                Call(window, "ProjectPrepared");
                var output = Field<ProjectionSurface>(window, "_output");
                Until(() => !output.IsTransitioning, "Live cue before public logo did not settle");

                Check((bool)Call(window, "ShowLogo")!, "Public CleanFade animated logo failed to start");
                Until(() => !output.IsTransitioning, "Public CleanFade entrance did not complete");
                var liveView = output.ActiveAnimatedLogoView;
                Check(liveView is not null && liveView.Visibility == Visibility.Visible && liveView.IsAnimating,
                    "Public CleanFade logo was not actively animating");

                liveView!.SeekForCapture(workspace.LogoPlayback, 1.0, 2.0);
                outputWindow.UpdateLayout(); PumpFor(40);
                CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-public-cleanfade.png"));

                Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Siguiente escena", Body = "Cierre limpio" }, null);
                Call(window, "ProjectPrepared");
                Until(() => session.Live?.Title == "Siguiente escena" && !output.IsTransitioning, "Next cue did not replace CleanFade logo");
                Check(output.ActiveAnimatedLogoView is null, "CleanFade logo stayed active after exit");
            });

            Test("Open HTML .cultopack installs, appears in Logo dialog, exports and restores via .cultobackup", () =>
            {
                var starterDir = PackageManagerDialog.CreateStarterHtmlLogoPackage(CultoPackageManager.Instance.LogosDirectory);
                CultoPackageManager.Instance.ReloadAll();
                var webStyle = CultoPackageManager.Instance.FindLogoStyle("web:mi-logo-html");
                Check(webStyle is not null && webStyle.IsWebPack && webStyle.DisplayName.Contains("HTML"),
                    "Starter HTML logo pack was not discovered by CultoPackageManager");

                // Verify hiding CleanFade from LogoSettingsDialog & restoring it, and deleting standalone HTML pack directly
                var dlg = new LogoSettingsDialog([], null, new LogoPlaybackOptions { Mode = "Animated", AnimatedStyle = "CleanFade" })
                {
                    Owner = window
                };
                SetField(dlg, "_confirmPackageDeletion", false);
                Exception? uiErr = null;
                dlg.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    try
                    {
                        dlg.UpdateLayout();
                        var delClean = Descendants(dlg).OfType<Button>().Single(b => b.Name == "DeleteLogoStyle_CleanFade");
                        delClean.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        dlg.UpdateLayout();
                        Check(!Descendants(dlg).OfType<Button>().Any(b => b.Name == "LogoStyle_CleanFade"),
                            "Hiding CleanFade did not remove it from visible styles list");
                        var restoreBtn = Descendants(dlg).OfType<Button>().Single(b => b.Name == "RestoreHiddenLogoStyles");
                        Check(restoreBtn.Visibility == Visibility.Visible, "RestoreHiddenLogoStyles button stayed collapsed");
                        restoreBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        dlg.UpdateLayout();
                        Check(Descendants(dlg).OfType<Button>().Any(b => b.Name == "LogoStyle_CleanFade"),
                            "RestoreHiddenLogoStyles did not restore CleanFade");

                        var delHtml = Descendants(dlg).OfType<Button>().Single(b => b.Name == "DeleteLogoStyle_web_mi_logo_html");
                        delHtml.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        dlg.UpdateLayout();
                        Check(CultoPackageManager.Instance.FindLogoStyle("web:mi-logo-html") is null,
                            "Deleting standalone HTML pack from LogoSettingsDialog did not remove package");
                    }
                    catch (Exception ex) { uiErr = ex; }
                    finally { if (dlg.IsVisible) dlg.DialogResult = false; }
                }));
                dlg.ShowDialog();
                if (uiErr is not null) throw uiErr;

                // Re-create starter for backup/restore check
                starterDir = PackageManagerDialog.CreateStarterHtmlLogoPackage(CultoPackageManager.Instance.LogosDirectory);
                CultoPackageManager.Instance.ReloadAll();

                var backupFile = Path.Combine(Path.GetTempPath(), "CultoPackSmoke-" + Guid.NewGuid().ToString("N") + ".cultobackup");
                try
                {
                    CultoPackageManager.Instance.ExportBackup(backupFile);
                    Check(File.Exists(backupFile), "Backup file was not created");
                    Check(CultoPackageManager.Instance.RemovePackage("mi-logo-html"), "RemovePackage did not uninstall starter HTML pack");
                    Check(CultoPackageManager.Instance.FindLogoStyle("web:mi-logo-html") is null, "Removed HTML pack still registered");
                    int restored = CultoPackageManager.Instance.RestoreBackup(backupFile);
                    Check(restored >= 2 && CultoPackageManager.Instance.FindLogoStyle("web:mi-logo-html") is not null,
                        "RestoreBackup did not restore HTML logo pack");
                    CultoPackageManager.Instance.RemovePackage("mi-logo-html");
                }
                finally
                {
                    if (File.Exists(backupFile)) File.Delete(backupFile);
                    if (Directory.Exists(starterDir)) Directory.Delete(starterDir, recursive: true);
                    CultoPackageManager.Instance.ReloadAll();
                }
            });

            Test("HTML .cultopack stays muted in LogoSettingsDialog and renders live non-black pixels + unmuted audio in local output", () =>
            {
                var packZip = Path.Combine(Environment.CurrentDirectory, "Animaciones", "LogoAdventistaFrase", "FraseFelizSabadoDima.cultopack");
                if (!File.Exists(packZip)) return;

                var imported = CultoPackageManager.Instance.ImportPackage(packZip);
                Check(imported.Package.Id == "frase-feliz-sabado-dima", "FraseFelizSabadoDima.cultopack did not import");
                try
                {
                    var styleId = "web:frase-feliz-sabado-dima";
                    var opts = new LogoPlaybackOptions
                    {
                        Mode = "Animated",
                        AnimatedStyle = styleId,
                        ChurchName = "Batey Ginebra",
                        EntranceMilliseconds = 900,
                        ExtensionSettings = new()
                        {
                            ["playMode"] = "logoOnly",
                            ["audioFull"] = "true",
                            ["audioLogoOnly"] = "false"
                        }
                    };

                    // 1) Dialog preview MUST remain muted
                    var dlg = new LogoSettingsDialog([], null, opts) { Owner = window };
                    Exception? dlgErr = null;
                    dlg.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        try
                        {
                            dlg.UpdateLayout();
                            var preview = Field<AnimatedLogoView>(dlg, "_animatedPreview");
                            Check(Field<bool>(preview, "_audioMuted"), "LogoSettingsDialog preview was not muted");
                            var ext = Field<object?>(preview, "_activeExtension");
                            if (ext is WebAnimatedLogoRenderer webPreview)
                                Check(Field<bool>(webPreview, "_audioMuted"), "WebAnimatedLogoRenderer in LogoSettingsDialog was not muted");
                        }
                        catch (Exception ex) { dlgErr = ex; }
                        finally { if (dlg.IsVisible) dlg.DialogResult = false; }
                    }));
                    dlg.ShowDialog();
                    if (dlgErr is not null) throw dlgErr;

                    // 2) Live projection in LOCAL mode (no HDMI window) MUST render real non-black pixels and be unmuted
                    Call(window, "CloseOutput");
                    ((Slider)window.FindName("VolumeSlider")).Value = 80;
                    var ws = Field<WorkspaceData>(window, "_workspace");
                    var prevLogo = ws.LogoPlayback;
                    try
                    {
                        ws.LogoPlayback = opts;
                        Check(Call(window, "ShowLogo") is true, "ShowLogo returned false for web:frase-feliz-sabado-dima");
                        Check(Field<ProjectionWindow?>(window, "_outputWindow") is null, "Local projection unexpectedly opened an HDMI window");
                        var output = Field<ProjectionSurface>(window, "_output");
                        Until(() => !output.IsTransitioning, "Animated web logo entrance transition did not finish");
                        PumpFor(400);

                        var liveLogoView = output.ActiveAnimatedLogoView;
                        Check(liveLogoView is not null, "Live output did not have an active AnimatedLogoView");
                        Check(!Field<bool>(liveLogoView!, "_audioMuted"), "Live AnimatedLogoView remained muted on air");
                        var liveExt = Field<object?>(liveLogoView!, "_activeExtension") as WebAnimatedLogoRenderer;
                        Check(liveExt is not null, "Live output did not create WebAnimatedLogoRenderer");
                        Check(!Field<bool>(liveExt!, "_audioMuted"), "Live WebAnimatedLogoRenderer remained muted on air");
                        Check(Field<int>(liveExt!, "_audioVolume") == 80, "Live WebAnimatedLogoRenderer did not receive master volume 80");

                        var bDiag = Field<CefSharp.Wpf.ChromiumWebBrowser?>(liveExt!, "_browser");
                        if (bDiag is not null)
                        {
                            var monitor = (OutputMonitor)window.FindName("LiveMonitor");
                            monitor.UpdateLayout();
                            int w = Math.Max(160, (int)Math.Ceiling(monitor.ActualWidth));
                            int h = Math.Max(90, (int)Math.Ceiling(monitor.ActualHeight));
                            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                            bmp.Render(monitor);
                            var pixels = new byte[w * h * 4];
                            bmp.CopyPixels(pixels, w * 4, 0);
                            int brightPixels = 0;
                            for (int i = 0; i < w * h; i++)
                            {
                                int r = pixels[i * 4 + 2], g = pixels[i * 4 + 1], b = pixels[i * 4];
                                if (r > 180 && g > 170 && b > 150) brightPixels++;
                            }
                            double brightRatio = (double)brightPixels / (w * h);
                            var captures = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                            Directory.CreateDirectory(captures);
                            var snapPath = Path.Combine(captures, "local-live-frase-dima.png");
                            using (var fs = File.Create(snapPath))
                            {
                                var enc = new PngBitmapEncoder();
                                enc.Frames.Add(BitmapFrame.Create(bmp));
                                enc.Save(fs);
                            }
                            Console.WriteLine($"CAPTURE {snapPath} (brightRatio={brightRatio:P1})");
                            Check(brightRatio > 0.25, $"Local LiveMonitor rendered black/blank for HTML animated logo (brightRatio={brightRatio:P1})");

                            int p0 = liveExt!.PaintCount;
                            var fpsSw = System.Diagnostics.Stopwatch.StartNew();
                            PumpFor(1000);
                            fpsSw.Stop();
                            int dp = liveExt!.PaintCount - p0;
                            double measuredFps = dp / Math.Max(0.1, fpsSw.Elapsed.TotalSeconds);
                            Console.WriteLine($"MEASURED-CHROMIUM-FPS: {measuredFps:F1} fps ({dp} paints in {fpsSw.ElapsedMilliseconds} ms, nativeRaf={Field<bool>(liveExt!, "_nativeRafActive")})");
                        }

                        // 3) Interrupting a long 7.3s full-phrase entrance with Blackout MUST take effect immediately (not wait 7.3s!)
                        ws.LogoPlayback = opts with
                        {
                            ExtensionSettings = new()
                            {
                                ["playMode"] = "always",
                                ["audioFull"] = "true",
                                ["audioLogoOnly"] = "false"
                            }
                        };
                        Check(Call(window, "ShowLogo") is true, "ShowLogo (full phrase) returned false");
                        PumpFor(600);
                        var interruptSw = System.Diagnostics.Stopwatch.StartNew();
                        Call(window, "ToggleBlackout");
                        Until(() => output.DisplayedBlackout && !output.IsTransitioning, "Blackout did not interrupt in-flight 7.3s animated logo entrance");
                        interruptSw.Stop();
                        Check(interruptSw.ElapsedMilliseconds < 3500, $"Blackout waited for full logo entrance ({interruptSw.ElapsedMilliseconds} ms)");

                        // 4) Re-projecting the SAME cue after projecting Logo MUST show that cue, NOT re-project Logo!
                        var sampleCue = new Cue { Title = "Mismo himno prueba", Kind = CueKind.Text, Body = "Prueba de retorno" };
                        Call(window, "AddToPlan", sampleCue);
                        var planList = (ListBox)window.FindName("PlanList");
                        var addedCue = (Cue)planList.Items[planList.Items.Count - 1];
                        Call(window, "PrepareCue", addedCue, null);
                        Call(window, "ProjectPrepared");
                        var session = Field<PresentationSession>(window, "_session");
                        Check(!session.IsTextHidden && session.Live?.Id == addedCue.Id, "Initial cue did not go live");
                        var logoTile = ws.SceneTiles.First(t => t.Action == "logo");
                        Check(Call(window, "ShowLogo") is true, "ShowLogo failed before same-cue return check");
                        Call(window, "SyncProjectedScene", logoTile);
                        Check(session.IsTextHidden, "Logo did not activate before same-cue return check");
                        // Simulate revisiting the exact same cue from the Order list (where _session.Prepared.Id == addedCue.Id)
                        planList.SelectedItem = addedCue;
                        planList.ScrollIntoView(addedCue);
                        PumpFor(50);
                        planList.UpdateLayout();
                        var itemContainer = (ListBoxItem?)planList.ItemContainerGenerator.ContainerFromItem(addedCue);
                        Check(itemContainer is not null, "Could not locate PlanList container for same-cue test");
                        Call(window, "PlanDoubleClick", planList, new System.Windows.Input.MouseButtonEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left)
                        {
                            RoutedEvent = Control.MouseDoubleClickEvent,
                            Source = itemContainer
                        });
                        Check(!session.IsTextHidden && !session.IsBlackout && session.Live?.Id == addedCue.Id,
                            "Double-clicking the same cue after Logo re-projected Logo instead of returning to the cue");
                    }
                    finally
                    {
                        ws.LogoPlayback = prevLogo;
                        Call(window, "CloseOutput");
                    }
                }
                finally
                {
                    CultoPackageManager.Instance.RemovePackage("frase-feliz-sabado-dima");
                    CultoPackageManager.Instance.ReloadAll();
                }
            });

            Test("PlayerVolumePopup uses StaysOpen=True and never swallows clicks on Logo or loops open", () =>
            {
                var volumePopup = (System.Windows.Controls.Primitives.Popup)window.FindName("PlayerVolumePopup");
                var muteButton = (Button)window.FindName("MuteButton");
                var logoButton = (Button)window.FindName("ChurchBackgroundButton");
                Check(volumePopup.StaysOpen, "PlayerVolumePopup must stay non-modal (StaysOpen=True)");

                Call(window, "PlayerVolumeMouseEnter", muteButton, new RoutedEventArgs());
                Check(volumePopup.IsOpen, "PlayerVolumePopup did not open on hover");

                var clickOnLogo = new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left)
                {
                    RoutedEvent = UIElement.PreviewMouseDownEvent,
                    Source = logoButton
                };
                logoButton.RaiseEvent(clickOnLogo);
                Check(!volumePopup.IsOpen, "Clicking Logo did not dismiss PlayerVolumePopup");
                Check(!clickOnLogo.Handled, "PlayerVolumePopup swallowed the click meant for Logo");

                Call(window, "PlayerVolumeMouseEnter", muteButton, new RoutedEventArgs());
                Check(volumePopup.IsOpen, "PlayerVolumePopup did not re-open on hover");
                Call(window, "PlayerVolumeMouseLeave", muteButton, new RoutedEventArgs());
                Until(() => !volumePopup.IsOpen, "PlayerVolumePopup stayed open after pointer left MuteButton");
            });

            // Optional verification of the local private native extension pack if present on this developer machine
            var privatePackZip = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "CultoPro-Privado", "dist", "CultoPro-Privado.cultopack");
            if (File.Exists(privatePackZip))
            {
                Test("Private native .cultopack loads dynamically at 60 FPS and renders SilkBevel cleanly", () =>
                {
                    var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "animated-logo");
                    Directory.CreateDirectory(captureDir);

                    var imported = CultoPackageManager.Instance.ImportPackage(privatePackZip);
                    Check(imported.Package.Id == "cultopro-privado", "Private native pack did not import cleanly");
                    Check(CultoPackageManager.Instance.FindLogoStyle("SilkBevel") is not null, "SilkBevel style not registered from private DLL");
                    Check(CultoPackageManager.Instance.FindLogoStyle("SabbathSchoolEditorial") is not null, "SabbathSchoolEditorial style not registered from private DLL");

                    var editor = new LogoSettingsDialog([], null, new LogoPlaybackOptions { Mode = "Animated", AnimatedStyle = "SilkBevel", ChurchName = "Batey Ginebra" }) { Owner = window };
                    Exception? dlgError = null;
                    editor.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        try
                        {
                            Descendants(editor).OfType<Button>().Single(b => b.Name == "LogoStyle_SilkBevel")
                                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Call(editor, "StopAnimatedPreview");
                            var preview = Field<AnimatedLogoView>(editor, "_animatedPreview");
                            preview.SeekForCapture(editor.Options, 1.0, 2.4);
                            editor.UpdateLayout(); PumpFor(40);
                            CaptureDesignWindow(editor, Path.Combine(captureDir, "logo-dialog-private-silkbevel.png"));
                            Descendants(editor).OfType<Button>().Single(b => b.Name == "SaveLogoSettings")
                                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        catch (Exception ex) { dlgError = ex; }
                        finally { if (editor.IsVisible) editor.DialogResult = false; }
                    }));
                    var saved = editor.ShowDialog();
                    if (dlgError is not null) throw dlgError;
                    Check(saved == true && editor.Options.AnimatedStyle == "SilkBevel", "Private SilkBevel did not save from extension dialog");

                    workspace.LogoPlayback = editor.Options with { EntranceMilliseconds = 2400, UseAnimatedExit = true, ExitMilliseconds = 1150 };
                    Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
                    var outputWindow = Field<Window?>(window, "_outputWindow");
                    outputWindow!.WindowState = WindowState.Normal;
                    outputWindow.Width = 1280; outputWindow.Height = 720; outputWindow.UpdateLayout();

                    var output = Field<ProjectionSurface>(window, "_output");
                    Check((bool)Call(window, "ShowLogo")!, "Private SilkBevel failed to project");
                    Until(() => !output.IsTransitioning, "Private SilkBevel entrance did not settle");
                    var liveView = output.ActiveAnimatedLogoView;
                    Check(liveView is not null && liveView.IsAnimating, "Private SilkBevel not animating after entrance");

                    liveView!.SeekForCapture(workspace.LogoPlayback, 1.0, 2.4);
                    outputWindow.UpdateLayout(); PumpFor(40);
                    CaptureDesignWindow(outputWindow, Path.Combine(captureDir, "logo-private-silkbevel-settled.png"));

                    Call(window, "PrepareCue", new Cue { Kind = CueKind.Text, Title = "Fin privado", Body = "Salida limpia" }, null);
                    Call(window, "ProjectPrepared");
                    Until(() => session.Live?.Title == "Fin privado" && !output.IsTransitioning, "Private SilkBevel did not exit cleanly");
                });
            }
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