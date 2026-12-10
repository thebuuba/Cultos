using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using Culto.Core;

namespace Culto.Desktop;

public sealed record BibleResult(BibleVerse Verse, Cue Cue)
{
    public bool ShowReference { get; init; }
    public string Reference => $"{Verse.Book} {Verse.Chapter}:{Verse.VerseNumber}";
    public string Text => Verse.Text;
}

public sealed class LazyBibleReading : IReadOnlyList<Cue>
{
    private readonly BibleCatalog _catalog;
    private readonly Cue?[] _cache;
    private readonly Dictionary<Guid, int> _indexById = [];

    public LazyBibleReading(BibleCatalog catalog)
    {
        _catalog = catalog;
        _cache = new Cue?[catalog.Document.Verses.Count];
    }

    public int Count => _cache.Length;

    public Cue this[int index] => _cache[index] ?? Materialize(index);

    public Cue GetCue(BibleVerse verse)
    {
        var index = _catalog.GetVerseIndex(verse);
        if (index >= 0) return this[index];
        return _catalog.ToCue(verse);
    }

    public bool ContainsCueId(Guid id) => _indexById.ContainsKey(id);

    public int IndexOfCueId(Guid id) => _indexById.TryGetValue(id, out var index) ? index : -1;

    private Cue Materialize(int index)
    {
        var cue = _catalog.ToCue(_catalog.Document.Verses[index]);
        _cache[index] = cue;
        _indexById[cue.Id] = index;
        return cue;
    }

