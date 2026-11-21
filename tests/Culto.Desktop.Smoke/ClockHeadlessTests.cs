using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;
using Culto.Desktop.Projection;

internal static partial class Program
{
    private static int RunClockHeadlessTests()
    {
        // No Application, Window, dispatcher pump, player or user profile.
        var windows = HwndSource.CurrentSources.Cast<PresentationSource>().Count();
        var assembly = typeof(ProjectionSurface).Assembly;
        var viewType = assembly.GetType("Culto.Desktop.Projection.ProjectionClockView");
        Test("A projected clock renders the configured countdown and current time", () =>
        {
            Check(viewType is not null, "There is no native clock view to project");
            using var surface = new ProjectionSurface(preview: true);
            var cue = new Cue { Kind = CueKind.Text, Clock = new() { Mode = ProjectionClockMode.Countdown, DurationSeconds = 90 } };
            surface.ShowCue(cue);
            surface.Measure(new Size(640, 360)); surface.Arrange(new Rect(0, 0, 640, 360)); surface.UpdateLayout();
            var view = Descendants(surface).FirstOrDefault(item => item.GetType() == viewType);
            Check(view is not null, "Clock cue became static or empty text");
            Check(Descendants(view!).OfType<TextBlock>().Any(text => text.Text == "01:30"), "Countdown did not render its duration");
            surface.ShowCue(new Cue { Kind = CueKind.Text, Clock = new() { ShowSeconds = false } });
            surface.UpdateLayout();
            Check(Descendants(surface).OfType<TextBlock>().Any(text => text.Text == DateTime.Now.ToString("HH:mm")), "Current-time clock was not displayed");
        });
        foreach (var smooth in new[] { false, true })
        Test($"Clock overlay preserves scene, blackout and volume (mixer={smooth})", () =>
        {
            var setOverlay = typeof(ProjectionSurface).GetMethod("SetClockOverlay");
            Check(setOverlay is not null, "No independent clock overlay exists");
            using var surface = new ProjectionSurface(smoothTransitions: smooth) { Volume = 37 };
            var live = new Cue { Kind = CueKind.Text, Title = "Existing scene", Body = "Keep this scene" };
            surface.ShowCue(live);
            var options = new ProjectionClockOptions { Overlay = true, Position = ClockPosition.BottomRight };
            var existingComposition = surface.Content;
            setOverlay!.Invoke(surface, [options]);
            Check(ReferenceEquals(existingComposition, surface.Content), "Adding a clock detached and reparented the running compositor");
            surface.Measure(new Size(640, 360)); surface.Arrange(new Rect(0, 0, 640, 360)); surface.UpdateLayout();
            var overlay = Descendants(surface).OfType<FrameworkElement>().Single(item => item.GetType() == viewType);
            Check(surface.DisplayedCue?.Id == live.Id && surface.Volume == 37, "Adding a clock replaced the scene or its sound state");
            surface.ShowCue(live, blackout: true);
            Check(overlay.Visibility == Visibility.Collapsed, "Blackout left the clock visible");
            surface.ShowCue(live);
            Check(overlay.Visibility == Visibility.Visible, "Returning from blackout lost the clock");
            var other = new Cue { Kind = CueKind.Text, Body = "Next scene" };
            surface.ShowCue(other);
            Check(overlay.Visibility == Visibility.Visible && surface.DisplayedCue?.Id == other.Id, "Changing scenes removed the independent overlay");
            setOverlay.Invoke(surface, [null]);
            Check(overlay.Visibility == Visibility.Collapsed && surface.DisplayedCue?.Id == other.Id, "Hiding the clock changed the scene");
        });
        Test("Clock panel controls prepare and project explicitly and keep order duplicates independent", () =>
        {
            var type = assembly.GetType("Culto.Desktop.ClockPanel");
            Check(type is not null, "The clock/timer control panel is missing");
            using var panel = (IDisposable)Activator.CreateInstance(type!)!;
            var control = (FrameworkElement)panel;
            var selected = type!.GetProperty("SelectedCue")!;
            T Find<T>(string name) where T : FrameworkElement => (T)control.FindName(name);
            var mode = Find<ComboBox>("ClockMode"); mode.SelectedIndex = 1;
            Find<TextBox>("ClockMinutes").Text = "2"; Find<TextBox>("ClockSeconds").Text = "15";
            var cue = (Cue)selected.GetValue(panel)!;
            Check(cue.Clock is { Mode: ProjectionClockMode.Countdown, DurationSeconds: 135 } && !cue.Clock.Timer.IsRunning,
                "Editing the timer started it or lost the requested duration");
            Cue? prepared = null, projected = null, added = null;
            var typed = (Culto.Desktop.ClockPanel)panel;
            typed.PrepareRequested += item => prepared = item;
            typed.ProjectRequested += item => projected = item;
            typed.AddToOrderRequested += item => added = item;
            Find<Button>("ClockPrepare").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(ReferenceEquals(prepared, cue) && projected is null && added is null, "Prepare unexpectedly projected or added content");
            Find<TextBox>("ClockSeconds").Text = "60";
            Check(!Find<Button>("ClockProject").IsEnabled, "Invalid seconds still allow projection");
            Find<Button>("ClockProject").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(projected is null, "Invalid duration was sent for projection");
            Find<TextBox>("ClockSeconds").Text = "15";
            Find<TextBox>("ClockMinutes").Text = "1440"; Find<TextBox>("ClockSeconds").Text = "0";
            Check(cue.Title == "Temporizador 24:00:00", "The maximum duration wrapped its title back to zero hours");
            Find<TextBox>("ClockMinutes").Text = "2"; Find<TextBox>("ClockSeconds").Text = "15";
            Find<Button>("ClockProject").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<Button>("ClockAddToOrder").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(ReferenceEquals(projected, cue) && ReferenceEquals(added, cue), "Explicit projection/order actions lost the chosen cue");
            Find<Button>("ClockStart").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(cue.Clock!.Timer.IsRunning, "Start did not start the chosen timer");
            Find<Button>("ClockPause").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!cue.Clock.Timer.IsRunning, "Pause did not stop elapsed time");
            Find<Button>("ClockReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(cue.Clock.Timer.Remaining == TimeSpan.FromSeconds(135), "Reset did not restore the duration");
            var duplicate = cue.Copy(newId: true);
            duplicate.Clock!.Timer.Start();
            Check(!cue.Clock.Timer.IsRunning, "An independent order timer started another timer");
            control.Measure(new Size(520, 760)); control.Arrange(new Rect(0, 0, 520, 760)); control.UpdateLayout();
            var bitmap = new RenderTargetBitmap(520, 760, 96, 96, PixelFormats.Pbgra32); bitmap.Render(control);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(".tools"); using var file = File.Create(".tools/clock-panel.png"); encoder.Save(file);
        });
        Check(HwndSource.CurrentSources.Cast<PresentationSource>().Count() == windows, "Clock checks opened a native window");
        Console.WriteLine($"Clock headless checks: {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }
}
