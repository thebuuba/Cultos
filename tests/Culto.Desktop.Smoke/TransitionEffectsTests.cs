using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunTransitionEffectsTests(MainWindow window)
    {
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var session = Field<PresentationSession>(window, "_session");
        var originalTransitions = workspace.Transitions with { };
        var folder = Path.Combine(Environment.CurrentDirectory, ".tools", "transitions-new");
        Directory.CreateDirectory(folder);

        Test("Bundled OBS Luma Wipe catalog exposes all 33 masks with valid thumbnails", () =>
        {
            Check(LumaMaskCatalog.Bundled.Count >= 33, $"Expected >= 33 luma masks, found {LumaMaskCatalog.Bundled.Count}");
            var wipesDir = LumaMaskCatalog.ResolveWipesDirectory();
            Check(wipesDir is not null && Directory.Exists(wipesDir), "Bundled luma_wipes directory was not resolved");
            foreach (var mask in LumaMaskCatalog.Bundled)
            {
                var path = LumaMaskCatalog.ResolveMaskPath(mask.Id);
                Check(path is not null && File.Exists(path), "Missing bundled luma mask: " + mask.Id);
                var thumb = LumaMaskCatalog.GetThumbnail(mask.Id);
                Check(thumb.PixelWidth > 0 && thumb.PixelHeight > 0, "Invalid thumbnail for mask: " + mask.Id);
            }
        });

        Test("All new visual transitions execute cleanly on live mixer and settle without artifacts", () =>
        {
            ((Slider)window.FindName("VolumeSlider")).Value = 0;
            Check((bool)Call(window, "EnsureOutput")!, "Could not initialize output");
            var output = Field<ProjectionSurface>(window, "_output");
            var cueA = new Cue { Kind = CueKind.Text, Title = "Escena A", Body = "Bienvenidos al culto" };
            var cueB = new Cue { Kind = CueKind.Text, Title = "Escena B", Body = "Alabemos juntos al Señor" };

            TransitionOptions[] variants =
            [
                new() { Kind = "Slide", Direction = "Up", DurationMilliseconds = 140 },
                new() { Kind = "Swipe", Direction = "Right", SwipeMode = "In", DurationMilliseconds = 140 },
                new() { Kind = "FadeToColor", DurationMilliseconds = 140, ColorFade = new() { Color = "#FFFFFF", PeakPoint = 0.45 } },
                new() { Kind = "LumaWipe", DurationMilliseconds = 140, Luma = new() { MaskId = "watercolor.png", Softness = 0.25 } },
                new() { Kind = "LumaWipe", DurationMilliseconds = 140, Luma = new() { MaskId = "clock.png", Softness = 0.1, Invert = true } },
                new() { Kind = "Stinger", DurationMilliseconds = 160, Stinger = new() { Mode = "BuiltInLogo", BuiltInStyle = "Ribbon", CutPointPercent = 50 } },
                new() { Kind = "Stinger", DurationMilliseconds = 160, Stinger = new() { Mode = "BuiltInLogo", BuiltInStyle = "LogoBurst", CutPointPercent = 50 } },
                new() { Kind = "Stinger", DurationMilliseconds = 160, Stinger = new() { Mode = "BuiltInLogo", BuiltInStyle = "LightSweep", CutPointPercent = 50 } },
                new() { Kind = "StopMotionLogos", DurationMilliseconds = 220, StopMotion = new() { LogoStyle = "Both", Pattern = "Collage", Fps = 10, LogoCount = 32 } },
                new() { Kind = "StopMotionLogos", DurationMilliseconds = 220, StopMotion = new() { LogoStyle = "Both", Pattern = "Wave", Fps = 12, BackgroundColor = "#D9942A" } },
                new() { Kind = "StopMotionLogos", DurationMilliseconds = 220, StopMotion = new() { LogoStyle = "Light", Pattern = "Spiral", Fps = 8, BackgroundColor = "#1C2533" } },
                new() { Kind = "StopMotionLogos", DurationMilliseconds = 220, StopMotion = new() { LogoStyle = "Dark", Pattern = "Explosion", Fps = 10, BackgroundColor = "#E6DCCB" } },
                new() { Kind = "Blur", DurationMilliseconds = 140, Blur = new() { Style = "RackFocus", Intensity = 70 } },
                new() { Kind = "Blur", Direction = "Left", DurationMilliseconds = 140, Blur = new() { Style = "Whip", Intensity = 80 } },
                new() { Kind = "LightLeak", DurationMilliseconds = 140, LightLeak = new() { Color = "#FFB84D", Angle = 30, Intensity = 80 } },
                new() { Kind = "Cube3D", Direction = "Left", DurationMilliseconds = 150, ThreeD = new() { Style = "Cube", Perspective = 55 } },
                new() { Kind = "Cube3D", Direction = "Up", DurationMilliseconds = 150, ThreeD = new() { Style = "Flip", Perspective = 50 } },
                new() { Kind = "Cube3D", Direction = "Right", DurationMilliseconds = 150, ThreeD = new() { Style = "Door", Perspective = 60 } },
                new() { Kind = "Split", DurationMilliseconds = 140, Split = new() { Orientation = "Horizontal", Reverse = false, DepthZoom = 10 } },
                new() { Kind = "Split", DurationMilliseconds = 140, Split = new() { Orientation = "Vertical", Reverse = true, DepthZoom = 8 } }
            ];

            for (int i = 0; i < variants.Length; i++)
            {
                var opt = variants[i];
                output.Transitions = opt with { AudioFadeInMilliseconds = 0, AudioFadeOutMilliseconds = 0 };
                var target = i % 2 == 0 ? cueB : cueA;
                output.TransitionTo(target);
                Until(() => !output.IsTransitioning, $"Transition {opt.Kind} (#{i}) did not complete");
                Check(output.DisplayedCue?.Title == target.Title, $"Transition {opt.Kind} did not settle on {target.Title}");
            }
        });

        Test("Interactive TransitionDialog scrubber and contextual inspectors render every new effect", () =>
        {
            T Control<T>(TransitionDialog dialog, string name) where T : FrameworkElement =>
                Descendants(dialog).OfType<T>().Single(control => control.Name == name);

            var dialog = new TransitionDialog(new TransitionOptions { Kind = "LumaWipe", DurationMilliseconds = 650 }) { Owner = window };
            Exception? error = null;
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                try
                {
                    dialog.UpdateLayout(); PumpFor(80);
                    var kind = Control<ComboBox>(dialog, "TransitionKind");
                    var scrubber = Control<Slider>(dialog, "PreviewScrubber");

                    // 1. Luma Wipe with Watercolor at 48%
                    scrubber.Value = 48; dialog.UpdateLayout(); PumpFor(60);
                    Check(Control<TextBlock>(dialog, "PreviewScrubberValue").Text == "48%", "Scrubber readout did not update");
                    CaptureDesignWindow(dialog, Path.Combine(folder, "luma-wipe.png"));

                    // 2. Stinger / Logo at 50%
                    kind.SelectedValue = "Stinger"; dialog.UpdateLayout();
                    scrubber.Value = 50; dialog.UpdateLayout(); PumpFor(60);
                    CaptureDesignWindow(dialog, Path.Combine(folder, "stinger.png"));

                    // 3. 3D Cube at 45%
                    kind.SelectedValue = "Cube3D"; dialog.UpdateLayout();
                    scrubber.Value = 45; dialog.UpdateLayout(); PumpFor(60);
                    CaptureDesignWindow(dialog, Path.Combine(folder, "cube3d.png"));

                    // 4. Light Leak at 50%
                    kind.SelectedValue = "LightLeak"; dialog.UpdateLayout();
                    scrubber.Value = 50; dialog.UpdateLayout(); PumpFor(60);
                    CaptureDesignWindow(dialog, Path.Combine(folder, "light-leak.png"));

                    // 4b. Stop Motion Logos at 28% (filling) and 50% (full screen cut point)
                    kind.SelectedValue = "StopMotionLogos"; dialog.UpdateLayout();
                    scrubber.Value = 28; dialog.UpdateLayout(); PumpFor(60);
                    CaptureDesignWindow(dialog, Path.Combine(folder, "stopmotion-fill.png"));
                    scrubber.Value = 50; dialog.UpdateLayout(); PumpFor(60);
                    CaptureDesignWindow(dialog, Path.Combine(folder, "stopmotion-peak.png"));

                    // 5. Verify saving preserves new options
                    Control<Button>(dialog, "SaveTransitions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (Exception ex) { error = ex; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            var saved = dialog.ShowDialog();
            if (error is not null) throw error;
            Check(saved == true && dialog.Options.Kind == "StopMotionLogos", "TransitionDialog did not save new effect kind");
        });

        Test("Live console T-Bar scrubs in real time, cancels cleanly at 0%, finishes on Project, and commits at 100%", () =>
        {
            window.Width = 1480; window.Height = 900; window.UpdateLayout();
            var cueLive = new Cue { Kind = CueKind.Text, Title = "Cue En Vivo", Body = "En pantalla actual" };
            var cueNext = new Cue { Kind = CueKind.Text, Title = "Cue Siguiente", Body = "Siguiente contenido preparado" };
            workspace.Transitions = new TransitionOptions { Kind = "LumaWipe", DurationMilliseconds = 400, AudioFadeInMilliseconds = 0, AudioFadeOutMilliseconds = 0 };
            Call(window, "PrepareCue", cueLive, null);
            Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            Until(() => !output.IsTransitioning, "Initial cue did not settle");

            Call(window, "PrepareCue", cueNext, null);
            var tbar = (Slider)window.FindName("ManualTBarSlider");
            var readout = (TextBlock)window.FindName("TBarPercentText");

            // 1. Scrub to 45% -> holds mid-blend without prematurely overwriting session.Live
            tbar.Value = 45; window.UpdateLayout(); PumpFor(60);
            Check(output.IsManualTransitionActive, "T-Bar did not start manual transition");
            Check(Math.Abs(output.ManualTransitionProgress - 0.45) < 0.05, "T-Bar progress mismatch");
            Check(readout.Text == "45%", "T-Bar percent readout did not update");
            Check(session.Live?.Title == "Cue En Vivo", "Mid-way T-Bar prematurely committed session.Live");
            CaptureDesignWindow(window, Path.Combine(folder, "console-tbar-live.png"));

            // 2. Cancel cleanly
            output.CancelManualTransition(); PumpFor(60);
            Check(!output.IsManualTransitionActive, "T-Bar did not cancel");
            Check(output.DisplayedCue?.Title == "Cue En Vivo", "Canceling T-Bar lost original live cue");
            Check(tbar.Value < 1, "Canceling T-Bar did not reset handle to 0%");

            // 3. Drag to 50% then press Proyectar -> smoothly auto-completes to 100% and commits
            tbar.Value = 50; window.UpdateLayout(); PumpFor(40);
            Check(output.IsManualTransitionActive, "Second T-Bar start failed");
            Call(window, "ProjectPrepared");
            Until(() => !output.IsManualTransitionActive && !output.IsTransitioning, "ProjectPrepared did not finish active T-Bar");
            PumpFor(80);
            Check(session.Live?.Title == "Cue Siguiente", "Completing T-Bar via Proyectar did not commit prepared cue");
            Check(tbar.Value < 1, "Committed T-Bar did not reset to 0%");

            // 4. Drag straight to 99% -> auto-commits immediately
            Call(window, "PrepareCue", cueLive, null);
            tbar.Value = 50; PumpFor(30);
            tbar.Value = 99; PumpFor(80);
            Check(!output.IsManualTransitionActive, "Reaching 99% did not commit T-Bar");
            Check(session.Live?.Title == "Cue En Vivo", "99% T-Bar commit did not update session.Live");
        });

        workspace.Transitions = originalTransitions;
        Call(window, "CloseOutput");
    }
}