    public IEnumerator<Cue> GetEnumerator()
    {
        for (var i = 0; i < _cache.Length; i++) yield return this[i];
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

internal sealed class SplicedBibleReading(IReadOnlyList<Cue> source, int first, int last, Cue combined) : IReadOnlyList<Cue>
{
    public int Count => source.Count - (last - first);

    public Cue this[int index]
    {
        get
        {
            if (index < first) return source[index];
            if (index == first) return combined;
            return source[index + (last - first)];
        }
    }

    public int IndexOfCueId(Guid id)
    {
        if (id == combined.Id) return first;
        if (source is LazyBibleReading lazy)
        {
            var idx = lazy.IndexOfCueId(id);
            if (idx < 0 || (idx >= first && idx <= last)) return -1;
            return idx < first ? idx : idx - (last - first);
        }
        for (var i = 0; i < Count; i++)
            if (this[i].Id == id) return i;
        return -1;
    }

    public IEnumerator<Cue> GetEnumerator()
    {
        for (var i = 0; i < Count; i++) yield return this[i];
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public partial class MainWindow
{
    private List<BibleResult> _bibleResults = [];
    private LazyBibleReading? _bibleReading;
    private bool _referenceSearch;
    private bool _updatingBiblePickers;
    private DispatcherTimer? _bibleSearchTimer;
    private BibleVersionStore? _bibleVersions;
    private BibleVersionStore BibleVersions => _bibleVersions ??= new(_store.DirectoryPath);
    private bool _changingBibleVersion;

    private static int IndexOfReadingCue(IReadOnlyList<Cue>? reading, Guid id)
    {
        if (reading is null || id == Guid.Empty) return -1;
        if (reading is LazyBibleReading lazy) return lazy.IndexOfCueId(id);
        if (reading is SplicedBibleReading spliced) return spliced.IndexOfCueId(id);
        for (var i = 0; i < reading.Count; i++)
            if (reading[i].Id == id) return i;
        return -1;
    }

    private void LoadSavedBible()
    {
        try
        {
            var document = JsonFileStore.Load<BibleDocument>(_store.BiblePath);
            if (document is not null)
            {
                var catalog = new BibleCatalog(document);
                BibleVersions.Ensure(catalog);
                InstallBibleCatalog(catalog);
            }
        }
        catch (Exception ex) { SetStatus("La Biblia guardada no se pudo abrir. Importa de nuevo el archivo. " + ex.Message, true); }
        RefreshBibleVersions();
    }
    private void RefreshBibleVersions()
    {
        _changingBibleVersion = true;
        try
        {
            var versions = BibleVersions.List();
            BibleVersionPicker.ItemsSource = versions;
            BibleVersionPicker.SelectedItem = versions.FirstOrDefault(version => version.Name == _bible?.Document.Name);
            _ = BibleVersionPicker.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (BibleVersionPicker.SelectedItem is { } selected) BibleVersionPicker.ScrollIntoView(selected);
            }));
            BibleVersionPicker.IsEnabled = versions.Count > 0;
            BibleVersionPicker.ToolTip = BibleVersions.Warnings.Count == 0 ? "Cambiar versión de la Biblia"
                : $"{BibleVersions.Warnings.Count} archivos de versiones no se pudieron abrir.";
        }
        finally { _changingBibleVersion = false; }
    }
    private async void BibleVersionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _changingBibleVersion || BibleVersionPicker.SelectedItem is not BibleVersion version
            || version.Name == _bible?.Document.Name) return;
        var previous = SelectedBibleResults().Select(result => result.Verse).ToArray();
        _changingBibleVersion = true;
        BibleVersionPicker.IsEnabled = false;
        try
        {
            var catalog = await Task.Run(() =>
            {
                var loaded = BibleVersions.Load(version);
                JsonFileStore.Save(_store.BiblePath, loaded.Document);
                return loaded;
            });
            InstallBibleCatalog(catalog);
            if (previous.Length > 0)
            {
                try
                {
                    var matching = previous.SelectMany(verse => catalog.FindReference($"{verse.Book} {verse.Chapter}:{verse.VerseNumber}"))
                        .Distinct().ToArray();
                    if (matching.Length == 1) ShowBibleChapter(matching[0].Book, matching[0].Chapter, matching[0].Verse);
                    else SetBibleResults(matching, referenceSearch: true, selectRange: true);
                }
                catch (ArgumentException) { ClearBibleResults("Esta cita no está disponible en la versión elegida."); }
            }
            else if (!string.IsNullOrWhiteSpace(BibleQuery.Text)) SearchBible();
            SetStatus("Versión: " + catalog.Document.Name);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { SetStatus("No se pudo cambiar de Biblia: " + error.Message, true); }
        finally
        {
            // Switching changes the active version, not the installed library.
            BibleVersionPicker.SelectedItem = BibleVersionPicker.Items.OfType<BibleVersion>()
                .FirstOrDefault(item => item.Name == _bible?.Document.Name);
            BibleVersionPicker.IsEnabled = BibleVersionPicker.Items.Count > 0;
            _ = BibleVersionPicker.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (BibleVersionPicker.SelectedItem is { } selected) BibleVersionPicker.ScrollIntoView(selected);
            }));
            _changingBibleVersion = false;
        }
    }
    private void InstallBibleCatalog(BibleCatalog catalog)
    {
        _bibleSearchTimer?.Stop();
        _bible = catalog;
        // A live reading keeps its original lazy backing instance when a different Bible is imported.
        _bibleReading = new LazyBibleReading(catalog);
        _bibleResults = [];
        _referenceSearch = false;
        BibleResults.ItemsSource = null;
        BibleResultText.Text = "";
        UpdateBibleSelectionSummary();
        _updatingBiblePickers = true;
        try
        {
            BibleBookPicker.ItemsSource = catalog.AvailableBooks;
            BibleBookPicker.SelectedIndex = -1;
            BibleChapterPicker.ItemsSource = Array.Empty<int>();
            BibleVersePicker.ItemsSource = Array.Empty<int>();
            BibleBookPicker.IsEnabled = true;
            BibleChapterPicker.IsEnabled = false;
            BibleVersePicker.IsEnabled = false;
        }
        finally { _updatingBiblePickers = false; }
        var firstVerse = catalog.Document.Verses[0];
        SetBibleResults(catalog.GetChapterVerses(firstVerse.Book, firstVerse.Chapter), referenceSearch: true, selectFirst: false);
        SynchronizeBiblePickers(firstVerse);
        UpdateBibleStatus();
    }
    private void UpdateBibleStatus()
    {
        if (_bible is null) return;
        BibleNameText.Text = _bible.Document.Name;
        BibleNameText.ToolTip = string.IsNullOrWhiteSpace(_bible.Document.Attribution)
            ? _bible.Document.Name : $"{_bible.Document.Name}\n{_bible.Document.Attribution}";
    }
    private async void ImportBibleClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Agregar versiones de la Biblia", Filter = "Biblia JSON o Zefania XML|*.json;*.xml", Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            SetStatus("Comprobando el texto bíblico…");
            foreach (var path in dialog.FileNames) await ImportBibleFileAsync(path);
            SetStatus(dialog.FileNames.Length == 1 ? "Biblia agregada." : $"{dialog.FileNames.Length} versiones agregadas.");
        }
        catch (Exception ex) { SetStatus("No se pudo importar la Biblia: " + ex.Message, true); }
    }
    private async Task ImportBibleFileAsync(string path)
    {
        // Validate the external source before touching the persisted or working Bible.
        var catalog = await Task.Run(() => BibleCatalog.Load(path));
        try
        {
            if (JsonFileStore.Load<BibleDocument>(_store.BiblePath) is { } previous)
                BibleVersions.Add(new BibleCatalog(previous));
        }
        catch (InvalidDataException) { _store.ArchiveDamagedFile("biblia.json"); }
        BibleVersions.Add(catalog);
        JsonFileStore.Save(_store.BiblePath, catalog.Document);
        InstallBibleCatalog(catalog);
        RefreshBibleVersions();
    }
    private void BibleQueryChanged(object sender, TextChangedEventArgs e)
    {
        if (_bible is null) return;
        _bibleSearchTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background,
            (_, _) => SearchBible(), Dispatcher);
        _bibleSearchTimer.Stop();
        ClearBibleResults(BibleQuery.Text.Trim().Length == 0 ? "Escribe una cita o palabras del texto." : "Buscando…");
        if (!string.IsNullOrWhiteSpace(BibleQuery.Text)) _bibleSearchTimer.Start();
    }
    private void BibleQueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (!_ready || e.IsRepeat) return;
            SearchBible();
            ProjectBibleResult(BibleResults.SelectedItem as BibleResult);
            SelectBibleQueryBook();
        }
        else if (e.Key == Key.Escape) { ClearBibleQueryClick(sender, e); e.Handled = true; }
        else if (e.Key == Key.Down)
        {
            if (_bibleSearchTimer?.IsEnabled == true) SearchBible();
            if (BibleResults.Items.Count > 0)
            {
                if (BibleResults.SelectedItem is null) BibleResults.SelectedIndex = 0;
                if (BibleResults.SelectedItem is { } selected) BibleResults.ScrollIntoView(selected);
                BibleResults.UpdateLayout();
                // Focusing the list before its row would make WPF treat this as
                // a new keyboard selection and collapse an already selected range.
                if (BibleResults.ItemContainerGenerator.ContainerFromItem(BibleResults.SelectedItem) is ListBoxItem row) row.Focus();
                else BibleResults.Focus();
            }
            e.Handled = true;
        }
    }
    private void ClearBibleQueryClick(object sender, RoutedEventArgs e)
    {
        _bibleSearchTimer?.Stop();
        BibleQuery.Clear();
        ClearBibleResults("Escribe una cita o palabras del texto.");
        BibleQuery.Focus();
    }
    private void SearchBibleClick(object sender, RoutedEventArgs e) => SearchBible();
    private void BibleBookKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!e.IsRepeat) ResolveBibleBookText();
    }
    private void BibleBookLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!BibleBookPicker.IsKeyboardFocusWithin) ResolveBibleBookText();
    }
    private void ResolveBibleBookText()
    {
        if (_updatingBiblePickers || _bible is null) return;
        var text = BibleBookPicker.Text.Trim();
        if (!text.Any(char.IsDigit) || BibleCatalog.IsKnownBook(text)) return;
        // Reuse the reference parser, range selection and validation of the search field.
        BibleQuery.Text = text;
        SearchBible();
    }
    private void BibleBookChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingBiblePickers || _bible is null || BibleBookPicker.SelectedItem is not string book) return;
        var chapters = _bible.GetChapters(book);
        if (chapters.Count == 0) return;
        ShowBibleChapter(book, chapters[0]);
    }
    private void BibleChapterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingBiblePickers || BibleBookPicker.SelectedItem is not string book || BibleChapterPicker.SelectedItem is not int chapter) return;
        ShowBibleChapter(book, chapter);
    }
    private void BibleVerseChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingBiblePickers || BibleBookPicker.SelectedItem is not string book
            || BibleChapterPicker.SelectedItem is not int chapter || BibleVersePicker.SelectedItem is not int verse) return;
        ShowBibleChapter(book, chapter, verse);
    }
    private void ShowBibleChapter(string book, int chapter, int? selectedVerse = null)
    {
        if (_bible is null) return;
        _bibleSearchTimer?.Stop();
        var verses = _bible.GetChapterVerses(book, chapter);
        SetBibleResults(verses.Count > 0 ? verses : _bible.FindChapter($"{book} {chapter}"), referenceSearch: true, selectedVerse);
    }
    private void PreviousBibleChapterClick(object sender, RoutedEventArgs e) => MoveBibleChapter(-1);
    private void NextBibleChapterClick(object sender, RoutedEventArgs e) => MoveBibleChapter(1);
    private void MoveBibleChapter(int direction)
    {
        var index = BibleChapterPicker.SelectedIndex + direction;
        if (index >= 0 && index < BibleChapterPicker.Items.Count) BibleChapterPicker.SelectedIndex = index;
    }
    private void SynchronizeBiblePickers(BibleVerse verse)
    {
        if (_bible is null) return;
        _updatingBiblePickers = true;
        try
        {
            BibleBookPicker.SelectedItem = verse.Book;
            var chapters = _bible.GetChapters(verse.Book);
            if (!ReferenceEquals(BibleChapterPicker.ItemsSource, chapters)) BibleChapterPicker.ItemsSource = chapters;
            BibleChapterPicker.SelectedItem = verse.Chapter;
            BibleChapterPicker.IsEnabled = true;
            var chapterVerses = _bible.GetChapterVerses(verse.Book, verse.Chapter);
            var verses = new int[chapterVerses.Count];
            for (var i = 0; i < chapterVerses.Count; i++) verses[i] = chapterVerses[i].Verse;
            if (!BibleVersePicker.Items.Cast<int>().SequenceEqual(verses)) BibleVersePicker.ItemsSource = verses;
            BibleVersePicker.SelectedItem = verse.Verse;
            BibleVersePicker.IsEnabled = true;
        }
        finally { _updatingBiblePickers = false; }
        PreviousBibleChapterButton.IsEnabled = BibleChapterPicker.SelectedIndex > 0;
        NextBibleChapterButton.IsEnabled = BibleChapterPicker.SelectedIndex >= 0
            && BibleChapterPicker.SelectedIndex < BibleChapterPicker.Items.Count - 1;
    }
    private void SetBibleResults(IReadOnlyList<BibleVerse> verses, bool referenceSearch, int? selectedVerse = null, bool selectFirst = true, bool selectRange = false)
    {
        var results = verses.Select(verse => new BibleResult(verse, _bibleReading!.GetCue(verse))
            { ShowReference = !string.IsNullOrWhiteSpace(BibleQuery.Text) }).ToList();
        _referenceSearch = referenceSearch;
        _bibleResults = results;
        _updatingBibleSelection = true;
        try
        {
            BibleResults.ItemsSource = results;
            if (results.Count > 0 && selectFirst)
            {
                if (selectRange)
                    foreach (var result in results) BibleResults.SelectedItems.Add(result);
                else BibleResults.SelectedItem = selectedVerse.HasValue
                    ? results.FirstOrDefault(result => result.Verse.Verse == selectedVerse.Value) ?? results[0]
                    : results[0];
            }
        }
        finally { _updatingBibleSelection = false; }
        var shortVersion = BibleVersionLabelConverter.ShortName(_bible!.Document.Name);
        BibleResultText.Text = results.Count switch
        {
            0 => "No se encontraron versículos.",
            1 => $"1 versículo · {shortVersion}",
            _ => $"{results.Count:N0} vers. · {shortVersion}"
        };
        BibleResultText.ToolTip = results.Count switch
        {
            0 => "No se encontraron versículos.",
            1 => $"1 versículo · {_bible!.Document.Name}",
            _ => $"{results.Count:N0} versículos · {_bible!.Document.Name}"
        };
        BibleResultText.Visibility = results.Count == 0 || !referenceSearch ? Visibility.Visible : Visibility.Collapsed;
        if (BibleResults.SelectedItem is BibleResult first)
        {
            PrepareBibleSelection();
            SynchronizeBiblePickers(first.Verse);
            BibleResults.ScrollIntoView(first);
        }
        UpdateBibleSelectionSummary();
    }
    private void SearchBible()
    {
        _bibleSearchTimer?.Stop();
        if (_bible is null) { SetStatus("Importa primero una Biblia desde un archivo JSON o Zefania XML.", true); return; }
        var query = BibleQuery.Text.Trim();
        if (query.Length == 0) { ClearBibleResults("Escribe una cita o palabras del texto."); return; }
        try
        {
            var verses = _bible.Lookup(query, out var referenceSearch);
            var selectRange = referenceSearch && BibleReferenceInput.TryParse(query, out var reference) && reference.HasVerseRange;
            SetBibleResults(verses, referenceSearch, selectRange: selectRange);
        }
        catch (ArgumentException ex) { ClearBibleResults(ex.Message.Split('\n')[0]); }
    }
    private void ClearBibleResults(string message)
    {
        _referenceSearch = false;
        _bibleResults = [];
        BibleResults.ItemsSource = _bibleResults;
        BibleResultText.Text = message;
        BibleResultText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        UpdateBibleSelectionSummary();
    }
    private void BibleSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingBibleSelection) return;
        if (BibleResults.SelectedItem is BibleResult result)
        {
            PrepareBibleSelection();
            SynchronizeBiblePickers(result.Verse);
            // WPF keeps the keyboard's moving end visible during Shift selection.
            if (BibleResults.SelectedItems.Count == 1) BibleResults.ScrollIntoView(result);
        }
        UpdateBibleSelectionSummary();
    }
    private void BibleResultsDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!_ready || e.Timestamp == _bibleProjectionClickTimestamp || e.ChangedButton != MouseButton.Left
            || ContentRowAt(BibleResults, e.OriginalSource)?.DataContext is not BibleResult result) return;
        e.Handled = true;
        ProjectBibleResult(result);
    }
    private void BibleResultsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!_ready || e.IsRepeat) return;
        var selected = BibleResults.SelectedItem as BibleResult;
        ProjectBibleResult(selected);
        // Keep keyboard focus on the selected verse row so Down -> Enter -> Down -> Enter works continuously.
        if (selected is not null)
        {
            BibleResults.ScrollIntoView(selected);
            if (BibleResults.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem row) row.Focus();
        }
    }

    private void SyncBibleSelectionToLiveCue(Cue? liveCue)
    {
        if (liveCue?.Kind != CueKind.Bible || _bibleResults.Count == 0) return;
        var match = _bibleResults.FirstOrDefault(r => r.Cue.Id == liveCue.Id
            || (!string.IsNullOrWhiteSpace(liveCue.Reference) && string.Equals(r.Reference, liveCue.Reference, StringComparison.OrdinalIgnoreCase)));
        if (match is null || ReferenceEquals(BibleResults.SelectedItem, match)) return;
        _updatingBibleSelection = true;
        try
        {
            BibleResults.SelectedItems.Clear();
            BibleResults.SelectedItem = match;
        }
        finally { _updatingBibleSelection = false; }
        SynchronizeBiblePickers(match.Verse);
        BibleResults.ScrollIntoView(match);
        UpdateBibleSelectionSummary();
    }
    private void ProjectBibleResult(BibleResult? result)
    {
        // A cleared/invalid search must never send the previously prepared cue.
        if (!_ready || _bible is null || result is null || !_bibleResults.Contains(result)
            || !BibleResults.Items.Contains(result)) return;
        if (!BibleResults.SelectedItems.Contains(result)) BibleResults.SelectedItem = result;
        PrepareBibleSelection();
        ProjectPreparedFromInput();
    }
}
