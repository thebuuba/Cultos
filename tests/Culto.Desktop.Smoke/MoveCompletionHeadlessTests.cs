using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;

internal static partial class Program
{
    private static int RunMoveCompletionHeadlessTests()
    {
        // Disconnected visual trees and an offscreen native worker only: no
        // Window.Show, HwndSource, media file, audio source or live user profile.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var initialWindows = HwndSource.CurrentSources.Cast<PresentationSource>().Count();
        Test("Move controls keep independent in/out values when edited and reloaded", () =>
        {
            var incoming = new MoveSettingsEditor("Incoming", "MoveIn", new() { Position = 18, Zoom = 75 });
            var outgoing = new MoveSettingsEditor("Outgoing", "MoveOut", new() { Position = 34, Zoom = 150 });
            T Control<T>(DependencyObject root, string name) where T : FrameworkElement => Descendants(root).OfType<T>().Single(c => c.Name == name);
            Control<Slider>(incoming, "MoveInZoom").Value = 83;
            Control<ComboBox>(outgoing, "MoveOutPosition").SelectedValue = 42;
            Control<ComboBox>(incoming, "MoveInEasing").SelectedValue = 2;
            var savedIn = incoming.Options; var savedOut = outgoing.Options;
            incoming.Load(new()); outgoing.Load(new());
            incoming.Load(savedIn); outgoing.Load(savedOut);
            Check(incoming.Options is { Position: 18, Zoom: 83, Easing: 2 }
                && outgoing.Options is { Position: 42, Zoom: 150 }, "Loading settings lost or mixed the in/out values");
        });
        Test("Move keeps its final destination frame until the mixer releases the overlay", () =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "CultoMoveCompletion-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Cue Sample(string name, byte red, byte blue)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null,
                    new byte[] { blue, 0, red, 255 }, 4)));
                var path = Path.Combine(directory, name + ".png");
                using (var stream = File.Create(path)) encoder.Save(stream);
                return new Cue { Kind = CueKind.Image, FilePath = path };
            }
            using var outgoing = new ProjectionSurface(preview: true) { Volume = 0 };
            using var incoming = new ProjectionSurface(preview: true) { Volume = 0 };
            var from = Sample("red", 255, 0); var to = Sample("blue", 0, 255);
            outgoing.ShowCue(from); incoming.ShowCue(to);
            foreach (var surface in new[] { outgoing, incoming })
            { surface.Measure(new Size(320, 180)); surface.Arrange(new Rect(0, 0, 320, 180)); surface.UpdateLayout(); }
            var assembly = typeof(ProjectionSurface).Assembly;
            var clientType = assembly.GetType("Culto.Desktop.Projection.ObsLiveMoveClient")!;
            using var client = (IDisposable)Activator.CreateInstance(clientType)!;
            var type = assembly.GetType("Culto.Desktop.Projection.LiveMoveTransition")!;
            var errors = new List<string>();
            using var transition = (IDisposable)Activator.CreateInstance(type, client, outgoing, incoming, from, to,
                new TransitionOptions { Kind = "Move", DurationMilliseconds = 350 }, 320, 180, (Action<string>)errors.Add)!;
            bool Flag(string name) => (bool)type.GetProperty(name)!.GetValue(transition)!;
            var overlay = (Image)type.GetProperty("Overlay")!.GetValue(transition)!;
            Until(() => Flag("Started") || errors.Count > 0, "Move never started");
            Check(errors.Count == 0, string.Join("; ", errors));
            // Model a busy console while the worker sends its last frames and Complete.
            Thread.Sleep(650);
            Until(() => Flag("Complete") || errors.Count > 0, "Move never completed");
            Check(errors.Count == 0, string.Join("; ", errors));
            Check(overlay.Visibility == Visibility.Visible, "Move hid the final animation before the mixer could hand off to the destination");
            var bitmap = (BitmapSource)overlay.Source;
            var pixel = new byte[4]; bitmap.CopyPixels(new Int32Rect(160, 90, 1, 1), pixel, 4, 0);
            Check(pixel[0] > 240 && pixel[2] < 15, "Move completed before presenting the final blue destination frame");
            File.Delete(from.FilePath!); File.Delete(to.FilePath!); Directory.Delete(directory);
        });
        Check(HwndSource.CurrentSources.Cast<PresentationSource>().Count() == initialWindows, "Headless Move tests opened a native window");
        Console.WriteLine($"Headless Move completion: {failures} failure(s)");
        return failures == 0 ? 0 : 1;
    }
}
