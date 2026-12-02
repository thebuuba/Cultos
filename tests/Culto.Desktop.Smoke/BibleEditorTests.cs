using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Dialogs;
using Culto.Desktop.Projection;

internal static partial class Program
{
    private static void RunBibleEditorTests(MainWindow window)
    {
        var example = new Cue { Kind = CueKind.Bible, Title = "Ejemplo", Body = "El Señor es mi pastor; nada me faltará.", Reference = "Salmos 23:1", Version = "Ejemplo de prueba" };
        T Control<T>(BibleStyleDialog dialog, string name) where T : FrameworkElement
        {
            if (name is "BibleTransitionSearch" or "BibleTransitionFamily" or "BibleTransitionFavoritesOnly" or "BibleTransitionMatches")
            {
                Descendants(dialog).OfType<ListBox>().Single(control => control.Name == "BibleStyleSections").SelectedIndex = 3;
                dialog.UpdateLayout();
                Descendants(dialog).OfType<Expander>().Single(control => control.Name == "BibleTransitionFilters").IsExpanded = true;
                dialog.UpdateLayout();
            }
            return Descendants(dialog).OfType<T>().Single(control => control.Name == name);
        }
        void Click(BibleStyleDialog dialog, string name) => Control<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        bool? Exercise(BibleStyleDialog dialog, Action<BibleStyleDialog> action)
        {
            Exception? error = null;
            dialog.Owner = window;
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                try { dialog.UpdateLayout(); action(dialog); }
                catch (Exception ex) { error = ex; dialog.Close(); }
            }));
            var result = dialog.ShowDialog();
            if (error is not null) throw error;
            return result;
        }

        Test("Bible editor saves independent text and reference transitions and can link them again", () =>
        {
            var preset = BibleTextTransitionCatalog.All.First(item => item.Id.StartsWith("TextPreset:") && item.Motion == BibleTextMotion.Rotate);
            var dialog = new BibleStyleDialog(new BibleVisualStyle(), example);
            Check(Exercise(dialog, editor =>
            {
                var text = Control<ComboBox>(editor, "BibleTransition");
                var reference = Control<ComboBox>(editor, "BibleReferenceTransition");
                Check(reference.SelectedValue as string == "Same", "Reference should initially follow text");
                text.SelectedValue = "Cut";
                reference.SelectedValue = preset.Id;
                Check(editor.EditedStyle.Transition == "Cut" && editor.EditedStyle.ReferenceTransition == preset.Id,
                    "Independent reference choice changed the passage effect");
                Check(Control<Slider>(editor, "BibleTransitionDuration").IsEnabled, "Animated reference needs duration even with a cut passage");
                Click(editor, "TestBibleTransitionButton");
                var preview = Field<ProjectionSurface>(editor, "_preview");
                Check(preview.IsTransitioning && Field<TextBlock>(preview, "_body").Opacity == 1,
                    "Preview did not animate only the reference");
                Until(() => !preview.IsTransitioning, "Separate reference preview did not finish");
                Control<TextBox>(editor, "BibleTransitionSearch").Text = "no matching transition";
                Check(editor.EditedStyle.ReferenceTransition == preset.Id
                    && Control<TextBlock>(editor, "BibleReferenceTransitionSelected").Text.Contains(preset.Name),
                    "Filtering lost the independent selection");
                Click(editor, "SaveBibleStyleButton");
            }) == true, "Independent effects were not saved");
            var reopened = new BibleStyleDialog(dialog.EditedStyle, example);
            Exercise(reopened, editor =>
            {
                var reference = Control<ComboBox>(editor, "BibleReferenceTransition");
                Check(reference.SelectedValue as string == preset.Id, "Reopening lost the reference effect");
                reference.SelectedValue = "Same";
                Control<ComboBox>(editor, "BibleTransition").SelectedValue = "TextRise";
                Check(editor.EditedStyle.ReferenceTransition is null, "Reference cannot follow text again");
                Click(editor, "TestBibleTransitionButton");
                var preview = Field<ProjectionSurface>(editor, "_preview");
                Check(Field<TextBlock>(preview, "_body").RenderTransform is System.Windows.Media.TranslateTransform
                    && Field<TextBlock>(preview, "_reference").RenderTransform is System.Windows.Media.TranslateTransform,
                    "Linked reference does not use the passage effect");
                Click(editor, "CancelBibleStyleButton");
            });
        });

        Test("Bible editor previews real controls and cancellation preserves source and live output", () =>
        {
            var original = new BibleVisualStyle();
            var unchanged = original with { };
            var session = Field<PresentationSession>(window, "_session");
            var live = session.Live; var prepared = session.Prepared;
            var mainPreviewStyle = Field<ProjectionSurface>(window, "_preview").BibleStyle;
            var dialog = new BibleStyleDialog(original, example);
            var result = Exercise(dialog, editor =>
            {
                Control<ComboBox>(editor, "BibleFontFamily").SelectedItem = "Arial";
                Control<Slider>(editor, "BibleFontSize").Value = 92;
                Control<TextBox>(editor, "BibleTextColor").Text = "#aabbcc";
                Control<CheckBox>(editor, "BibleBold").IsChecked = true;
                Control<ComboBox>(editor, "BibleTextEffect").SelectedValue = "Shadow";
                var preview = Field<ProjectionSurface>(editor, "_preview");
                Check(preview.BibleStyle.FontFamily == "Arial" && preview.BibleStyle.FontSize == 92, "Font controls did not update preview");
                Check(preview.BibleStyle.TextColor == "#AABBCC" && preview.BibleStyle.Bold && preview.BibleStyle.TextEffect == "Shadow", "Text controls did not update preview");
                Click(editor, "TestBibleTransitionButton");
                Check(preview.IsTransitioning, "Dissolve preview did not start");
                Until(() => !preview.IsTransitioning, "Editor preview transition did not complete");
                Check(!preview.IsTransitioning, "Dissolve preview did not finish");
                Check(ReferenceEquals(session.Live, live) && ReferenceEquals(session.Prepared, prepared), "Editor changed presentation session");
                Check(Field<ProjectionSurface>(window, "_preview").BibleStyle == mainPreviewStyle, "Editor changed main preview");
                Check(preview.GetType().GetField("_vlc", Private)!.GetValue(preview) is null, "Bible editor initialized VLC");
                Click(editor, "CancelBibleStyleButton");
            });
            Check(result == false && original == unchanged, "Cancel changed the supplied style");
            Check(Field<bool>(Field<ProjectionSurface>(dialog, "_preview"), "_disposed"), "Closing editor did not dispose preview");
        });

        Test("Bible reference color and version visibility are independent of passage typography", () =>
        {
            var dialog = new BibleStyleDialog(new BibleVisualStyle(), example);
            var result = Exercise(dialog, editor =>
            {
                Control<ComboBox>(editor, "BibleFontFamily").SelectedItem = "Arial";
                Control<TextBox>(editor, "BibleTextColor").Text = "#AABBCC";
                Control<ComboBox>(editor, "BibleReferenceFontFamily").SelectedItem = "Georgia";
                Control<CheckBox>(editor, "BibleReferenceSameColor").IsChecked = false;
                Control<TextBox>(editor, "BibleReferenceColor").Text = "#NOPE";
                Click(editor, "SaveBibleStyleButton");
                Check(editor.IsVisible && Control<ListBox>(editor, "BibleStyleSections").SelectedIndex == 1,
                    "Invalid reference color did not reveal its validation field");
                Control<TextBox>(editor, "BibleReferenceColor").Text = "#FFE08A";
                var preview = Field<ProjectionSurface>(editor, "_preview");
                var body = Field<TextBlock>(preview, "_body");
                var reference = Field<TextBlock>(preview, "_reference");
                Check(body.FontFamily.Source == "Arial" && reference.FontFamily.Source == "Georgia",
                    "Passage and reference fonts are not independent");
                Check(((System.Windows.Media.SolidColorBrush)body.Foreground).Color == System.Windows.Media.Color.FromRgb(170, 187, 204)
                    && ((System.Windows.Media.SolidColorBrush)reference.Foreground).Color == System.Windows.Media.Color.FromRgb(255, 224, 138),
                    "Reference color changed the passage color");
                var version = Control<CheckBox>(editor, "BibleShowVersion");
                version.IsChecked = false;
                Check(Field<TextBlock>(preview, "_version").Visibility == Visibility.Collapsed,
                    "Hidden Bible version remains visible in the preview");
                Control<ComboBox>(editor, "BibleTransition").SelectedValue = "TextRise";
                Click(editor, "TestBibleTransitionButton");
                Until(() => !preview.IsTransitioning, "Independent reference transition did not finish");
                Check(Field<TextBlock>(preview, "_version").Visibility == Visibility.Collapsed
                    && example.Version == "Ejemplo de prueba", "Transition revealed the version or changed its source");
                version.IsChecked = true;
                Check(Field<TextBlock>(preview, "_version").Visibility == Visibility.Visible, "Version cannot be shown again");
                version.IsChecked = false;
                Click(editor, "SaveBibleStyleButton");
            });
            Check(result == true, "Reference style changes were not saved");
            var reloaded = new BibleStyleDialog(dialog.EditedStyle, example);
            Exercise(reloaded, editor =>
            {
                Check(Control<TextBox>(editor, "BibleReferenceColor").Text == "#FFE08A"
                    && Control<CheckBox>(editor, "BibleShowVersion").IsChecked == false, "Reopening lost reference settings");
                Control<CheckBox>(editor, "BibleReferenceSameColor").IsChecked = true;
                Control<TextBox>(editor, "BibleTextColor").Text = "#FFFFFF";
                Check(((System.Windows.Media.SolidColorBrush)Field<TextBlock>(Field<ProjectionSurface>(editor, "_preview"), "_reference").Foreground).Color
                    == System.Windows.Media.Colors.White, "Reference cannot follow the passage color again");
                Click(editor, "CancelBibleStyleButton");
            });
        });

        Test("Bible editor saves normalized choices without mutating source", () =>
        {
            var original = new BibleVisualStyle();
            var dialog = new BibleStyleDialog(original, example);
            var result = Exercise(dialog, editor =>
            {
                Control<ComboBox>(editor, "BibleReferenceFontFamily").SelectedItem = "Georgia";
                Check(Field<TextBlock>(Field<ProjectionSurface>(editor, "_preview"), "_reference").FontFamily.Source == "Georgia",
                    "Reference font did not update independently in the preview");
                Check(Field<TextBlock>(Field<ProjectionSurface>(editor, "_preview"), "_body").FontFamily.Source == original.FontFamily,
                    "Reference font changed the passage font");
                Control<TextBox>(editor, "BibleBackgroundColor").Text = "#abcdef";
                Control<ComboBox>(editor, "BibleAlignment").SelectedValue = "Right";
                Control<ComboBox>(editor, "BibleTransition").SelectedValue = "Cut";
                Check(!Control<Slider>(editor, "BibleTransitionDuration").IsEnabled, "Cut retained an active duration slider");
                Click(editor, "SaveBibleStyleButton");
            });
            Check(result == true && dialog.EditedStyle.BackgroundColor == "#ABCDEF" && dialog.EditedStyle.Alignment == "Right" && dialog.EditedStyle.Transition == "Cut", "Save lost edited choices");
            Check(original.BackgroundColor == "#101722" && original.Alignment == "Center", "Editor mutated caller style before adoption");
        });

        Test("Bible editor groups controls beside a persistent preview and adapts to a small window", () =>
        {
            var dialog = new BibleStyleDialog(new BibleVisualStyle(), example);
            Exercise(dialog, editor =>
            {
                var sections = Control<ListBox>(editor, "BibleStyleSections");
                Check(sections.Items.Count == 4, "Editor needs Text, Reference, Background and Transition sections");
                foreach (var size in new[] { new Size(1180, 780), new Size(940, 640) })
                {
                    editor.Width = size.Width; editor.Height = size.Height;
                    foreach (var section in sections.Items.Cast<ListBoxItem>())
                    {
                        sections.SelectedItem = section;
                        if (section.Tag as string == "transicion")
                            Control<ComboBox>(editor, "BibleTransition").SelectedValue = BibleTextTransitionCatalog.All.First(preset =>
                                preset.Motion == BibleTextMotion.Rotate && preset.Scope == BibleTextScope.Words && preset.Variant == 4).Id;
                        editor.UpdateLayout(); PumpFor(40);
                        Check(Field<ProjectionSurface>(editor, "_preview").IsVisible, "Changing sections hid the preview");
                        var save = Control<Button>(editor, "SaveBibleStyleButton");
                        Check(save.IsVisible && save.TranslatePoint(new Point(), editor).Y + save.ActualHeight <= editor.ActualHeight,
                            "Small editor hid Save below the window");
                        if (section.Tag as string == "transicion")
                        {
                            var picker = Control<ComboBox>(editor, "BibleTransition");
                            var selected = Control<TextBlock>(editor, "BibleTransitionSelected");
                            Check(BibleTextTransitionCatalog.TryGet(picker.SelectedValue as string, out var preset) &&
                                selected.Text.Contains(preset.Name) && picker.ToolTip as string == preset.Name,
                                "Long preset lost its full selected name or tooltip");
                            Check(selected.TextWrapping == TextWrapping.Wrap && selected.ActualWidth <= ((FrameworkElement)selected.Parent).ActualWidth,
                                "Long selected name does not wrap within the compact editor");
                            var duration = Control<Slider>(editor, "BibleTransitionDuration");
                            var scroll = Descendants(editor).OfType<ScrollViewer>().Single(view => Descendants(view).Contains(duration));
                            Check(duration.IsEnabled && duration.TranslatePoint(new Point(), scroll).Y + duration.ActualHeight <= scroll.ViewportHeight + 1,
                                "Long preset hid the duration below the small editor viewport");
                        }
                        CaptureDesignWindow(editor, System.IO.Path.Combine(Environment.CurrentDirectory, ".tools", "bible-editor-" + section.Tag + "-" + (int)size.Width + ".png"));
                    }
                }
                Click(editor, "CancelBibleStyleButton");
            });
        });

        Test("Bible editor offers and previews all three text transitions with adjustable duration", () =>
        {
            var dialog = new BibleStyleDialog(new BibleVisualStyle(), example);
            Exercise(dialog, editor =>
            {
                Control<ListBox>(editor, "BibleStyleSections").SelectedIndex = 3;
                var picker = Control<ComboBox>(editor, "BibleTransition");
                foreach (var kind in new[] { "TextRise", "TextLines", "TextFocus" })
                {
                    picker.SelectedValue = kind;
                    Check(picker.SelectedValue as string == kind, "Missing text transition: " + kind);
                    var duration = Control<Slider>(editor, "BibleTransitionDuration");
                    Check(duration.IsEnabled, "Text transition duration is disabled");
                    duration.Value = 300;
                    Check(editor.EditedStyle.Transition == kind && editor.EditedStyle.TransitionMilliseconds == 300,
                        "Editor lost text transition settings");
                    Click(editor, "TestBibleTransitionButton");
                    var preview = Field<ProjectionSurface>(editor, "_preview");
                    Check(preview.IsTransitioning, "Text transition did not start in the editor: " + kind);
                    Until(() => !preview.IsTransitioning, "Text transition preview did not complete: " + kind);
                }
                Click(editor, "SaveBibleStyleButton");
            });
            Check(dialog.EditedStyle.Transition == "TextFocus", "Save lost the selected text transition");
        });

        Test("Bible transition catalog searches without accents and preserves the selected effect through filters", () =>
        {
            var selected = BibleTextTransitionCatalog.All.First(preset => preset.Motion == BibleTextMotion.Slide && preset.Id.StartsWith("TextPreset:"));
            var dialog = new BibleStyleDialog(new BibleVisualStyle { Transition = selected.Id }, example);
            Exercise(dialog, editor =>
            {
                Control<ListBox>(editor, "BibleStyleSections").SelectedIndex = 3;
                var picker = Control<ComboBox>(editor, "BibleTransition");
                var search = Control<TextBox>(editor, "BibleTransitionSearch");
                var family = Control<ComboBox>(editor, "BibleTransitionFamily");
                Check(picker.SelectedValuePath == "Tag" && picker.Items.Count > 200, "Catalog did not populate the existing transition picker");
                Check(picker.SelectedValue as string == selected.Id, "Catalog did not restore the selected effect");
                foreach (var preset in BibleTextTransitionCatalog.All)
                {
                    picker.SelectedValue = preset.Id;
                    Check(editor.EditedStyle.Transition == preset.Id && Control<Slider>(editor, "BibleTransitionDuration").IsEnabled,
                        "Catalog selection or duration failed: " + preset.Id);
                }
                picker.SelectedValue = selected.Id;
                search.Text = "ROTACION";
                Check(picker.Items.Count > 0 && picker.Items.Cast<ComboBoxItem>().All(item =>
                    BibleTextTransitionCatalog.TryGet(item.Tag as string, out var preset) && preset.Motion == BibleTextMotion.Rotate),
                    "Accent-insensitive search failed to find rotation effects");
                Check(editor.EditedStyle.Transition == selected.Id, "Search changed the selected transition");
                Check(Control<TextBlock>(editor, "BibleTransitionSelected").Text.Contains(selected.Name), "Filtered selection lost its visible name");
                search.Text = "no existe este efecto";
                Check(picker.Items.Count == 0 && editor.EditedStyle.Transition == selected.Id, "Empty search discarded the draft selection");
                Check(Control<TextBlock>(editor, "BibleTransitionMatches").Text.StartsWith("0 "), "Empty search did not report zero matches");
                search.Clear();
                Check(picker.SelectedValue as string == selected.Id, "Clearing the search did not restore the selected item");
                family.SelectedValue = selected.Family;
                Check(picker.Items.Count == BibleTextTransitionCatalog.All.Count(preset => preset.Family == selected.Family), "Family filter count is incorrect");
                Check(picker.Items.Cast<ComboBoxItem>().All(item => BibleTextTransitionCatalog.TryGet(item.Tag as string, out var preset) && preset.Family == selected.Family),
                    "Family filter included another family");
                family.SelectedIndex = 0;
                Check(picker.Items.Count == BibleTextTransitionCatalog.All.Count + 3, "Clearing filters did not restore the full catalog");
                Click(editor, "CancelBibleStyleButton");
            });
        });

        Test("Bible transition favorites save and reopen with the chosen effect", () =>
        {
            var selected = BibleTextTransitionCatalog.All.First(preset => preset.Id.StartsWith("TextPreset:"));
            var original = new BibleVisualStyle();
            var dialog = new BibleStyleDialog(original, example);
            Check(Exercise(dialog, editor =>
            {
                Control<ComboBox>(editor, "BibleTransition").SelectedValue = selected.Id;
                Click(editor, "BibleTransitionFavorite");
                Control<CheckBox>(editor, "BibleTransitionFavoritesOnly").IsChecked = true;
                var picker = Control<ComboBox>(editor, "BibleTransition");
                Check(picker.Items.Count == 1 && picker.SelectedValue as string == selected.Id, "Favorite-only filter lost the selected favorite");
                Control<Slider>(editor, "BibleTransitionDuration").Value = 550;
                Click(editor, "SaveBibleStyleButton");
            }) == true, "Favorite editor did not save");
            Check(string.IsNullOrEmpty(original.FavoriteTransitions), "Saving favorites mutated the incoming style");
            var saved = dialog.EditedStyle;
            Check(saved.FavoriteTransitions == selected.Id && saved.Transition == selected.Id && saved.TransitionMilliseconds == 550, "Save lost favorite or transition settings");
            var reopened = new BibleStyleDialog(saved, example);
            Exercise(reopened, editor =>
            {
                Check(Control<ComboBox>(editor, "BibleTransition").SelectedValue as string == selected.Id, "Reopening lost the selected transition");
                Control<CheckBox>(editor, "BibleTransitionFavoritesOnly").IsChecked = true;
                Check(Control<ComboBox>(editor, "BibleTransition").Items.Count == 1, "Reopening lost the saved favorite");
                Click(editor, "BibleTransitionFavorite");
                Check(Control<ComboBox>(editor, "BibleTransition").Items.Count == 0 && editor.EditedStyle.Transition == selected.Id,
                    "Removing a filtered favorite discarded the selection");
                Click(editor, "CancelBibleStyleButton");
            });
            Check(saved.FavoriteTransitions == selected.Id, "Cancel removed a saved favorite from the source style");
        });

        Test("Bible transition favorite changes are isolated until save", () =>
        {
            var preset = BibleTextTransitionCatalog.All.First();
            var original = new BibleVisualStyle { Transition = preset.Id };
            var before = original with { };
            var dialog = new BibleStyleDialog(original, example);
            var result = Exercise(dialog, editor =>
            {
                Click(editor, "BibleTransitionFavorite");
                Check(editor.EditedStyle.FavoriteTransitions == preset.Id, "Favorite button did not update the draft");
                Control<TextBox>(editor, "BibleTransitionSearch").Text = "sin resultados";
                Check(editor.EditedStyle.Transition == preset.Id, "Search changed the draft while editing favorites");
                Click(editor, "CancelBibleStyleButton");
            });
            Check(result == false && original == before, "Cancel changed the supplied transition or favorites");
        });

        Test("Bible editor invalid color preserves editor and remains cancellable", () =>
        {
            var dialog = new BibleStyleDialog(new BibleVisualStyle(), example);
            var result = Exercise(dialog, editor =>
            {
                Control<TextBox>(editor, "BibleTextColor").Text = "#NOPE";
                Control<ListBox>(editor, "BibleStyleSections").SelectedIndex = 2;
                Click(editor, "SaveBibleStyleButton");
                Check(editor.IsVisible && editor.DialogResult != true, "Invalid color closed editor");
                Check(Control<TextBox>(editor, "BibleTextColor").IsVisible, "Validation did not reveal the section with the invalid color");
                Check(Field<ProjectionSurface>(editor, "_preview").BibleStyle.TextColor == "#FFFFFF", "Invalid color destroyed preview");
                Check(Field<TextBlock>(editor, "_status").Text.Length > 0, "Invalid color lacked a visible explanation");
                Click(editor, "CancelBibleStyleButton");
            });
            Check(result == false, "Invalid color blocked cancellation");
        });

        Test("Bible editor missing image falls back without changing incoming style", () =>
        {
            var missing = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            var original = new BibleVisualStyle { BackgroundImagePath = missing };
            var dialog = new BibleStyleDialog(original, example);
            Exercise(dialog, editor =>
            {
                Check(editor.EditedStyle.BackgroundImagePath is null && Field<TextBlock>(editor, "_status").Text.Length > 0, "Missing image did not display fallback status");
                Click(editor, "CancelBibleStyleButton");
            });
            Check(original.BackgroundImagePath == missing, "Missing-image fallback mutated source");
        });

        Test("Open Bible mode toggles, previews, persists, and renders photorealistic macro captures", () =>
        {
            var doc = new BibleDocument
            {
                Name = "Reina-Valera 1960",
                Verses =
                [
                    new BibleVerse("Juan", 3, 12, "Si os he dicho cosas terrenales, y no creéis, ¿cómo creeréis si os dijere las celestiales?"),
                    new BibleVerse("Juan", 3, 13, "Nadie subió al cielo, sino el que descendió del cielo; el Hijo del Hombre, que está en el cielo."),
                    new BibleVerse("Juan", 3, 14, "Y como Moisés levantó la serpiente en el desierto, así es necesario que el Hijo del Hombre sea levantado,"),
                    new BibleVerse("Juan", 3, 15, "para que todo aquel que en él cree, no se pierda, mas tenga vida eterna."),
                    new BibleVerse("Juan", 3, 16, "Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito, para que todo aquel que en él cree, no se pierda, mas tenga vida eterna."),
                    new BibleVerse("Juan", 3, 17, "Porque no envió Dios a su Hijo al mundo para condenar al mundo, sino para que el mundo sea salvo por él."),
                    new BibleVerse("Juan", 3, 18, "El que en él cree, no es condenado; pero el que no cree, ya ha sido condenado, porque no ha creído en el nombre del unigénito Hijo de Dios."),
                    new BibleVerse("Juan", 3, 19, "Y esta es la condenación: que la luz vino al mundo, y los hombres amaron más las tinieblas que la luz, porque sus obras eran malas."),
                    new BibleVerse("Juan", 3, 20, "Porque todo aquel que hace lo malo, aborrece la luz y no viene a la luz, para que sus obras no sean reprendidas."),
                    new BibleVerse("Juan", 3, 21, "Mas el que practica la verdad viene a la luz, para que sea manifiesto que sus obras son hechas en Dios.")
                ]
            };
            var catalog = new BibleCatalog(doc);
            var juan316 = catalog.ToCue(doc.Verses[4]);

            var dialog = new BibleStyleDialog(new BibleVisualStyle(), juan316);
            Check(Exercise(dialog, editor =>
            {
                Control<ListBox>(editor, "BibleStyleSections").SelectedIndex = 2;
                editor.UpdateLayout();
                var openCheck = Control<CheckBox>(editor, "BibleOpenMode");
                var openTheme = Control<ComboBox>(editor, "BibleOpenTheme");
                var openDuration = Control<Slider>(editor, "BibleOpenDuration");
                Check(openCheck.IsChecked == false && !openTheme.IsEnabled && !openDuration.IsEnabled,
                    "Open Bible controls should start disabled when mode is off");
                openCheck.IsChecked = true;
                Check(openTheme.IsEnabled && openDuration.IsEnabled, "Enabling Open Bible mode did not activate its controls");
                openTheme.SelectedValue = "Parchment";
                openDuration.Value = 2000;
                var preview = Field<ProjectionSurface>(editor, "_preview");
                Check(preview.BibleStyle.OpenBibleMode && preview.BibleStyle.OpenBibleTheme == "Parchment"
                    && preview.BibleStyle.OpenBibleDurationMilliseconds == 2000, "Open Bible draft did not update preview");
                Click(editor, "TestBibleTransitionButton");
                Check(preview.IsTransitioning, "Open Bible preview animation did not start");
                Click(editor, "SaveBibleStyleButton");
            }) == true, "Open Bible settings were not saved");

            var saved = dialog.EditedStyle;
            Check(saved.OpenBibleMode && saved.OpenBibleTheme == "Parchment" && saved.OpenBibleDurationMilliseconds == 2000,
                "Saved Open Bible style lost values");

            var reopened = new BibleStyleDialog(saved, juan316);
            Exercise(reopened, editor =>
            {
                Control<ListBox>(editor, "BibleStyleSections").SelectedIndex = 2;
                editor.UpdateLayout();
                Check(Control<CheckBox>(editor, "BibleOpenMode").IsChecked == true
                    && Control<ComboBox>(editor, "BibleOpenTheme").SelectedValue as string == "Parchment"
                    && Math.Abs(Control<Slider>(editor, "BibleOpenDuration").Value - 2000) < 1,
                    "Reopening Bible editor lost Open Bible settings");
                Click(editor, "CancelBibleStyleButton");
            });

            // Capture photorealistic Open Bible phases deterministically
            var captureDir = System.IO.Path.Combine(Environment.CurrentDirectory, ".tools", "transitions-new");
            System.IO.Directory.CreateDirectory(captureDir);
            using var surface = new ProjectionSurface(preview: false)
            {
                Width = 1280, Height = 720,
                BibleStyle = new BibleVisualStyle { OpenBibleMode = true, OpenBibleTheme = "Cinema", FontFamily = "Georgia", FontSize = 68, ShowVersion = true }
            };
            var host = new Window
            {
                Width = 1280, Height = 720, WindowStyle = WindowStyle.None, AllowsTransparency = false,
                ShowInTaskbar = false, Left = -3000, Top = -3000, Content = surface
            };
            host.Show();
            try
            {
                surface.ShowCue(juan316);
                void CapturePhase(double p, string fileName)
                {
                    surface.SeekOpenBibleAnimation(p, sameChapterGlide: false, flipDirection: 1);
                    host.UpdateLayout();
                    PumpFor(30);
                    CaptureDesignWindow(host, System.IO.Path.Combine(captureDir, fileName));
                }
                CapturePhase(0.24, "open-bible-flip.png");
                CapturePhase(0.56, "open-bible-highlight.png");
                CapturePhase(1.00, "open-bible-macro.png");

                // Verify seamless pull-back continuity when jumping to a distant book (Juan 3:16 -> Salmos 23:1)
                var salmosDoc = new BibleDocument
                {
                    Name = "Reina-Valera 1960",
                    Verses =
                    [
                        new BibleVerse("Salmos", 23, 1, "Jehová es mi pastor; nada me faltará."),
                        new BibleVerse("Salmos", 23, 2, "En lugares de delicados pastos me hará descansar; junto a aguas de reposo me pastoreará."),
                        new BibleVerse("Salmos", 23, 3, "Confortará mi alma; me guiará por sendas de justicia por amor de su nombre."),
                        new BibleVerse("Salmos", 23, 4, "Aunque ande en valle de sombra de muerte, no temeré mal alguno, porque tú estarás conmigo.")
                    ]
                };
                var salmos23 = new BibleCatalog(salmosDoc).ToCue(salmosDoc.Verses[0]);
                var juan17 = catalog.ToCue(doc.Verses[5]);

                surface.TransitionTo(juan17);
                Check(surface.IsTransitioning && surface.OpenBibleMotionModeName == "SameChapterGlide",
                    "Nearby verse in same chapter should use SameChapterGlide");
                surface.ShowCue(juan316);

                surface.TransitionTo(salmos23);
                Check(surface.IsTransitioning && surface.OpenBibleMotionModeName == "PullBackAndSearch",
                    "Distant verse jump should trigger continuous PullBackAndSearch instead of cutting");

                // Capture mid pull-back and mid backward page-flip of continuous transition
                surface.SeekOpenBibleCurrentAnimation(0.14);
                host.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(host, System.IO.Path.Combine(captureDir, "open-bible-pullback.png"));

                surface.SeekOpenBibleCurrentAnimation(0.42);
                host.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(host, System.IO.Path.Combine(captureDir, "open-bible-pullback-flip.png"));
                Check(surface.OpenBibleFlipCount >= 4, "Distant book jump (Juan -> Salmos) should use proportional multi-page flip count");

                // 1) Adjacent chapter (Juan 3 -> Juan 4) uses SinglePageTurn with 1 graceful leaf
                var juan4Doc = new BibleDocument
                {
                    Name = "Reina-Valera 1960",
                    Verses =
                    [
                        new BibleVerse("Juan", 4, 1, "Cuando, pues, el Señor entendió que los fariseos habían oído decir: Jesús hace y bautiza más discípulos que Juan,"),
                        new BibleVerse("Juan", 4, 2, "(aunque Jesús no bautizaba, sino sus discípulos),")
                    ]
                };
                var juan41 = new BibleCatalog(juan4Doc).ToCue(juan4Doc.Verses[0]);
                surface.ShowCue(juan316);
                surface.TransitionTo(juan41);
                Check(surface.OpenBibleMotionModeName == "SinglePageTurn" && surface.OpenBibleFlipCount == 1,
                    "Adjacent chapter jump should use SinglePageTurn with 1 leaf");
                Check(surface.OpenBiblePaceFactor < 0.99,
                    "Rapid consecutive transition should adaptively speed up pace factor");
                surface.SeekOpenBibleCurrentAnimation(0.40);
                host.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(host, System.IO.Path.Combine(captureDir, "open-bible-single-turn.png"));

                // 2) Cross-column pan within the same physical page (Juan 3:16 col 1 -> Juan 3:21 col 2)
                var juan321 = catalog.ToCue(doc.Verses[9]);
                surface.ShowCue(juan316);
                surface.TransitionTo(juan321);
                Check(surface.OpenBibleMotionModeName == "SameChapterGlide",
                    "Verse in the second column of the same open page should smoothly pan via SameChapterGlide");
                surface.SeekOpenBibleCurrentAnimation(0.50);
                host.UpdateLayout(); PumpFor(30);
                CaptureDesignWindow(host, System.IO.Path.Combine(captureDir, "open-bible-column-pan.png"));

                // 3) Adaptive macro zoom: short verse zooms closer than long passage
                var shortCue = new Cue { Kind = CueKind.Bible, Title = "Juan 11:35", Reference = "Juan 11:35", Body = "Jesús lloró.", Version = "RVR1960" };
                var longCue = new Cue { Kind = CueKind.Bible, Title = "Juan 3:16-18", Reference = "Juan 3:16-18", Body = "Porque de tal manera amó Dios al mundo, que ha dado a su Hijo unigénito, para que todo aquel que en él cree, no se pierda, mas tenga vida eterna. Porque no envió Dios a su Hijo al mundo para condenar al mundo, sino para que el mundo sea salvo por él.", Version = "RVR1960" };
                surface.ShowCue(shortCue);
                var shortScale = surface.OpenBibleTargetMacroScale;
                surface.ShowCue(longCue);
                var longScale = surface.OpenBibleTargetMacroScale;
                Check(shortScale > longScale + 0.15,
                    $"Adaptive macro zoom did not tighten for short verse (short={shortScale:0.00}, long={longScale:0.00})");
            }
            finally { host.Close(); }
        });
    }
}
