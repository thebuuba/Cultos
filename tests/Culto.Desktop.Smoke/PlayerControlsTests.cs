using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunPlayerControlsTests(MainWindow window)
    {
        var volume = (Slider)window.FindName("VolumeSlider");
        var oldVolume = volume.Value;
        var cue = new Cue { Title = "Reproductor de prueba", Kind = CueKind.Video,
            FilePath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") };
        try
        {
            Call(window, "CloseOutput"); volume.Value = 0;
            Call(window, "PrepareCue", cue, null); Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            var preview = Field<ProjectionSurface>(window, "_preview");
            Until(() => output.IsPlaying && output.Duration > 0 && !output.IsTransitioning,
                "Player test video did not load");
            output.SetPaused(true);
            PumpFor(100);

            Test("Inline player has a full-width progress bar above compact controls without a fade button", () =>
            {
                Call(window,"PlacePlaybackOverlay",window.FindName("LiveOverlayHost"));
                Call(window,"ShowPlaybackOverlay",true);window.UpdateLayout();PumpFor(180);
                var panel=(FrameworkElement)window.FindName("MediaPlaybackPanel");
                var viewport=(Border)window.FindName("OutputViewport");
                Check(viewport.BorderThickness==new Thickness(0),"Green live border remains");
                Check(panel.ActualHeight<=110,"Inline player exceeds its reference gradient and two compact rows");
                var gradient=(System.Windows.Media.LinearGradientBrush)((Border)window.FindName("PlayerGradientBackground")).Background;
                Check(gradient.GradientStops[0].Color.A==0 && gradient.GradientStops[1].Color.A==128 && gradient.GradientStops[2].Color.A==217,"Player opacity differs from the reference 0/50/85 percent");
                Check(((FrameworkElement)window.FindName("LiveOverlayHost")).Margin==new Thickness(0)
                    && ((FrameworkElement)window.FindName("PreviewOverlayHost")).Margin==new Thickness(0),"Player has an inset gap around the picture");
                foreach(var name in new[]{"PauseButton","PositionSlider","TimeText","OutputDurationText","MuteButton","OutputSkipBackButton","OutputSkipForwardButton","PlayerFullscreenButton"})
                    CheckWithin((FrameworkElement)window.FindName(name),viewport,new Rect(viewport.RenderSize),name);
                var seekBounds = BoundsWithin((FrameworkElement)window.FindName("PositionSlider"),panel);
                var pauseBounds = BoundsWithin((FrameworkElement)window.FindName("PauseButton"),panel);
                Check(seekBounds.Bottom <= pauseBounds.Top + 2 && seekBounds.Width >= panel.ActualWidth - 21,"Progress bar does not span the row above the controls");
                Check(!Descendants(panel).OfType<TextBlock>().Any(t=>t.Text=="Fundido"),"Inline player contains the excluded fade button");
                Check(((Button)window.FindName("PauseButton")).Background is System.Windows.Media.SolidColorBrush {Color.A:0},"Large colored play button remains");
                ((UIElement)panel).BeginAnimation(UIElement.OpacityProperty,null); panel.Opacity=1;
                CaptureDesignWindow(window,Path.Combine(Environment.CurrentDirectory,".tools","minimal-player.png"));
            });

            Test("Inline fullscreen mirrors the same output and volume popup changes its volume", () =>
            {
                var volumePopup = (Popup)window.FindName("PlayerVolumePopup");
                Check(volumePopup.StaysOpen, "Volume popup must use StaysOpen=True so it never captures global mouse input or swallows clicks on Logo/Proyectar");
                Call(window,"PlayerVolumeMouseEnter",window.FindName("MuteButton"),new RoutedEventArgs());
                Check(volumePopup.IsOpen,"Volume popup did not open");
                volume.Value=23; Check(output.Volume==23,"Popup volume did not control output");

                // Clicking Logo while the volume popup is open must dismiss it without swallowing the click.
                var logoButton = (Button)window.FindName("ChurchBackgroundButton");
                var clickOnLogo = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                {
                    RoutedEvent = UIElement.PreviewMouseDownEvent,
                    Source = logoButton
                };
                logoButton.RaiseEvent(clickOnLogo);
                Check(!volumePopup.IsOpen, "Clicking Logo did not dismiss the volume popup");
                Check(!clickOnLogo.Handled, "Volume popup swallowed the click destined for Logo");

                // Hover leave closes the popup cleanly after its short grace delay without looping open.
                Call(window,"PlayerVolumeMouseEnter",window.FindName("MuteButton"),new RoutedEventArgs());
                Check(volumePopup.IsOpen,"Volume popup did not reopen on hover");
                Call(window,"PlayerVolumeMouseLeave",window.FindName("MuteButton"),new RoutedEventArgs());
                Until(() => !volumePopup.IsOpen, "Volume popup stayed stuck open after pointer left MuteButton");

                Call(window,"PlayerFullscreenClick",window,new RoutedEventArgs());
                var fullscreen=Field<Window>(window,"_outputPlayerWindow");
                Check(fullscreen.WindowStyle==WindowStyle.None && ReferenceEquals(output,Field<ProjectionSurface>(window,"_output")),"Fullscreen replaced playback or retained its title bar");
                fullscreen.Close(); window.Activate();
            });

            Test("Reference transport remains keyboard reachable and transfers to the preview", () =>
            {
                Call(window,"FollowLivePreview");
                Call(window,"PlacePlaybackOverlay",window.FindName("PreviewOverlayHost"));
                Call(window,"ShowPlaybackOverlay",true); window.UpdateLayout();
                Check(((FrameworkElement)window.FindName("PreviewViewport")).IsAncestorOf((DependencyObject)window.FindName("MediaPlaybackPanel")),"Preview did not receive the same transport");
                var mute=(Button)window.FindName("MuteButton"); mute.Focus();
                Check(mute.IsKeyboardFocused,"Focusing mute unexpectedly moved focus into volume");
                ((Popup)window.FindName("PlayerVolumePopup")).IsOpen=false;
                Call(window,"PlacePlaybackOverlay",window.FindName("LiveOverlayHost"));
                var panel=(UIElement)window.FindName("MediaPlaybackPanel");
                Call(window,"ShowPlaybackOverlay",false);
                panel.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(window)!,Environment.TickCount,Key.Space) { RoutedEvent=Keyboard.PreviewKeyDownEvent });
                Check(panel.IsHitTestVisible,"Keyboard did not reveal the transport");
                ((Button)window.FindName("PauseButton")).Focus();
                Call(window,"ShowPlaybackOverlay",true); window.UpdateLayout(); PumpFor(180);
            });

            RunSeekPointerTests(window);
            Test("Player scrubbing preserves the selected position and paused output", () =>
            {
                var slider = (Slider)window.FindName("PositionSlider");
                slider.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
                slider.Value = .6;
                Call(window, "TimerTick", null, EventArgs.Empty);
                Check(Math.Abs(slider.Value - .6) < .001, "Playback timer overwrote the drag position");
                slider.RaiseEvent(new DragCompletedEventArgs(0, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
                Until(() => Math.Abs(output.Position / output.Duration - .6) < .15, "Dragging did not seek native output");
                Check(output.IsPaused && !output.IsPlaying, "Seeking resumed paused output");
                Check(!Field<bool>(window, "_outputScrubbing"), "Drag did not release seek state");
                slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent, Handled = true });
                slider.Value = .35;
                Call(window, "TimerTick", null, EventArgs.Empty);
                Check(Math.Abs(slider.Value - .35) < .001, "A handled track click lost its position to the timer");
                slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Handled = true });
                Until(() => Math.Abs(output.Position / output.Duration - .35) < .15, "Handled track click did not seek");
                Check(!Field<bool>(window, "_outputScrubbing") && !slider.IsMouseCaptured, "Track release retained scrubbing or mouse capture");
            });

            Test("Player skip controls operate the shared output without a preview decoder", () =>
            {
                output.Seek(.6); PumpFor(150);
                ((Button)window.FindName("OutputSkipBackButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Until(() => output.Position < .3, "Output rewind did not clamp to the beginning");
                Check(output.IsPaused && !preview.IsPlaying && preview.Duration == 0, "Skip started another player or resumed output");
            });

            Test("Player mute restores chosen volume and play controls expose their state", () =>
            {
                volume.Value = 37;
                var mute = (Button)window.FindName("MuteButton");
                mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(volume.Value == 0 && output.Volume == 0 && AutomationProperties.GetName(mute) == "Restaurar volumen", "Mute did not silence output");
                mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(volume.Value == 37 && output.Volume == 37, "Unmute lost the chosen volume");
                Call(window, "TimerTick", null, EventArgs.Empty);
                var pause = (Button)window.FindName("PauseButton");
                Check(AutomationProperties.GetName(pause) == "Reproducir salida", "Paused playback has no accessible play label");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Until(() => output.IsPlaying, "Play control did not resume output");
                Check(AutomationProperties.GetName(pause) == "Pausar salida", "Running playback has no accessible pause label");
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Until(() => !output.IsPlaying, "Pause control did not pause output");
            });

            Test("Logo and black hide and deactivate the retained video controls", () =>
            {
                var session=Field<PresentationSession>(window,"_session");
                var workspace=Field<WorkspaceData>(window,"_workspace");
                var oldBackground=workspace.BackgroundImagePath;
                var imagePath=Path.Combine(Path.GetTempPath(),"CultoPlayerLogo-"+Guid.NewGuid().ToString("N")+".png");
                var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(
                    System.Windows.Media.Imaging.BitmapSource.Create(1,1,96,96,System.Windows.Media.PixelFormats.Bgr32,null,new byte[]{0,0,0,255},4)));
                using(var stream=File.Create(imagePath))encoder.Save(stream);
                try
                {
                    workspace.BackgroundImagePath=imagePath;
                    foreach(var keep in new[]{false,true})
                    {
                        output.Seek(0);output.SetPaused(false);
                        Check((bool)Call(window,keep ? "ShowLogoPreservingAudio" : "ShowLogo")!,"Logo did not activate");
                        Until(()=>output.DisplayedHidden && !output.IsTransitioning,"Logo did not finish its transition");
                        foreach(var update in new[]{"UpdateUsabilityState","UpdateBackgroundAudioState"})
                        {
                            Call(window,update);Call(window,"ShowPlaybackOverlay",true);
                            var panel=(FrameworkElement)window.FindName("MediaPlaybackPanel");
                            Check(panel.Visibility == (keep ? Visibility.Visible : Visibility.Collapsed), "Logo transport visibility ignored its audio channel after " + update);
                        }
                        Check(keep ? output.IsPlaying && output.HasBackgroundMedia : !output.IsPlaying, "Logo did not honor its one-shot audio action");
                        Call(window,keep ? "ShowBlackPreservingAudio" : "ShowBlackBackdrop");
                        Until(()=>output.DisplayedBlackout && !output.IsTransitioning,"Black transition did not finish");
                        Call(window,"TimerTick",null,EventArgs.Empty);
                        Check(((FrameworkElement)window.FindName("MediaPlaybackPanel")).Visibility == (keep ? Visibility.Visible : Visibility.Collapsed), "Black transport visibility ignored its audio channel");
                        session.RestoreContent();Call(window,"ApplyBackdropTransition");
                        Until(()=>!output.DisplayedBlackout && !output.DisplayedHidden && !output.IsTransitioning,"Video did not restore");
                        Call(window,"UpdateBackgroundAudioState");
                        Check(((FrameworkElement)window.FindName("MediaPlaybackPanel")).Visibility==Visibility.Visible,"Restored video lost its controls");
                        output.SetPaused(true);
                    }
                }
                finally { workspace.BackgroundImagePath=oldBackground;File.Delete(imagePath); }
            });

            Test("Advancing a prepared video in preview projects directly from that position and Restart returns to zero", () =>
            {
                var videoPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv");
                var textCue = new Cue { Title = "Antes del video", Kind = CueKind.Text, Body = "Escena previa" };
                Call(window, "PrepareCue", textCue, null);
                Call(window, "ProjectPrepared");
                Until(() => !output.IsTransitioning, "Text cue did not settle");

                var preview = Field<ProjectionSurface>(window, "_preview");
                var videoCue = new Cue { Title = "Video adelantado", Kind = CueKind.Video, FilePath = videoPath };
                Call(window, "PrepareCue", videoCue, null);
                Until(() => preview.Duration > 0 && preview.IsPlaying, "Preview video did not load duration");

                var targetFraction = 0.55;
                var expectedSeconds = preview.Duration * targetFraction;
                Call(window, "SeekPreviewToFraction", targetFraction);
                preview.SetPaused(true);
                Call(window, "UpdatePreviewPlaybackUi");
                var badge = (FrameworkElement)window.FindName("PreviewStartIndicator");
                Check(badge.Visibility == Visibility.Visible, "Preview start badge did not appear after seeking");
                Check(preview.Volume == 0, "Preview video became audible while seeking");

                Call(window, "ProjectPrepared");
                Until(() => !output.IsTransitioning && output.IsPlaying && output.Duration > 0, "Projected video did not start");
                PumpFor(250);
                Check(output.Position >= Math.Max(0.5, expectedSeconds - 1.5),
                    $"Projected video started at {output.Position:0.00}s instead of near {expectedSeconds:0.00}s");
                Check(badge.Visibility == Visibility.Collapsed, "Preview start badge stayed visible after going live");

                output.Restart();
                PumpFor(300);
                Check(output.Position < Math.Max(1.5, expectedSeconds - 0.5),
                    $"Restart did not return to 0:00 (position={output.Position:0.00}s)");
                output.SetPaused(true);
            });
        }
        finally { Call(window, "CloseOutput"); volume.Value = oldVolume; }
    }

    private static int RunPreviewStartHeadlessTests()
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
        var videoPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv");
        Test("Cue StartTimeSeconds is transient, preserved by projection copy, and cleared on order duplicate", () =>
        {
            var cue = new Cue { Title = "Video", Kind = CueKind.Video, FilePath = videoPath, StartTimeSeconds = 75.5 };
            var json = System.Text.Json.JsonSerializer.Serialize(cue);
            Check(!json.Contains("StartTimeSeconds", StringComparison.Ordinal), "StartTimeSeconds leaked into workspace JSON");
            Check(cue.Copy().StartTimeSeconds == 75.5, "Projection copy dropped StartTimeSeconds");
            Check(cue.Copy(newId: true).StartTimeSeconds is null, "Order duplicate kept StartTimeSeconds");
        });

        Test("ProjectionSurface honors StartTimeSeconds via LibVLC start-time and Restart resets to zero", () =>
        {
            using var surface = new ProjectionSurface(preview: false, smoothTransitions: false) { Volume = 0 };
            var baseline = new Cue { Title = "Duracion", Kind = CueKind.Video, FilePath = videoPath };
            surface.ShowCue(baseline);
            Until(() => surface.IsPlaying && surface.Duration > 0, "Fixture video did not load in headless ProjectionSurface");
            var duration = surface.Duration;
            var targetStart = Math.Min(Math.Max(1.0, duration * 0.55), Math.Max(1.0, duration - 1.0));

            var seekedCue = new Cue { Title = "Adelantado", Kind = CueKind.Video, FilePath = videoPath, StartTimeSeconds = targetStart };
            surface.ShowCue(seekedCue);
            Until(() => surface.IsPlaying && surface.Position > 0.4, "Seeked video did not start playing");
            PumpFor(250);
            Check(surface.Position >= Math.Max(0.5, targetStart - 1.2),
                $"Video with StartTimeSeconds={targetStart:0.00}s started at {surface.Position:0.00}s");

            surface.Restart();
            Until(() => surface.IsPlaying, "Restarted video did not resume");
            PumpFor(250);
            Check(surface.Position < Math.Max(1.5, targetStart - 0.3),
                $"Restart did not clear :start-time (position={surface.Position:0.00}s)");
        });

        Console.WriteLine($"Preview start headless checks: {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }
}
