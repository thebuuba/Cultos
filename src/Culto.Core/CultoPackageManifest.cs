using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Culto.Core;

public static class CultoPackageKind
{
    public const string LogoWeb = "logo-web";
    public const string TransitionWeb = "transition-web";
    public const string TransitionStinger = "transition-stinger";
    public const string TransitionLuma = "transition-luma";
    public const string TransitionPreset = "transition-preset";
    public const string NativeExtension = "native-dll";

    public static bool IsValid(string? kind) => kind is LogoWeb or TransitionWeb or TransitionStinger
        or TransitionLuma or TransitionPreset or NativeExtension;

    public static string SubfolderFor(string kind) => kind switch
    {
        LogoWeb => "Logos",
        TransitionWeb or TransitionStinger or TransitionLuma or TransitionPreset => "Transiciones",
        NativeExtension => "Extensiones",
        _ => "Otros"
    };

    public static string DisplayLabel(string? kind) => kind switch
    {
        LogoWeb => "Logo animado HTML",
        TransitionWeb => "Transición HTML",
        TransitionStinger => "Transición Stinger (Video)",
        TransitionLuma => "Máscara Luma Wipe",
        TransitionPreset => "Preset de transición",
        NativeExtension => "Extensión nativa WPF",
        _ => "Paquete"
    };
}

public sealed record CultoPackageThemeOption
{
    public string Id { get; init; } = "default";
    public string Label { get; init; } = "Predeterminado";
}

public sealed record CultoPackageOptionDefinition
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>"bool", "text", "choice", or "audio".</summary>
    public string Type { get; init; } = "text";
    public string DefaultValue { get; init; } = "";
    public string Description { get; init; } = "";
    public bool ReplaysEntrance { get; init; } = false;
    public List<CultoPackageThemeOption> Choices { get; init; } = [];
}

