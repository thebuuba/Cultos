using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Culto.Core;

public sealed partial class BibleCatalog
{
    [GeneratedRegex(@"^(?<book>.+?)\s*(?<chapter>\d+)(?:\s*[:.,]\s*|\s+)(?<start>\d+)(?:\s*[-–—]\s*(?<end>\d+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex ReferenceRegex();
    [GeneratedRegex(@"^(?<book>.+?)\s*(?<chapter>\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ChapterRegex();
    [GeneratedRegex(@"\p{L}.*\d|[:–—]|\d\s*-")]
    private static partial Regex LookupHasDigitsRegex();
    [GeneratedRegex(@"\d(?:\s*[:.,]\s*|\s+)\d|[:–—]|\d\s*-")]
    private static partial Regex LookupRefRegex();
    [GeneratedRegex(@"^(?<book>.+?)\s+(?<chapter>\d+)\s*[:.,]\s*(?<start>\d+)(?:\s*[-–—]\s*(?<end>\d+))?", RegexOptions.CultureInvariant)]
    private static partial Regex PageContextRefRegex();
    [GeneratedRegex(@"^(iii|ii|i|primera|primero|segunda|segundo|tercera|tercero)(?=[\s.])")]
    private static partial Regex BookPrefixRegex();
    private static readonly string[] Books =
    [
        "Génesis", "Éxodo", "Levítico", "Números", "Deuteronomio", "Josué", "Jueces", "Rut",
        "1 Samuel", "2 Samuel", "1 Reyes", "2 Reyes", "1 Crónicas", "2 Crónicas", "Esdras", "Nehemías",
        "Ester", "Job", "Salmos", "Proverbios", "Eclesiastés", "Cantares", "Isaías", "Jeremías", "Lamentaciones",
        "Ezequiel", "Daniel", "Oseas", "Joel", "Amós", "Abdías", "Jonás", "Miqueas", "Nahúm", "Habacuc", "Sofonías",
        "Hageo", "Zacarías", "Malaquías", "Mateo", "Marcos", "Lucas", "Juan", "Hechos", "Romanos",
        "1 Corintios", "2 Corintios", "Gálatas", "Efesios", "Filipenses", "Colosenses", "1 Tesalonicenses",
        "2 Tesalonicenses", "1 Timoteo", "2 Timoteo", "Tito", "Filemón", "Hebreos", "Santiago", "1 Pedro",
        "2 Pedro", "1 Juan", "2 Juan", "3 Juan", "Judas", "Apocalipsis"
    ];
    private static readonly string[] Abbreviations =
    [
        "gen|gn", "ex|exo", "lev|lv", "num|nm", "deut|dt", "jos", "jue|juec", "rt",
        "1sam|1sa|1sm", "2sam|2sa|2sm", "1re|1r", "2re|2r", "1cron|1cro|1cr", "2cron|2cro|2cr", "esd|ezr", "neh|ne",
        "est", "jb", "sal|sl|salmo", "prov|pr", "ecl|ec", "cant|cnt|canta|cantar|cantar de los cantares", "isa|is", "jer|jr", "lam|lm",
        "eze|ez|ezq", "dan|dn", "os|ose", "jl", "am", "abd|ab", "jon", "miq|mi", "nah|na", "hab", "sof|so",
        "hag|ag|ageo", "zac|zc", "mal|ml", "mat|mt", "mar|mr|mc", "luc|lc", "jn|jua", "hech|hch|hechos de los apostoles", "rom|ro|rm",
        "1cor|1co", "2cor|2co", "gal|ga", "efe|ef", "fil|flp", "col", "1tes|1ts", "2tes|2ts", "1tim|1ti|1tm", "2tim|2ti|2tm",
        "tit", "flm|filem|film", "heb|he", "sant|stg|sgo", "1ped|1pe|1p", "2ped|2pe|2p", "1jn|1jua|1j", "2jn|2jua|2j", "3jn|3jua|3j", "jud|jd", "apoc|ap|apo|revelacion"
    ];
    private static readonly Dictionary<string, int> BookNumbers = CreateBookNumbers();
    private static readonly string[] SearchBookKeys = Books.Select(BookKey).ToArray();
    private readonly List<BibleVerse> verses;
    private readonly string[] normalizedTexts;
    private readonly Dictionary<(string Book, int Chapter), BiblePageVerse[]> _chapterPages;
    private readonly Dictionary<(string Book, int Chapter), BibleVerse[]> _versesByChapter;
    private readonly Dictionary<string, int[]> _chaptersByBook;
    private readonly Dictionary<(string Book, int Chapter, int Verse), int> _verseOrder;
    private readonly string[] _availableBooks;
    public BibleDocument Document { get; }
    public IReadOnlyList<string> AvailableBooks => _availableBooks;

    public BibleCatalog(BibleDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Verses is null || document.Verses.Count == 0)
            throw new InvalidDataException("La Biblia importada no contiene versículos.");
        var seen = new HashSet<(int, int, int)>(document.Verses.Count);
        var entries = new List<(int BookNumber, BibleVerse Verse)>(document.Verses.Count);
        string? lastRawBook = null;
        var lastBookNumber = -1;
        foreach (var verse in document.Verses)
        {
            if (verse is null)
                throw new InvalidDataException("La Biblia contiene un libro, capítulo, versículo o texto inválido.");
            int number;
            if (lastRawBook is not null && string.Equals(verse.Book, lastRawBook, StringComparison.Ordinal))
            {
                number = lastBookNumber;
            }
            else
            {
                if (!TryBook(verse.Book, out number))
                    throw new InvalidDataException("La Biblia contiene un libro, capítulo, versículo o texto inválido.");
                lastRawBook = verse.Book;
                lastBookNumber = number;
            }
            if (verse.Chapter <= 0 || verse.Verse <= 0
                || verse.LastVerse < verse.Verse || (long)verse.LastVerse - verse.Verse > 1000 || string.IsNullOrWhiteSpace(verse.Text))
                throw new InvalidDataException("La Biblia contiene un libro, capítulo, versículo o texto inválido.");
            for (long covered = verse.Verse; covered <= verse.LastVerse; covered++)
                if (!seen.Add((number, verse.Chapter, (int)covered)))
                    throw new InvalidDataException($"Versículo duplicado: {Books[number]} {verse.Chapter}:{covered}.");
            var canonicalBook = Books[number];
            entries.Add((number, ReferenceEquals(verse.Book, canonicalBook) || verse.Book == canonicalBook
                ? verse : verse with { Book = canonicalBook }));
        }
        entries.Sort(static (a, b) =>
        {
            var cmp = a.BookNumber.CompareTo(b.BookNumber);
            if (cmp != 0) return cmp;
            cmp = a.Verse.Chapter.CompareTo(b.Verse.Chapter);
            return cmp != 0 ? cmp : a.Verse.Verse.CompareTo(b.Verse.Verse);
        });
        verses = new List<BibleVerse>(entries.Count);
        normalizedTexts = new string[entries.Count];
        _verseOrder = new Dictionary<(string Book, int Chapter, int Verse), int>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var v = entries[i].Verse;
            verses.Add(v);
            normalizedTexts[i] = Normalize(v.Text);
            _verseOrder[(v.Book, v.Chapter, v.Verse)] = i;
        }
        _versesByChapter = new Dictionary<(string Book, int Chapter), BibleVerse[]>();
        _chapterPages = new Dictionary<(string Book, int Chapter), BiblePageVerse[]>();
        var chaptersByBookList = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var availableBooksList = new List<string>(66);
        var idx = 0;
        while (idx < verses.Count)
        {
            var book = verses[idx].Book;
            var chapter = verses[idx].Chapter;
            var start = idx;
            while (idx < verses.Count && verses[idx].Book == book && verses[idx].Chapter == chapter) idx++;
            var count = idx - start;
            var chapterVerses = new BibleVerse[count];
            var pageVerses = new BiblePageVerse[count];
            for (var j = 0; j < count; j++)
            {
                var v = verses[start + j];
                chapterVerses[j] = v;
                pageVerses[j] = new BiblePageVerse(v.Verse, v.LastVerse, v.Text);
            }
            _versesByChapter[(book, chapter)] = chapterVerses;
            _chapterPages[(book, chapter)] = pageVerses;
            if (!chaptersByBookList.TryGetValue(book, out var chapList))
            {
                chapList = [];
                chaptersByBookList[book] = chapList;
                availableBooksList.Add(book);
            }
            chapList.Add(chapter);
        }
        _chaptersByBook = new Dictionary<string, int[]>(chaptersByBookList.Count, StringComparer.Ordinal);
        foreach (var pair in chaptersByBookList) _chaptersByBook[pair.Key] = pair.Value.ToArray();
        _availableBooks = availableBooksList.ToArray();
        Document = new BibleDocument { Name = document.Name ?? "", Attribution = document.Attribution ?? "", Verses = verses };
    }

    public IReadOnlyList<int> GetChapters(string book)
        => _chaptersByBook.TryGetValue(book, out var chapters) ? chapters : [];

    public IReadOnlyList<BibleVerse> GetChapterVerses(string book, int chapter)
        => _versesByChapter.TryGetValue((book, chapter), out var result) ? result : [];

    public int GetVerseIndex(BibleVerse verse)
        => _verseOrder.TryGetValue((verse.Book, verse.Chapter, verse.Verse), out var index) ? index : -1;

    public static BibleCatalog Load(string path)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                using var stream = File.OpenRead(path);
                var document = JsonSerializer.Deserialize<BibleDocument>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return new BibleCatalog(document ?? throw new InvalidDataException("El archivo no contiene una Biblia válida."));
            }
            if (!Path.GetExtension(path).Equals(".xml", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Importe una Biblia en formato JSON o Zefania XML.");
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 128 * 1024 * 1024 });
            var root = XDocument.Load(reader).Root;
            if (root?.Name.LocalName != "XMLBIBLE") throw new InvalidDataException("El archivo no es una Biblia Zefania XML.");
            var information = Children(root, "INFORMATION").FirstOrDefault();
            var documentXml = new BibleDocument
            {
                Name = (string?)root.Attribute("biblename") ?? information?.Elements().FirstOrDefault(e => e.Name.LocalName == "title")?.Value ?? "",
                Attribution = information is null ? "" : string.Join(Environment.NewLine, information.Elements().Where(e => !string.IsNullOrWhiteSpace(e.Value)).Select(e => $"{e.Name.LocalName}: {e.Value.Trim()}"))
            };
            foreach (var book in Children(root, "BIBLEBOOK"))
            {
                if (!int.TryParse((string?)book.Attribute("bnumber"), out var number) || number < 1 || number > Books.Length)
                    throw new InvalidDataException("Número de libro Zefania inválido; se admiten los 66 libros canónicos.");
                foreach (var chapter in Children(book, "CHAPTER"))
                {
                    if (!int.TryParse((string?)chapter.Attribute("cnumber"), out var chapterNumber)) throw new InvalidDataException("Capítulo Zefania inválido.");
                    foreach (var verse in Children(chapter, "VERS"))
                    {
                        if (!int.TryParse((string?)verse.Attribute("vnumber"), out var verseNumber)) throw new InvalidDataException("Versículo Zefania inválido.");
                        documentXml.Verses.Add(new BibleVerse(Books[number - 1], chapterNumber, verseNumber, verse.Value.Trim()));
                    }
                }
            }
            return new BibleCatalog(documentXml);
        }
        catch (Exception exception) when (exception is JsonException or XmlException)
        {
            throw new InvalidDataException("No se pudo importar la Biblia: el archivo es inválido o contiene una DTD prohibida.", exception);
        }
    }

    public IReadOnlyList<BibleVerse> FindReference(string query)
    {
        var match = ReferenceRegex().Match(query?.Trim() ?? "");
        if (!match.Success || !TrySearchBook(match.Groups["book"].Value, out var book) ||
            !int.TryParse(match.Groups["chapter"].Value, out var chapter) || chapter <= 0 ||
            !int.TryParse(match.Groups["start"].Value, out var start) || start <= 0)
            throw InvalidReference();
        var end = start;
        if (match.Groups["end"].Success && !int.TryParse(match.Groups["end"].Value, out end)) throw InvalidReference();
        if (end < start) throw InvalidReference();
        if (!_versesByChapter.TryGetValue((Books[book], chapter), out var chapterVerses)) throw InvalidReference();
        var result = new List<BibleVerse>();
        long covered = 0;
        foreach (var v in chapterVerses)
        {
            if (v.LastVerse >= start && v.Verse <= end)
            {
                result.Add(v);
                covered += (long)Math.Min(end, v.LastVerse) - Math.Max(start, v.Verse) + 1;
            }
            else if (v.Verse > end) break;
        }
        if (covered != (long)end - start + 1) throw InvalidReference();
        return result.ToArray();
    }

    public IReadOnlyList<BibleVerse> FindChapter(string query)
    {
        var match = ChapterRegex().Match(query?.Trim() ?? "");
        if (!match.Success || !TrySearchBook(match.Groups["book"].Value, out var book)
            || !int.TryParse(match.Groups["chapter"].Value, out var chapter) || chapter <= 0)
            throw new ArgumentException("El capítulo bíblico es inválido. Escribe más letras del libro y su número, si corresponde. Ejemplo: Juan 3.", nameof(query));
        var canonical = Books[book];
        if (canonical is "Abdías" or "Filemón" or "2 Juan" or "3 Juan" or "Judas"
            && chapter > 1
            && _chaptersByBook.TryGetValue(canonical, out var chapters) && chapters.Length == 1 && chapters[0] == 1)
            return FindReference($"{canonical} 1:{chapter}");
        if (!_versesByChapter.TryGetValue((canonical, chapter), out var result) || result.Length == 0)
            throw new ArgumentException("El capítulo no está disponible en la Biblia importada.", nameof(query));
        return result;
    }

    public IReadOnlyList<BibleVerse> Lookup(string query, out bool referenceSearch)
    {
        query = query?.Trim() ?? "";
        referenceSearch = true;
        if (TrySearchBook(query, out var book)
            && (BookNumbers.ContainsKey(BookKey(query)) || SearchBookKeys[book].StartsWith(BookKey(query), StringComparison.Ordinal)
                || Search(query, 1).Count == 0))
        {
            var canonicalBook = Books[book];
            if (!_chaptersByBook.TryGetValue(canonicalBook, out var chapters) || chapters.Length == 0)
                throw InvalidReference();
            return _versesByChapter[(canonicalBook, chapters[0])];
        }
        if (LookupHasDigitsRegex().IsMatch(query))
        {
            try
            {
                if (LookupRefRegex().IsMatch(query))
                    return FindReference(query);
                return FindChapter(query);
            }
            catch (ArgumentException)
            {
                var textMatches = Search(query);
                if (textMatches.Count > 0)
                {
                    referenceSearch = false;
                    return textMatches;
                }
                throw;
            }
        }
        referenceSearch = false;
        return Search(query);
    }

    public IReadOnlyList<BibleVerse> Search(string query, int limit = 100)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit), "El límite de búsqueda debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(query)) return [];
        var normalized = Normalize(query.Trim());
        var results = new List<BibleVerse>(Math.Min(limit, 64));
        for (var i = 0; i < normalizedTexts.Length; i++)
        {
            if (normalizedTexts[i].Contains(normalized, StringComparison.Ordinal))
            {
                results.Add(verses[i]);
                if (results.Count >= limit) break;
            }
        }
        return results;
    }

    public Cue ToCue(BibleVerse verse)
    {
        ArgumentNullException.ThrowIfNull(verse);
        var reference = $"{verse.Book} {verse.Chapter}:{verse.VerseNumber}";
        return new Cue
        {
            Title = reference, Kind = CueKind.Bible, Body = verse.Text, Reference = reference,
            Version = Document.Name, Notes = Document.Attribution,
            BiblePage = BuildPageContext(verse.Book, verse.Chapter, verse.Verse, verse.LastVerse)
        };
    }

    public Cue ToCue(IEnumerable<BibleVerse> selectedVerses)
    {
        ArgumentNullException.ThrowIfNull(selectedVerses);
        var selected = new HashSet<(string Book, int Chapter, int Verse)>();
        foreach (var verse in selectedVerses)
        {
            if (verse is null || !TryBook(verse.Book, out var book) || verse.Chapter <= 0 || verse.Verse <= 0)
                throw new ArgumentException("La selección contiene un versículo inválido.", nameof(selectedVerses));
            selected.Add((Books[book], verse.Chapter, verse.Verse));
        }
        if (selected.Count == 0)
            throw new ArgumentException("Selecciona al menos un versículo.", nameof(selectedVerses));
        // Use the catalog's canonical order and stored text, never caller-supplied
        // text. Missing references must not silently yield a partial passage.
        var ordered = new List<int>(selected.Count);
        foreach (var key in selected)
        {
            if (!_verseOrder.TryGetValue(key, out var index))
                throw new ArgumentException("La selección contiene versículos que no están en esta Biblia.", nameof(selectedVerses));
            ordered.Add(index);
        }
        ordered.Sort();
        var passage = new BibleVerse[ordered.Count];
        for (var i = 0; i < ordered.Count; i++) passage[i] = verses[ordered[i]];
        if (passage.Length == 1) return ToCue(passage[0]);

        var chapters = passage.GroupBy(verse => (verse.Book, verse.Chapter)).ToArray();
        var reference = string.Join("; ", chapters.Select(chapter =>
            $"{chapter.Key.Book} {chapter.Key.Chapter}:{CompactVerseNumbers(chapter.SelectMany(verse => Enumerable.Range(verse.Verse, verse.LastVerse - verse.Verse + 1)))}"));
        var body = string.Join("\n", passage.Select(verse => verse.Text));
        var first = passage[0];
        var sameChapterEnd = passage.Where(v => v.Book == first.Book && v.Chapter == first.Chapter).Max(v => v.LastVerse);
        return new Cue
        {
            Title = reference, Kind = CueKind.Bible, Body = body, Reference = reference,
            Version = Document.Name, Notes = Document.Attribution,
            BiblePage = BuildPageContext(first.Book, first.Chapter, first.Verse, sameChapterEnd)
        };
    }

    public static IReadOnlyList<string> CanonicalBooks => Books;

    public static int GetBookIndex(string? value) => TrySearchBook(value, out var number) ? number : -1;

    public BiblePageContext BuildPageContext(string book, int chapter, int verseStart, int verseEnd)
    {
        var canonicalBook = TryBook(book, out var index) ? Books[index] : book;
        if (index < 0 && TrySearchBook(book, out var searched)) { index = searched; canonicalBook = Books[searched]; }
        if (!_chapterPages.TryGetValue((canonicalBook, chapter), out var chapterVerses))
            chapterVerses = [];
        return new BiblePageContext(canonicalBook, index, chapter, verseStart, Math.Max(verseStart, verseEnd), chapterVerses);
    }

    public BiblePageContext? TryBuildPageContextFromReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        var firstPart = reference.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(firstPart)) return null;
        var match = PageContextRefRegex().Match(firstPart);
        if (!match.Success || !TrySearchBook(match.Groups["book"].Value, out var bookIndex)
            || !int.TryParse(match.Groups["chapter"].Value, out var chapter) || chapter <= 0
            || !int.TryParse(match.Groups["start"].Value, out var start) || start <= 0)
            return null;
        var end = match.Groups["end"].Success && int.TryParse(match.Groups["end"].Value, out var parsedEnd) && parsedEnd >= start ? parsedEnd : start;
        return BuildPageContext(Books[bookIndex], chapter, start, end);
    }

    private static string CompactVerseNumbers(IEnumerable<int> verseNumbers)
    {
        var numbers = verseNumbers.ToArray();
        var ranges = new List<string>();
        for (var index = 0; index < numbers.Length; index++)
        {
            var start = numbers[index];
            var end = start;
            while (index + 1 < numbers.Length && numbers[index + 1] == (long)end + 1)
                end = numbers[++index];
            ranges.Add(start == end ? start.ToString() : $"{start}-{end}");
        }
        return string.Join(",", ranges);
    }

    public static bool IsKnownBook(string? value) => TrySearchBook(value, out _);

    private static ArgumentException InvalidReference() => new("La referencia bíblica es inválida o está incompleta en la Biblia importada. Escribe más letras del libro y su número, si corresponde. Ejemplo: Juan 3:16-17.", "query");
    private static IEnumerable<XElement> Children(XElement element, string name) => element.Elements().Where(e => e.Name.LocalName == name);
    private static bool TryBook(string? value, out int number) => BookNumbers.TryGetValue(BookKey(value ?? ""), out number);

    private static bool TrySearchBook(string? value, out int number)
    {
        var key = BookKey(value ?? "");
        if (BookNumbers.TryGetValue(key, out number)) return true;
        number = -1;
        if (key.Length < 3 || key.Skip(1).Any(char.IsDigit)) return false;
        var matches = Enumerable.Range(0, Books.Length)
            .Where(index => SearchBookKeys[index].StartsWith(key, StringComparison.Ordinal)).ToArray();
        if (matches.Length == 0 && key.Length >= 4)
            matches = Enumerable.Range(0, Books.Length).Where(index =>
            {
                var candidate = SearchBookKeys[index];
                // Never add, remove or change the number of a numbered book.
                return char.IsDigit(key[0]) == char.IsDigit(candidate[0])
                    && (!char.IsDigit(key[0]) || key[0] == candidate[0]) && WithinOneEdit(key, candidate);
            }).ToArray();
        if (matches.Length != 1) return false;
        number = matches[0];
        return true;
    }

    private static bool WithinOneEdit(string first, string second)
    {
        if (Math.Abs(first.Length - second.Length) > 1) return false;
        int left = 0, right = 0, edits = 0;
        while (left < first.Length && right < second.Length)
        {
            if (first[left] == second[right]) { left++; right++; continue; }
            if (++edits > 1) return false;
            if (first.Length == second.Length && left + 1 < first.Length
                && first[left] == second[right + 1] && first[left + 1] == second[right])
            { left += 2; right += 2; }
            else
            {
                if (first.Length >= second.Length) left++;
                if (second.Length >= first.Length) right++;
            }
        }
        return edits + first.Length - left + second.Length - right <= 1;
    }

    private static Dictionary<string, int> CreateBookNumbers()
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < Books.Length; i++)
            foreach (var alias in Abbreviations[i].Split('|').Prepend(Books[i])) result.Add(BookKey(alias), i);
        return result;
    }

    private static string BookKey(string value)
    {
        value = Normalize(value).Replace("ª", "").Replace("º", "").Trim();
        value = BookPrefixRegex().Replace(value, static m => m.Value switch
        { "i" or "primera" or "primero" => "1", "ii" or "segunda" or "segundo" => "2", _ => "3" });
        return string.Concat(value.Where(char.IsLetterOrDigit));
    }

    private static string Normalize(string value)
    {
        var isAscii = true;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] >= 128) { isAscii = false; break; }
        }
        if (isAscii) return value.ToLowerInvariant();
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) builder.Append(char.ToLowerInvariant(character));
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
