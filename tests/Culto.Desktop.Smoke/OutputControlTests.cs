using System.Windows;
using System.Windows.Controls;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunOutputControlTests(MainWindow window)
    {
        Test("External attach and close preserve playback and visible console-only controls", () =>
        {
            Call(window, "CloseOutput");
            var video = new Cue { Title = "Traspaso local", Kind = CueKind.Video, FilePath = System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", "test.mkv") };
            Call(window, "PrepareCue", video, null); Call(window, "ProjectPrepared");
            var renderer = Field<ProjectionSurface>(window, "_output"); renderer.Loop = true;
            Until(() => renderer.IsPlaying && !renderer.IsTransitioning, "Local video did not begin");
            var prepared = Field<PresentationSession>(window, "_session").Prepared;
            var panel = (FrameworkElement)window.FindName("MediaPlaybackPanel");
            var production = (FrameworkElement)window.FindName("ProductionPanel");
            var surface = renderer.ActiveSurface;
            var before = renderer.Position;
            Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
            var external = Field<ProjectionWindow>(window, "_outputWindow");
            Check(ReferenceEquals(renderer, external.Content) && renderer.IsPlaying && renderer.Position >= before - .1, "Opening HDMI restarted/replaced local playback");
            Until(() => ((OutputMonitor)window.FindName("LiveMonitor")).IsConnected, "HDMI monitor did not connect");
            Call(window, "PlacePlaybackOverlay", window.FindName("LiveOverlayHost"));
            Call(window, "ShowPlaybackOverlay", true); panel.CaptureMouse(); window.UpdateLayout(); PumpFor(180);
            Check(panel.IsVisible && panel.Opacity > .9 && panel.IsHitTestVisible, "HDMI hid the console transport");
            Check(ReferenceEquals(((ContentControl)window.FindName("LiveOverlayHost")).Content, panel), "HDMI moved the console transport");
            var monitor = (OutputMonitor)window.FindName("LiveMonitor");
            Check(Field<IntPtr>(monitor, "_thumbnail") == IntPtr.Zero && monitor.IsConnected,
                "HDMI still uses a native thumbnail above the WPF transport");
            var viewport = (FrameworkElement)window.FindName("OutputViewport");
            foreach (var name in new[] { "PauseButton", "PositionSlider", "OutputSkipBackButton", "OutputSkipForwardButton", "MuteButton" })
            {
                var control = (FrameworkElement)window.FindName(name);
                CheckWithin(control, production, new Rect(production.RenderSize), name);
                CheckWithin(control, viewport, new Rect(viewport.RenderSize), name + " inside original player");
            }
            Check(!external.IsAncestorOf(panel) && !renderer.IsAncestorOf(panel), "Operator controls entered the external projection");
            CaptureDesignWindow(window, System.IO.Path.Combine(Environment.CurrentDirectory, ".tools", "hdmi-player-controls.png"));
            ((Button)window.FindName("PauseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Until(() => renderer.IsPaused, "HDMI console pause did not reach the existing player");
            var volume = (Slider)window.FindName("VolumeSlider");
            Call(window, "PlayerVolumeMouseEnter", window.FindName("MuteButton"), new RoutedEventArgs());
            PumpFor(80);
            Check(volume.IsVisible, "HDMI volume popup is hidden");
            var oldVolume = volume.Value;
            volume.Value = 17;
            Check(renderer.Volume == 17, "HDMI console volume did not reach the existing player");
            volume.Value = oldVolume;
            ((System.Windows.Controls.Primitives.Popup)window.FindName("PlayerVolumePopup")).IsOpen = false;
            ((Button)window.FindName("PauseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Until(() => renderer.IsPlaying, "HDMI console play did not resume the existing player");
            Check(ReferenceEquals(surface, renderer.ActiveSurface), "HDMI controls replaced the decoder");
            var preview = Field<ProjectionSurface>(window, "_preview");
            Check(!preview.IsPlaying && preview.Duration == 0, "HDMI started a second preview player");
            external.Close(); window.UpdateLayout();
            Check(Field<ProjectionWindow?>(window, "_outputWindow") is null && ReferenceEquals(renderer, Field<ProjectionSurface>(window, "_output")) && renderer.IsPlaying,
                "Closing external output stopped the local video");
            Call(window, "ShowPlaybackOverlay", true); PumpFor(180);
            Check(panel.IsVisible && panel.Opacity > .9 && panel.IsHitTestVisible, "Disconnecting HDMI hid the console controls");
            Check(ReferenceEquals(prepared, Field<PresentationSession>(window, "_session").Prepared), "External handoff changed the preview");
            System.Windows.Input.Mouse.Capture(null);
            Call(window, "ToggleBlackout");
            Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
        });
        Test("Output selection excludes the console even with a stale saved device or a secondary console", () =>
        {
            var main = new DisplayInfo("main", "Principal", 0, 0, 1920, 1080, true);
            var hdmi = new DisplayInfo("hdmi", "HDMI", 1920, 0, 1920, 1080, false);
            var third = hdmi with { DeviceName = "third" };
            Check(DisplayService.SelectOutput([main], "main", "main") is null, "Single monitor is eligible for projection");
            Check(DisplayService.SelectOutput([main, hdmi], "main", "main") == hdmi, "Saved console device overrides external output");
            Check(DisplayService.SelectOutput([main, hdmi], "hdmi", "hdmi") == main, "Primary church display cannot be used with a secondary console");
            Check(DisplayService.SelectOutput([main, hdmi, third], "third", "main") == third, "Saved external selection was ignored");
            Check(DisplayService.SelectOutput([main], "hdmi", "main") is null, "Disconnected HDMI falls back to console");
        });
        Test("Inline output switch disconnects the real monitor and preserves the prepared cue", () =>
        {
            var session = Field<PresentationSession>(window, "_session");
            var live = session.Live;
            var prepared = session.Prepared;
            var button = (System.Windows.Controls.Primitives.ToggleButton)window.FindName("ToggleOutputButton");
            var renderer = Field<ProjectionSurface>(window, "_output");
            Check(button.IsChecked == true && button.ToolTip.ToString() == "Desactivar salida", "Active output switch is not synchronized");
            Check(((TextBlock)window.FindName("OutputDisplayName")).Text.StartsWith("Pantalla "), "Selected display is absent from the output pill");
            window.UpdateLayout();
            var production = (FrameworkElement)window.FindName("ProductionPanel");
            var selector = (FrameworkElement)window.FindName("OutputSelectorPill");
            Check(!((ScrollViewer)window.FindName("LiveScroll")).IsAncestorOf(selector), "Output selection still scrolls out of view");
            CheckWithin(selector, production, new Rect(production.RenderSize), "Output display and switch");
            CaptureDesignWindow(window, System.IO.Path.Combine(Environment.CurrentDirectory, ".tools", "output-pill-active.png"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Field<ProjectionWindow?>(window, "_outputWindow") is null && !((OutputMonitor)window.FindName("LiveMonitor")).IsConnected, "Stop left output active");
            Check(ReferenceEquals(live, session.Live) && ReferenceEquals(prepared, session.Prepared), "Stop changed the session");
            Check(button.IsChecked == false && ((TextBlock)window.FindName("LiveTitleText")).Text == (live?.Title ?? "Sin contenido"), "Disabling HDMI cleared local output or left the switch on");
            Check(ReferenceEquals(renderer, Field<ProjectionSurface>(window, "_output")), "Disabling HDMI replaced the player");
            if (DisplayService.GetDisplays().Count == 1)
            {
                button.IsChecked = true;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Field<ProjectionWindow?>(window, "_outputWindow") is null, "Activate opened a rehearsal window");
                Check(button.IsChecked == false, "Unavailable output left the switch on");
            }
            Call(window, "OpenOutput", DisplayService.GetDisplays().First(), true);
            var output = Field<ProjectionWindow>(window, "_outputWindow");
            Check(!output.ShowInTaskbar && !output.ShowActivated, "Projection competes with the operator window");
            Check(ReferenceEquals(renderer, output.Content), "HDMI did not use the local renderer");
            Check(ReferenceEquals(live, session.Live) && ReferenceEquals(prepared, session.Prepared), "Reopening projected the preview");
            Check(((TextBlock)window.FindName("LiveTitleText")).Text == (live?.Title ?? "Sin contenido"), "Reopened output title disagrees with restored content");
        });
    }
}
