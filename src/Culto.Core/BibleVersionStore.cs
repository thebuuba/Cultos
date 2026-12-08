using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Culto.Core;

public sealed record BibleVersion(string Name, string FilePath);

public sealed class BibleVersionStore(string dataDirectory)
{
    private readonly string directory = Path.Combine(Path.GetFullPath(dataDirectory), "Biblias");
    public List<string> Warnings { get; } = [];

    public BibleVersion Add(BibleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var (name, path) = GetVersionPath(catalog);
        JsonFileStore.Save(path, catalog.Document);
        return new(name, path);
    }

    public BibleVersion Ensure(BibleCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var (name, path) = GetVersionPath(catalog);
        if (!File.Exists(path)) JsonFileStore.Save(path, catalog.Document);
        return new(name, path);
    }

    private (string Name, string Path) GetVersionPath(BibleCatalog catalog)
    {
        var name = catalog.Document.Name.Trim();
        if (name.Length == 0) throw new InvalidDataException("La versión de la Biblia necesita un nombre.");
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant())));
        return (name, Path.Combine(directory, key + ".json"));
    }

    public IReadOnlyList<BibleVersion> List()
    {
        Warnings.Clear();
        if (!Directory.Exists(directory)) return [];
        var versions = new List<BibleVersion>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var name = ReadVersionNameFast(path);
                versions.Add(new(name, path));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            { Warnings.Add(Path.GetFileName(path)); }
        }
        return versions.OrderBy(version => version.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private static string ReadVersionNameFast(string path)
    {
        try
        {
            if (TryReadHeader(path, out var name)) return name;
            throw new InvalidDataException("Versión sin datos.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            var backup = path + ".bak";
            if (File.Exists(backup))
            {
                try
                {
                    if (TryReadHeader(backup, out var backupName)) return backupName;
                }
                catch (JsonException) { }
            }
            throw new InvalidDataException("Versión sin datos.", ex);
        }
    }

    private static bool TryReadHeader(string path, out string name)
    {
        name = "";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        var buffer = new byte[16384];
        var bytesRead = stream.Read(buffer, 0, buffer.Length);
        var isFinalBlock = bytesRead < buffer.Length;
        var state = new JsonReaderState();
        var consumed = 0;
        var validLength = bytesRead;

        string? foundName = null;
        var hasVerses = false;
        var depth = 0;
        var inVersesArray = false;
        var versesDepth = -1;

        while (true)
        {
            var span = buffer.AsSpan(consumed, validLength - consumed);
            var reader = new Utf8JsonReader(span, isFinalBlock, state);
            var progress = false;

            while (reader.Read())
            {
                progress = true;
                var token = reader.TokenType;
                if (token == JsonTokenType.StartObject)
                {
                    if (inVersesArray && depth == versesDepth)
                    {
                        hasVerses = true;
                        inVersesArray = false;
                        if (!string.IsNullOrWhiteSpace(foundName))
                        {
                            name = foundName;
                            return true;
                        }
                    }
                    depth++;
                }
                else if (token == JsonTokenType.EndObject)
                {
                    depth--;
                }
                else if (token == JsonTokenType.StartArray)
                {
                    depth++;
                }
                else if (token == JsonTokenType.EndArray)
                {
                    if (inVersesArray && depth == versesDepth) inVersesArray = false;
                    depth--;
                }
                else if (depth == 1 && token == JsonTokenType.PropertyName)
                {
                    if (reader.ValueTextEquals("name"u8) || reader.ValueTextEquals("Name"u8))
                    {
                        if (!reader.Read()) break;
                        if (reader.TokenType == JsonTokenType.String)
                        {
                            foundName = reader.GetString();
                            if (hasVerses && !string.IsNullOrWhiteSpace(foundName))
                            {
                                name = foundName;
                                return true;
                            }
                        }
                    }
                    else if (reader.ValueTextEquals("verses"u8) || reader.ValueTextEquals("Verses"u8))
                    {
                        if (!reader.Read()) break;
                        if (reader.TokenType == JsonTokenType.StartArray)
                        {
                            depth++;
                            inVersesArray = true;
                            versesDepth = depth;
                        }
                    }
                    else
                    {
                        if (!reader.TrySkip()) break;
                    }
                }
            }

            consumed += (int)reader.BytesConsumed;
            state = reader.CurrentState;

            if (isFinalBlock) break;

            var remaining = validLength - consumed;
            if (remaining > 0) Buffer.BlockCopy(buffer, consumed, buffer, 0, remaining);
            if (!progress && remaining == buffer.Length)
            {
                var bigger = new byte[buffer.Length * 2];
                Buffer.BlockCopy(buffer, 0, bigger, 0, remaining);
                buffer = bigger;
            }
            consumed = 0;
            var more = stream.Read(buffer, remaining, buffer.Length - remaining);
            validLength = remaining + more;
            isFinalBlock = more == 0;
        }

        if (hasVerses && !string.IsNullOrWhiteSpace(foundName))
        {
            name = foundName;
            return true;
        }
        return false;
    }

    public BibleCatalog Load(BibleVersion version)
    {
        var document = JsonFileStore.Load<BibleDocument>(version.FilePath)
            ?? throw new FileNotFoundException("No se encuentra esta versión de la Biblia.");
        return new BibleCatalog(document);
    }
}