public sealed record CultoPackageManifest
{
    public int SchemaVersion { get; init; } = 1;
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Kind { get; init; } = CultoPackageKind.LogoWeb;
    public string Version { get; init; } = "1.0.0";
    public string Author { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>Primary or Varied (for logo-web packages).</summary>
    public string Catalog { get; init; } = "Primary";

    /// <summary>Relative entry file inside the package (e.g. index.html, stinger.webm, mask.png, MyPack.dll).</summary>
    public string Entry { get; init; } = "";

    /// <summary>Optional relative bundled audio files (MP3/WAV) played natively via CultoPro's Cathedral audio engine.</summary>
    public string? FullAudio { get; init; }
    public string? LogoOnlyAudio { get; init; }

    public string? TransitionLabel { get; init; }
    public bool SupportsChurchText { get; init; } = true;
    public bool SupportsCustomSymbol { get; init; } = true;
    public bool SupportsPhraseOnce { get; init; } = false;
    public int DefaultEntranceMilliseconds { get; init; } = 2400;
    public int FullPhraseEntranceMilliseconds { get; init; } = 0;
    public int DefaultExitMilliseconds { get; init; } = 1150;

    /// <summary>Normalized 0..1 window during which the outgoing scene fades out behind an entering transparent logo.</summary>
    public double OutgoingFadeStart { get; init; } = 0.28;
    public double OutgoingFadeEnd { get; init; } = 0.50;

    /// <summary>Normalized 0..1 window during which the incoming scene reveals behind an exiting transparent logo.</summary>
    public double IncomingRevealStart { get; init; } = 0.14;
    public double IncomingRevealEnd { get; init; } = 0.56;

    /// <summary>Optional themes shown as selector pills for web packages.</summary>
    public List<CultoPackageThemeOption> Themes { get; init; } = [];

    /// <summary>Optional declarative adaptable controls (bool/text/choice/audio) rendered in LogoSettingsDialog.</summary>
    public List<CultoPackageOptionDefinition> Options { get; init; } = [];

    /// <summary>Transition-specific defaults (cut point 15..85%, duration ms, matte mode).</summary>
    public int CutPointPercent { get; init; } = 50;
    public int DurationMilliseconds { get; init; } = 1000;
    public string MatteMode { get; init; } = "Auto";
    public double LumaSoftness { get; init; } = 0.25;
    public TransitionPreset? Preset { get; init; }

    public CultoPackageManifest Normalize()
    {
        var cleanId = SanitizeId(Id);
        var cleanName = (Name ?? "").Trim();
        if (cleanName.Length == 0) cleanName = cleanId;
        var cleanEntry = (Entry ?? "").Trim().Replace('\\', '/');
        static string? CleanRelFile(string? p)
        {
            var s = (p ?? "").Trim().Replace('\\', '/');
            return string.IsNullOrWhiteSpace(s) || Path.IsPathRooted(s) || s.Contains("..", StringComparison.Ordinal) ? null : s;
        }
        return this with
        {
            SchemaVersion = Math.Max(1, SchemaVersion),
            Id = cleanId,
            Name = cleanName.Length > 80 ? cleanName[..80] : cleanName,
            Kind = CultoPackageKind.IsValid(Kind) ? Kind : CultoPackageKind.LogoWeb,
            Version = string.IsNullOrWhiteSpace(Version) ? "1.0.0" : Version.Trim(),
            Author = (Author ?? "").Trim(),
            Description = (Description ?? "").Trim(),
            Catalog = string.Equals(Catalog, "Varied", StringComparison.OrdinalIgnoreCase) ? "Varied" : "Primary",
            Entry = cleanEntry,
            FullAudio = CleanRelFile(FullAudio),
            LogoOnlyAudio = CleanRelFile(LogoOnlyAudio),
            TransitionLabel = string.IsNullOrWhiteSpace(TransitionLabel) ? null : TransitionLabel.Trim(),
            DefaultEntranceMilliseconds = Math.Clamp(DefaultEntranceMilliseconds, 800, 5000),
            FullPhraseEntranceMilliseconds = FullPhraseEntranceMilliseconds <= 0 ? 0 : Math.Clamp(FullPhraseEntranceMilliseconds, 1200, 12000),
            DefaultExitMilliseconds = Math.Clamp(DefaultExitMilliseconds, 400, 3000),
            OutgoingFadeStart = Math.Clamp(OutgoingFadeStart, 0.0, 0.95),
            OutgoingFadeEnd = Math.Clamp(Math.Max(OutgoingFadeStart + 0.05, OutgoingFadeEnd), 0.05, 1.0),
            IncomingRevealStart = Math.Clamp(IncomingRevealStart, 0.0, 0.95),
            IncomingRevealEnd = Math.Clamp(Math.Max(IncomingRevealStart + 0.05, IncomingRevealEnd), 0.05, 1.0),
            CutPointPercent = Math.Clamp(CutPointPercent, 15, 85),
            DurationMilliseconds = Math.Clamp(DurationMilliseconds, 150, 4000),
            MatteMode = MatteMode is "Auto" or "LumaBlack" or "Alpha" ? MatteMode : "Auto",
            LumaSoftness = double.IsFinite(LumaSoftness) ? Math.Clamp(LumaSoftness, 0.0, 1.0) : 0.25,
            Themes = (Themes ?? [])
                .Where(t => !string.IsNullOrWhiteSpace(t.Id))
                .Select(t => new CultoPackageThemeOption
                {
                    Id = t.Id.Trim(),
                    Label = string.IsNullOrWhiteSpace(t.Label) ? t.Id.Trim() : t.Label.Trim()
                })
                .ToList(),
            Options = (Options ?? [])
                .Where(o => !string.IsNullOrWhiteSpace(o.Key))
                .Select(o => new CultoPackageOptionDefinition
                {
                    Key = o.Key.Trim(),
                    Label = string.IsNullOrWhiteSpace(o.Label) ? o.Key.Trim() : o.Label.Trim(),
                    Type = o.Type?.Trim().ToLowerInvariant() is "bool" or "text" or "choice" or "audio"
                        ? o.Type.Trim().ToLowerInvariant()
                        : "text",
                    DefaultValue = (o.DefaultValue ?? "").Trim(),
                    Description = (o.Description ?? "").Trim(),
                    ReplaysEntrance = o.ReplaysEntrance,
                    Choices = (o.Choices ?? [])
                        .Where(c => !string.IsNullOrWhiteSpace(c.Id))
                        .Select(c => new CultoPackageThemeOption
                        {
                            Id = c.Id.Trim(),
                            Label = string.IsNullOrWhiteSpace(c.Label) ? c.Id.Trim() : c.Label.Trim()
                        })
                        .ToList()
                })
                .ToList()
        };
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || !Regex.IsMatch(Id, "^[a-zA-Z0-9][a-zA-Z0-9._-]{1,63}$"))
            throw new InvalidDataException("El identificador del paquete (id) es inválido. Usa letras, números, guiones o puntos (2 a 64 caracteres).");
        if (string.IsNullOrWhiteSpace(Name))
            throw new InvalidDataException("El paquete debe incluir un nombre.");
        if (!CultoPackageKind.IsValid(Kind))
            throw new InvalidDataException($"Tipo de paquete no admitido: {Kind}");
        if (Kind != CultoPackageKind.TransitionPreset)
        {
            if (string.IsNullOrWhiteSpace(Entry) || Path.IsPathRooted(Entry) || Entry.Contains("..", StringComparison.Ordinal))
                throw new InvalidDataException("El archivo de entrada (entry) del paquete es inválido.");
        }
        else if (Preset is null)
        {
            throw new InvalidDataException("El paquete de preset debe incluir un objeto 'preset'.");
        }
    }

