using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunTransitionRoutingTests(MainWindow window)
    {
        var workspace = Field<WorkspaceData>(window, "_workspace");
        var plan = Field<ObservableCollection<Cue>>(window, "_plan");
        T Control<T>(DependencyObject root, string name) where T : FrameworkElement =>
            Descendants(root).OfType<T>().Single(c => c.Name == name);
        void Press(DependencyObject root, string name) =>
            Control<Button>(root, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        var captureDir = Path.Combine(Environment.CurrentDirectory, ".tools", "transition-routing");
        Directory.CreateDirectory(captureDir);

        Test("Mapa por escena saves category rules, Bible entry vs verse, and persists across reload", () =>
        {
            var videoPreset = new TransitionPreset
            {
                Name = "Video suave",
                Options = new TransitionOptions
                {
                    Kind = "LightLeak",
                    DurationMilliseconds = 650,
                    AudioFadeOutMilliseconds = 600,
                    AudioFadeInMilliseconds = 300
                }
            };
            var biblePreset = new TransitionPreset
            {
                Name = "Entrada celestial",
                Options = new TransitionOptions
                {
                    Kind = "Blur",
                    DurationMilliseconds = 550,
                    AudioFadeOutMilliseconds = 200,
                    AudioFadeInMilliseconds = 200
                }
            };
            workspace.TransitionPresets.Add(videoPreset);
            workspace.TransitionPresets.Add(biblePreset);
            workspace.Transitions = new TransitionOptions { Kind = "Dissolve", DurationMilliseconds = 300 };

            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<TransitionDialog>().Single();
                try
                {
                    // Started directly on Mapa por escena via OpenTransitionMapClick!
                    var videoCombo = Control<ComboBox>(dialog, "RouteVideo");
                    var bibleEntryCombo = Control<ComboBox>(dialog, "RouteBibleEntry");
                    var bibleVerseCombo = Control<ComboBox>(dialog, "RouteBibleVerse");
                    var blackoutCombo = Control<ComboBox>(dialog, "RouteBlackout");

                    Check(videoCombo.IsVisible, "Mapa por escena view did not open visible");
                    videoCombo.SelectedValue = TransitionBinding.ForPreset(videoPreset.Id);
                    bibleEntryCombo.SelectedValue = TransitionBinding.ForPreset(biblePreset.Id);
                    bibleVerseCombo.SelectedValue = "TextLines";
                    blackoutCombo.SelectedValue = TransitionBinding.ForKind("Cut");

                    dialog.UpdateLayout();
                    PumpFor(120);
                    CaptureDesignWindow(dialog, Path.Combine(captureDir, "mapa-por-escena.png"));

                    // Verify inline clear button removes a routing rule and re-selecting restores it
                    var clearVideoBtn = Control<Button>(dialog, "ClearRouteVideo");
                    Check(clearVideoBtn.IsEnabled, "ClearRouteVideo should be enabled when Video rule is set");
                    clearVideoBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    Check(string.IsNullOrEmpty(videoCombo.SelectedValue as string) && !clearVideoBtn.IsEnabled,
                        "ClearRouteVideo did not clear the video routing rule");
                    videoCombo.SelectedValue = TransitionBinding.ForPreset(videoPreset.Id);
                    dialog.UpdateLayout();

                    Press(dialog, "SaveTransitions");
                }
                catch { dialog.DialogResult = false; throw; }
            }));
            Call(window, "OpenTransitionMapClick", window, new RoutedEventArgs());

            var saved = new WorkspaceStore().Load();
            Check(saved.TransitionRouting.Enabled, "Routing enabled flag lost");
            Check(saved.TransitionRouting.Video == TransitionBinding.ForPreset(videoPreset.Id), "Video rule not persisted");
            Check(saved.TransitionRouting.BibleEntry == TransitionBinding.ForPreset(biblePreset.Id), "BibleEntry rule not persisted");
            Check(saved.TransitionRouting.Blackout == TransitionBinding.ForKind("Cut"), "Blackout rule not persisted");
            Check(saved.BibleStyle.Transition == "TextLines", "Bible verse transition not synced to BibleStyle");

            // Verify hyphenated scene tile IDs (e.g. logos-variados with a custom preset) open TransitionDialog cleanly without WPF Name errors
            var variedIdx = workspace.SceneTiles.FindIndex(s => s.Id == "logos-variados");
            Check(variedIdx >= 0, "Missing logos-variados tile in workspace");
            var prevTile = workspace.SceneTiles[variedIdx];
            workspace.SceneTiles[variedIdx] = prevTile with { TransitionPresetId = videoPreset.Id };
            try
            {
                var verifiedSanitized = false;
                Exception? dlgError = null;
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    var dialog = Application.Current.Windows.OfType<TransitionDialog>().Single();
                    try
                    {
                        var more = Control<Expander>(dialog, "MoreRoutingCategories");
                        more.IsExpanded = true;
                        dialog.UpdateLayout();
                        var combo = Control<ComboBox>(dialog, "RouteSceneTile_logos_variados");
                        verifiedSanitized = combo is not null;
                    }
                    catch (Exception ex) { dlgError = ex; }
                    finally { if (dialog.IsVisible) dialog.DialogResult = false; }
                }));
                Call(window, "OpenTransitionMapClick", window, new RoutedEventArgs());
                if (dlgError is not null) throw dlgError;
                Check(verifiedSanitized, "Sanitized RouteSceneTile_logos_variados combo was not created");
            }
            finally
            {
                workspace.SceneTiles[variedIdx] = prevTile;
            }
        });

        Test("Category rules, Order overrides, and Bible entry vs verse-to-verse execute cleanly on output", () =>
        {
            var videoPreset = workspace.TransitionPresets.Single(p => p.Name == "Video suave");
            var biblePreset = workspace.TransitionPresets.Single(p => p.Name == "Entrada celestial");

            // Order item with its own explicit override
            var customOrderItem = new Cue
            {
                Kind = CueKind.Text,
                Title = "Anuncio especial",
                Body = "Anuncio con transición propia"
            };
            plan.Add(customOrderItem);
            Call(window, "SetOrderCueTransitionOverride", customOrderItem, TransitionBinding.ForKind("Slide"));

            var planList = (ListBox)window.FindName("PlanList");
            planList.SelectedItem = customOrderItem;
            Call(window, "PrepareCue", customOrderItem, null);
            Call(window, "ShowOrderActions", customOrderItem);
            window.UpdateLayout();
            PumpFor(120);

            var nextSummary = (TextBlock)window.FindName("NextTransitionSummary");
            var nextSource = (TextBlock)window.FindName("NextTransitionSource");
            Check(nextSummary.Text.Contains("Deslizar"), "Next transition readout did not reflect Order override: " + nextSummary.Text);
            Check(nextSource.Text == "Orden", "Next transition source did not indicate Orden: " + nextSource.Text);
            CaptureDesignWindow(window, Path.Combine(captureDir, "main-console-routing.png"));

            // Project Order item with Slide override
            Call(window, "ProjectPrepared");
            var output = Field<ProjectionSurface>(window, "_output");
            Check(output.Transitions.Kind == "Slide", "Order cue override did not apply Slide");
            Until(() => !output.IsTransitioning, "Order override Slide did not finish");

            // Enter Bible from Text -> must use BibleEntry (Blur 550ms) and separate entry flag!
            var verse1 = new Cue { Kind = CueKind.Bible, Title = "Juan 3:16", Reference = "Juan 3:16", Body = "Porque de tal manera amó Dios al mundo." };
            var verse2 = new Cue { Kind = CueKind.Bible, Title = "Juan 3:17", Reference = "Juan 3:17", Body = "Porque no envió Dios a su Hijo al mundo para condenar al mundo." };
            Call(window, "PrepareCue", verse1, new[] { verse1, verse2 });
            Check(nextSummary.Text.Contains("Entrada celestial"), "Next readout missed BibleEntry preset: " + nextSummary.Text);
            Call(window, "ProjectPrepared");
            Check(output.Transitions.Kind == "Blur" && output.PresentedTransitions.Kind == "Blur",
                $"Entering Bible should run BibleEntry Blur, got {output.PresentedTransitions.Kind}");
            Until(() => !output.IsTransitioning, "Bible entry Blur did not finish");

            // Move to verse 2 while ALREADY on Bible -> must use Bible verse transition (TextLines -> Cut on background + text animation)!
            Call(window, "PrepareCue", verse2, new[] { verse1, verse2 });
            Check(nextSource.Text.Contains("versículos"), "Next readout while on Bible should show Entre versículos: " + nextSource.Text);
            Call(window, "ProjectPrepared");
            Check(output.PresentedTransitions.Kind == "Cut",
                $"Verse-to-verse should keep backdrop Cut for TextLines, got {output.PresentedTransitions.Kind}");
            Until(() => !output.IsTransitioning, "Bible verse TextLines did not finish");

            // Blackout uses configured Cut rule!
            Call(window, "ShowBlackBackdrop");
            Check(output.Transitions.Kind == "Cut" && output.DisplayedBlackout, "Blackout rule Cut did not apply");

            // Disable routing -> falls back to global Dissolve and hides extra central hint!
            Call(window, "SetTransitionRoutingEnabled", false);
            Check(!workspace.TransitionRouting.Enabled, "SetTransitionRoutingEnabled did not disable routing");
            Call(window, "PrepareCue", customOrderItem, null);
            var nextButton = (Button)window.FindName("NextTransitionButton");
            Check(nextButton.Visibility == Visibility.Collapsed, "Global mode should keep central transition column uncluttered");
            Call(window, "ProjectPrepared");
            Check(output.Transitions.Kind == "Dissolve", "Global mode did not override Order Slide back to Dissolve");
            Until(() => !output.IsTransitioning, "Global Dissolve did not finish");

            Call(window, "CloseOutput");
        });
    }
}