    public static string SanitizeId(string? raw)
    {
        var cleaned = Regex.Replace((raw ?? "").Trim(), @"[^a-zA-Z0-9._-]+", "-").Trim('-');
        if (cleaned.Length < 2) cleaned = "paquete-" + Guid.NewGuid().ToString("N")[..6];
        return cleaned.Length > 64 ? cleaned[..64] : cleaned;
    }
}

public static class CultoPackageArchive
{
    public const string ManifestFileName = "manifest.json";
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static CultoPackageManifest ReadManifestFromFile(string manifestPath)
    {
        var json = File.ReadAllText(manifestPath);
        var manifest = JsonSerializer.Deserialize<CultoPackageManifest>(json, JsonOptions)
            ?? throw new InvalidDataException("No se pudo leer manifest.json.");
        manifest = manifest.Normalize();
        manifest.Validate();
        return manifest;
    }

    private const int MaxArchiveEntries = 500;
    private const long MaxManifestBytes = 2L * 1024 * 1024;
    private const long MaxSingleEntryBytes = 100L * 1024 * 1024;
    private const long MaxTotalUncompressedBytes = 250L * 1024 * 1024;
    private const long MaxCompressionRatio = 100;
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static CultoPackageManifest ReadManifestFromZip(string archivePath)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        var entry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName.Replace('\\', '/'), ManifestFileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("El archivo .cultopack no contiene manifest.json en la raíz.");
        if (entry.Length > MaxManifestBytes)
            throw new InvalidDataException("El archivo manifest.json excede el tamaño máximo permitido.");
        using var stream = entry.Open();
        using var bounded = new MemoryStream();
        CopyBounded(stream, bounded, MaxManifestBytes, entry.FullName);
        bounded.Position = 0;
        var manifest = JsonSerializer.Deserialize<CultoPackageManifest>(bounded, JsonOptions)
            ?? throw new InvalidDataException("manifest.json está vacío o dañado.");
        manifest = manifest.Normalize();
        manifest.Validate();
        return manifest;
    }

    public static string InstallFromZip(string archivePath, string packagesRootDirectory, out CultoPackageManifest manifest)
    {
        manifest = ReadManifestFromZip(archivePath);
        var sub = CultoPackageKind.SubfolderFor(manifest.Kind);
        var destDir = Path.Combine(packagesRootDirectory, sub, manifest.Id);
        var stagingDir = Path.Combine(packagesRootDirectory, ".staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDir);
        try
        {
            ExtractZipSafely(archivePath, stagingDir);
            if (manifest.Kind != CultoPackageKind.TransitionPreset)
            {
                var expectedEntry = Path.GetFullPath(Path.Combine(stagingDir, manifest.Entry.Replace('/', Path.DirectorySeparatorChar)));
                if (!expectedEntry.StartsWith(Path.GetFullPath(stagingDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(expectedEntry))
                {
                    throw new InvalidDataException($"El paquete no contiene su archivo principal: {manifest.Entry}");
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destDir)!);
            if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true);
            Directory.Move(stagingDir, destDir);
            return destDir;
        }
        catch
        {
            try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true); } catch { }
            throw;
        }
    }

    public static void CreatePackageZip(string sourceDirectory, string outputCultopackPath)
    {
        var manifestPath = Path.Combine(sourceDirectory, ManifestFileName);
        if (!File.Exists(manifestPath))
            throw new FileNotFoundException("Falta manifest.json en la carpeta del paquete.", manifestPath);
        _ = ReadManifestFromFile(manifestPath);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputCultopackPath))!);
        if (File.Exists(outputCultopackPath)) File.Delete(outputCultopackPath);
        ZipFile.CreateFromDirectory(sourceDirectory, outputCultopackPath, CompressionLevel.Optimal, includeBaseDirectory: false);
    }

    public static void CreateBackupZip(string packagesRootDirectory, string outputBackupPath)
    {
        Directory.CreateDirectory(packagesRootDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputBackupPath))!);
        if (File.Exists(outputBackupPath)) File.Delete(outputBackupPath);
        using var zip = ZipFile.Open(outputBackupPath, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(packagesRootDirectory, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(packagesRootDirectory, file).Replace('\\', '/');
            if (rel.StartsWith(".staging-", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith(".shadow", StringComparison.OrdinalIgnoreCase))
                continue;
            zip.CreateEntryFromFile(file, rel, CompressionLevel.Optimal);
        }
    }

    public static int RestoreBackupZip(string backupZipPath, string packagesRootDirectory)
    {
        Directory.CreateDirectory(packagesRootDirectory);
        return ExtractZipSafely(backupZipPath, packagesRootDirectory);
    }

    public static int ExtractZipSafely(string archivePath, string destinationDirectory)
    {
        var fullRoot = Path.GetFullPath(destinationDirectory);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar)) fullRoot += Path.DirectorySeparatorChar;
        int filesExtracted = 0;
        long totalWritten = 0;

        using var zip = ZipFile.OpenRead(archivePath);
        if (zip.Entries.Count > MaxArchiveEntries)
            throw new InvalidDataException($"El paquete contiene demasiados archivos ({zip.Entries.Count} > {MaxArchiveEntries}).");

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry
            foreach (var segment in entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                var stem = Path.GetFileNameWithoutExtension(segment);
                if (ReservedWindowsNames.Contains(segment) || ReservedWindowsNames.Contains(stem))
                    throw new InvalidDataException($"Nombre reservado no permitido en el archivo comprimido: {entry.FullName}");
            }
            if (entry.Length > MaxSingleEntryBytes)
                throw new InvalidDataException($"Archivo demasiado grande en el paquete: {entry.FullName}");
            if (entry.CompressedLength > 0 && entry.Length > 1024 * 1024 && entry.Length / entry.CompressedLength > MaxCompressionRatio)
                throw new InvalidDataException($"Relación de compresión sospechosa en el paquete: {entry.FullName}");

            var targetPath = Path.GetFullPath(Path.Combine(fullRoot, entry.FullName));
            if (!targetPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Ruta insegura dentro del archivo comprimido: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            long remainingTotal = MaxTotalUncompressedBytes - totalWritten;
            long maxAllowed = Math.Min(MaxSingleEntryBytes, remainingTotal);
            using (var input = entry.Open())
            using (var output = File.Create(targetPath))
            {
                totalWritten += CopyBounded(input, output, maxAllowed, entry.FullName);
            }
            filesExtracted++;
        }
        return filesExtracted;
    }

    private static long CopyBounded(Stream input, Stream output, long maxBytes, string entryName)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new InvalidDataException($"El contenido descomprimido supera el límite de seguridad: {entryName}");
            output.Write(buffer, 0, read);
        }
        return total;
    }
}
