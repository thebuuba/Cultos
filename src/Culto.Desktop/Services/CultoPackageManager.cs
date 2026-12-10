using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Culto.Core;
using Culto.Desktop.Projection;
using Culto.Extensibility;

namespace Culto.Desktop.Services;

public sealed record InstalledPackageInfo(
    string Id,
    string Name,
    string Kind,
    string Version,
    string Author,
    string Description,
    string InstallPath,
    bool IsBuiltInOrAppBundled,
    CultoPackageManifest? Manifest = null);

public sealed record PackageImportResult(
    InstalledPackageInfo Package,
    TransitionPreset? GeneratedTransitionPreset = null);

/// <summary>
/// Discovers, loads, installs, removes, and backs up CultoPro user packages (.cultopack)
/// and native WPF extension packs (.dll) from %LocalAppData%\CultoStudio\Paquetes.
/// </summary>
public sealed class CultoPackageManager
{
    private static readonly Lazy<CultoPackageManager> SharedInstance = new(() =>
    {
        var mgr = new CultoPackageManager();
        mgr.ReloadAll();
        return mgr;
    });

    public static CultoPackageManager Instance => SharedInstance.Value;

    public static readonly AnimatedLogoStyleDescriptor BuiltInCleanFadeDescriptor = new(
        Id: LogoPlaybackOptions.BuiltInCleanFadeStyle,
        DisplayName: "Aparición Elegante (Base)",
        TransitionLabel: "Logo animado",
        Catalog: LogoCatalogGroup.Primary,
        SupportsChurchText: true,
        SupportsCustomSymbol: true,
        SupportsGlowAndImpact: false,
        DefaultEntranceMilliseconds: 2200,
        DefaultExitMilliseconds: 1050,
        SourcePackId: null,
        IsWebPack: false,
        Description: "Estilo base limpio con tu propio PNG y el nombre de tu iglesia.");

    private sealed class LoadedNativePack
    {
        public required ICultoExtensionPack Pack { get; init; }
        public required string SourcePath { get; init; }
        public required bool IsAppBundled { get; init; }
        public CultoPackageManifest? Manifest { get; init; }
    }

    private sealed class LoadedWebLogoPack
    {
        public required CultoPackageManifest Manifest { get; init; }
        public required AnimatedLogoStyleDescriptor Descriptor { get; init; }
        public required string DirectoryPath { get; init; }
        public required string EntryHtmlPath { get; init; }
    }

    private sealed class ExtensionLoadContext(string shadowDirectory) : AssemblyLoadContext(isCollectible: false)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Share host assemblies (Culto.Core, Culto.Extensibility, WPF, etc.) with default context
            var existing = Default.Assemblies.FirstOrDefault(a =>
                string.Equals(a.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return existing;

            var candidate = Path.Combine(shadowDirectory, (assemblyName.Name ?? "") + ".dll");
            return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
        }
    }

    private readonly object _gate = new();
    private readonly List<LoadedNativePack> _nativePacks = [];
    private readonly List<LoadedWebLogoPack> _webLogoPacks = [];
    private readonly List<InstalledPackageInfo> _installed = [];
    private readonly List<string> _loadWarnings = [];
    private readonly HashSet<string> _hiddenLogoStyles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hiddenTransitionKinds = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _shadowRoot = Path.Combine(Path.GetTempPath(), "CultoStudio-ExtShadow", Environment.ProcessId.ToString());

    private sealed class PackagePreferencesData
    {
        public List<string> HiddenLogoStyles { get; set; } = [];
        public List<string> HiddenTransitionKinds { get; set; } = [];
    }

    private string PreferencesFilePath => Path.Combine(PackagesRootDirectory, "preferencias.json");

    public event Action? PackagesChanged;

    public string PackagesRootDirectory
    {
        get
        {
            var explicitDir = Environment.GetEnvironmentVariable("CULTO_PACKAGES_DIR");
            if (!string.IsNullOrWhiteSpace(explicitDir))
                return Path.GetFullPath(explicitDir);

            var dataDir = Environment.GetEnvironmentVariable("CULTO_DATA_DIR")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CultoStudio");
            return Path.GetFullPath(Path.Combine(dataDir, "Paquetes"));
        }
    }

    public string LogosDirectory => Path.Combine(PackagesRootDirectory, "Logos");
    public string TransitionsDirectory => Path.Combine(PackagesRootDirectory, "Transiciones");
    public string ExtensionsDirectory => Path.Combine(PackagesRootDirectory, "Extensiones");

    public IReadOnlyList<InstalledPackageInfo> InstalledPackages
    {
        get { lock (_gate) return _installed.ToArray(); }
    }

    public IReadOnlyList<string> LoadWarnings
    {
        get { lock (_gate) return _loadWarnings.ToArray(); }
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(PackagesRootDirectory);
        Directory.CreateDirectory(LogosDirectory);
        Directory.CreateDirectory(TransitionsDirectory);
        Directory.CreateDirectory(ExtensionsDirectory);
    }

    public void ReloadAll()
    {
        EnsureDirectories();
        var newNative = new List<LoadedNativePack>();
        var newWebLogos = new List<LoadedWebLogoPack>();
        var newInstalled = new List<InstalledPackageInfo>();
        var newWarnings = new List<string>();
        var seenPackIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Scan native extension packs (.dll) in %LocalAppData%\CultoStudio\Paquetes\Extensiones
        //    and optional app-local Extensiones\ directory.
        foreach (var (dir, appBundled) in new[]
        {
            (ExtensionsDirectory, false),
            (Path.Combine(AppContext.BaseDirectory, "Extensiones"), true)
        })
        {
            if (!Directory.Exists(dir)) continue;

            // Subfolder packages with manifest.json
            foreach (var subDir in Directory.EnumerateDirectories(dir))
            {
                var manifestPath = Path.Combine(subDir, CultoPackageArchive.ManifestFileName);
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        var manifest = CultoPackageArchive.ReadManifestFromFile(manifestPath);
                        if (manifest.Kind != CultoPackageKind.NativeExtension) continue;
                        if (!seenPackIds.Add(manifest.Id)) continue;
                        var dllPath = Path.GetFullPath(Path.Combine(subDir, manifest.Entry.Replace('/', Path.DirectorySeparatorChar)));
                        LoadNativeDll(dllPath, subDir, appBundled, manifest, newNative, newInstalled, newWarnings);
                    }
                    catch (Exception ex)
                    {
                        newWarnings.Add($"No se pudo cargar extensión '{Path.GetFileName(subDir)}': {ex.Message}");
                    }
                }
                else
                {
                    foreach (var dll in Directory.EnumerateFiles(subDir, "*.dll"))
                    {
                        if (!TryLoadLooseNativeDll(dll, subDir, appBundled, seenPackIds, newNative, newInstalled, newWarnings))
                            continue;
                    }
                }
            }

            // Loose .dll directly inside Extensiones\
            foreach (var dll in Directory.EnumerateFiles(dir, "*.dll"))
                TryLoadLooseNativeDll(dll, dll, appBundled, seenPackIds, newNative, newInstalled, newWarnings);
        }

        // 2. Scan open web animated logo packs in Paquetes\Logos\
        if (Directory.Exists(LogosDirectory))
        {
            foreach (var subDir in Directory.EnumerateDirectories(LogosDirectory))
            {
                var manifestPath = Path.Combine(subDir, CultoPackageArchive.ManifestFileName);
                if (!File.Exists(manifestPath)) continue;
                try
                {
                    var manifest = CultoPackageArchive.ReadManifestFromFile(manifestPath);
                    if (manifest.Kind != CultoPackageKind.LogoWeb) continue;
                    var entryPath = Path.GetFullPath(Path.Combine(subDir, manifest.Entry.Replace('/', Path.DirectorySeparatorChar)));
                    if (!File.Exists(entryPath))
                    {
                        newWarnings.Add($"Paquete '{manifest.Name}': falta '{manifest.Entry}'.");
                        continue;
                    }
                    var styleId = LogoPlaybackOptions.WebStylePrefix + manifest.Id;
                    var catalog = string.Equals(manifest.Catalog, "Varied", StringComparison.OrdinalIgnoreCase)
                        ? LogoCatalogGroup.Varied
                        : LogoCatalogGroup.Primary;
                    var desc = new AnimatedLogoStyleDescriptor(
                        Id: styleId,
                        DisplayName: manifest.Name,
                        TransitionLabel: manifest.TransitionLabel ?? manifest.Name,
                        Catalog: catalog,
                        SupportsChurchText: manifest.SupportsChurchText,
                        SupportsCustomSymbol: manifest.SupportsCustomSymbol,
                        SupportsGlowAndImpact: false,
                        DefaultEntranceMilliseconds: manifest.DefaultEntranceMilliseconds,
                        DefaultExitMilliseconds: manifest.DefaultExitMilliseconds,
                        SourcePackId: manifest.Id,
                        IsWebPack: true,
                        Description: manifest.Description);
                    newWebLogos.Add(new LoadedWebLogoPack
                    {
                        Manifest = manifest,
                        Descriptor = desc,
                        DirectoryPath = subDir,
                        EntryHtmlPath = entryPath
                    });
                    newInstalled.Add(new InstalledPackageInfo(
                        manifest.Id, manifest.Name, manifest.Kind, manifest.Version, manifest.Author,
                        manifest.Description, subDir, false, manifest));
                }
                catch (Exception ex)
                {
                    newWarnings.Add($"Paquete logo '{Path.GetFileName(subDir)}': {ex.Message}");
                }
            }
        }

        // 3. Scan transition packs in Paquetes\Transiciones\
        if (Directory.Exists(TransitionsDirectory))
        {
            foreach (var subDir in Directory.EnumerateDirectories(TransitionsDirectory))
            {
                var manifestPath = Path.Combine(subDir, CultoPackageArchive.ManifestFileName);
                if (!File.Exists(manifestPath)) continue;
                try
                {
                    var manifest = CultoPackageArchive.ReadManifestFromFile(manifestPath);
                    newInstalled.Add(new InstalledPackageInfo(
                        manifest.Id, manifest.Name, manifest.Kind, manifest.Version, manifest.Author,
                        manifest.Description, subDir, false, manifest));
                }
                catch (Exception ex)
                {
                    newWarnings.Add($"Paquete transición '{Path.GetFileName(subDir)}': {ex.Message}");
                }
            }
        }

        var loadedPrefs = LoadPreferencesUnsafe();
        lock (_gate)
        {
            _nativePacks.Clear();
            _nativePacks.AddRange(newNative);
            _webLogoPacks.Clear();
            _webLogoPacks.AddRange(newWebLogos);
            _installed.Clear();
            _installed.AddRange(newInstalled);
            _loadWarnings.Clear();
            _loadWarnings.AddRange(newWarnings);
            _hiddenLogoStyles.Clear();
            foreach (var id in loadedPrefs.HiddenLogoStyles)
                if (!string.IsNullOrWhiteSpace(id)) _hiddenLogoStyles.Add(id.Trim());
            _hiddenTransitionKinds.Clear();
            foreach (var kind in loadedPrefs.HiddenTransitionKinds)
                if (!string.IsNullOrWhiteSpace(kind)
                    && !string.Equals(kind, "Cut", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(kind, "Dissolve", StringComparison.OrdinalIgnoreCase))
                    _hiddenTransitionKinds.Add(kind.Trim());
        }

        // Wire Culto.Core resolvers so labels & entrance durations resolve dynamically without hardcoded private styles
        TransitionResolver.AnimatedLogoLabelResolver = styleId => FindLogoStyle(styleId)?.TransitionLabel;
        LogoPlaybackOptions.EffectiveEntranceResolver = GetEffectiveEntranceMilliseconds;

        PackagesChanged?.Invoke();
    }

    private PackagePreferencesData LoadPreferencesUnsafe()
    {
        try
        {
            if (!File.Exists(PreferencesFilePath)) return new PackagePreferencesData();
            var json = File.ReadAllText(PreferencesFilePath);
            var data = JsonSerializer.Deserialize<PackagePreferencesData>(json, CultoPackageArchive.JsonOptions);
            return data ?? new PackagePreferencesData();
        }
        catch
        {
            return new PackagePreferencesData();
        }
    }

    private void SavePreferencesLocked()
    {
        try
        {
            EnsureDirectories();
            var data = new PackagePreferencesData
            {
                HiddenLogoStyles = _hiddenLogoStyles.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList(),
                HiddenTransitionKinds = _hiddenTransitionKinds.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList()
            };
            var json = JsonSerializer.Serialize(data, CultoPackageArchive.JsonOptions);
            var target = PreferencesFilePath;
            var tmp = target + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, target, overwrite: true);
        }
        catch { }
    }

    private bool TryLoadLooseNativeDll(
        string dllPath,
        string installRoot,
        bool appBundled,
        HashSet<string> seenPackIds,
        List<LoadedNativePack> destPacks,
        List<InstalledPackageInfo> destInstalled,
        List<string> warnings)
    {
        var name = Path.GetFileNameWithoutExtension(dllPath);
        if (name.StartsWith("Culto.Core", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Culto.Extensibility", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            int before = destPacks.Count;
            LoadNativeDll(dllPath, installRoot, appBundled, null, destPacks, destInstalled, warnings, seenPackIds);
            return destPacks.Count > before;
        }
        catch (Exception ex)
        {
            warnings.Add($"Extensión '{Path.GetFileName(dllPath)}': {ex.Message}");
            return false;
        }
    }

    private void LoadNativeDll(
        string dllPath,
        string installRoot,
        bool appBundled,
        CultoPackageManifest? manifest,
        List<LoadedNativePack> destPacks,
        List<InstalledPackageInfo> destInstalled,
        List<string> warnings,
        HashSet<string>? seenPackIds = null)
    {
        if (!File.Exists(dllPath))
        {
            warnings.Add($"No se encontró la biblioteca: {dllPath}");
            return;
        }

        // Shadow copy into a per-load temp folder so updating the DLL on disk NEVER fails with a Windows file lock!
        var shadowDir = Path.Combine(_shadowRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(shadowDir);
        var sourceDir = Path.GetDirectoryName(dllPath)!;
        var shadowDll = Path.Combine(shadowDir, Path.GetFileName(dllPath));
        File.Copy(dllPath, shadowDll, overwrite: true);
        // Copy sibling companion DLLs if this is a subfolder package
        if (Directory.Exists(installRoot))
        {
            foreach (var sibling in Directory.EnumerateFiles(sourceDir, "*.dll"))
            {
                if (string.Equals(sibling, dllPath, StringComparison.OrdinalIgnoreCase)) continue;
                var target = Path.Combine(shadowDir, Path.GetFileName(sibling));
                if (!File.Exists(target)) File.Copy(sibling, target, overwrite: false);
            }
        }

        var alc = new ExtensionLoadContext(shadowDir);
        var asm = alc.LoadFromAssemblyPath(shadowDll);
        var packTypes = asm.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface && typeof(ICultoExtensionPack).IsAssignableFrom(t))
            .ToArray();

        foreach (var type in packTypes)
        {
            if (Activator.CreateInstance(type) is not ICultoExtensionPack pack) continue;
            if (seenPackIds is not null && !seenPackIds.Add(pack.PackId)) continue;
            destPacks.Add(new LoadedNativePack
            {
                Pack = pack,
                SourcePath = installRoot,
                IsAppBundled = appBundled,
                Manifest = manifest
            });
            destInstalled.Add(new InstalledPackageInfo(
                Id: manifest?.Id ?? pack.PackId,
                Name: manifest?.Name ?? pack.DisplayName,
                Kind: CultoPackageKind.NativeExtension,
                Version: manifest?.Version ?? pack.Version,
                Author: manifest?.Author ?? pack.Author,
                Description: manifest?.Description ?? $"Extensión nativa ({pack.AnimatedLogos?.Styles.Count ?? 0} estilos)",
                InstallPath: installRoot,
                IsBuiltInOrAppBundled: appBundled,
                Manifest: manifest));
        }
    }

    public IReadOnlyList<AnimatedLogoStyleDescriptor> GetLogoStyles(LogoCatalogGroup catalog, bool includeHidden = false)
    {
        var result = new List<AnimatedLogoStyleDescriptor>();
        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is not { } ext) continue;
                foreach (var st in ext.Styles)
                {
                    if (st.Catalog == catalog && (includeHidden || !_hiddenLogoStyles.Contains(st.Id)))
                        result.Add(st);
                }
            }
            foreach (var wp in _webLogoPacks)
            {
                if (wp.Descriptor.Catalog == catalog && (includeHidden || !_hiddenLogoStyles.Contains(wp.Descriptor.Id)))
                    result.Add(wp.Descriptor);
            }
            // Built-in generic style is available in Primary (and as guaranteed fallback if filtering leaves 0)
            bool builtInHidden = !includeHidden && _hiddenLogoStyles.Contains(BuiltInCleanFadeDescriptor.Id);
            if ((catalog == LogoCatalogGroup.Primary && !builtInHidden) || result.Count == 0)
                result.Add(BuiltInCleanFadeDescriptor);
        }
        return result;
    }

    public int HiddenLogoStyleCount
    {
        get { lock (_gate) return _hiddenLogoStyles.Count; }
    }

    public int GetHiddenLogoStyleCount(LogoCatalogGroup catalog)
    {
        var all = GetLogoStyles(catalog, includeHidden: true);
        lock (_gate)
        {
            return all.Count(s => _hiddenLogoStyles.Contains(s.Id));
        }
    }

    public bool IsLogoStyleHidden(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return false;
        lock (_gate) return _hiddenLogoStyles.Contains(styleId.Trim());
    }

    public bool HideLogoStyle(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return false;
        var clean = styleId.Trim();
        lock (_gate)
        {
            if (!_hiddenLogoStyles.Add(clean)) return false;
            SavePreferencesLocked();
        }
        PackagesChanged?.Invoke();
        return true;
    }

    public int UnhideAllLogoStyles()
    {
        int count;
        lock (_gate)
        {
            count = _hiddenLogoStyles.Count;
            if (count == 0) return 0;
            _hiddenLogoStyles.Clear();
            SavePreferencesLocked();
        }
        PackagesChanged?.Invoke();
        return count;
    }

    public int HiddenTransitionKindCount
    {
        get { lock (_gate) return _hiddenTransitionKinds.Count; }
    }

    public bool IsTransitionKindHidden(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return false;
        lock (_gate) return _hiddenTransitionKinds.Contains(kind.Trim());
    }

    public bool HideTransitionKind(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind)) return false;
        var clean = kind.Trim();
        if (string.Equals(clean, "Cut", StringComparison.OrdinalIgnoreCase)
            || string.Equals(clean, "Dissolve", StringComparison.OrdinalIgnoreCase))
            return false;
        lock (_gate)
        {
            if (!_hiddenTransitionKinds.Add(clean)) return false;
            SavePreferencesLocked();
        }
        PackagesChanged?.Invoke();
        return true;
    }

    public int UnhideAllTransitionKinds()
    {
        int count;
        lock (_gate)
        {
            count = _hiddenTransitionKinds.Count;
            if (count == 0) return 0;
            _hiddenTransitionKinds.Clear();
            SavePreferencesLocked();
        }
        PackagesChanged?.Invoke();
        return count;
    }

    public bool IsStandaloneRemovableLogoPack(AnimatedLogoStyleDescriptor? desc)
    {
        if (desc is null || string.IsNullOrWhiteSpace(desc.SourcePackId)) return false;
        lock (_gate)
        {
            var pkg = _installed.FirstOrDefault(p => string.Equals(p.Id, desc.SourcePackId, StringComparison.OrdinalIgnoreCase));
            if (pkg is null || pkg.IsBuiltInOrAppBundled) return false;
            int styleCount = 0;
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is not { } ext) continue;
                styleCount += ext.Styles.Count(s => string.Equals(s.SourcePackId, desc.SourcePackId, StringComparison.OrdinalIgnoreCase));
            }
            styleCount += _webLogoPacks.Count(w => string.Equals(w.Descriptor.SourcePackId, desc.SourcePackId, StringComparison.OrdinalIgnoreCase));
            return styleCount <= 1;
        }
    }

    public AnimatedLogoStyleDescriptor? FindLogoStyle(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return BuiltInCleanFadeDescriptor;
        if (string.Equals(styleId, LogoPlaybackOptions.BuiltInCleanFadeStyle, StringComparison.OrdinalIgnoreCase))
            return BuiltInCleanFadeDescriptor;
        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                var found = np.Pack.AnimatedLogos?.Styles.FirstOrDefault(s =>
                    string.Equals(s.Id, styleId, StringComparison.OrdinalIgnoreCase));
                if (found is not null) return found;
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null) return web.Descriptor;
        }
        return null;
    }

    public bool IsVariedLogoStyle(string? styleId) =>
        FindLogoStyle(styleId)?.Catalog == LogoCatalogGroup.Varied;

    public IAnimatedLogoRenderer? CreateLogoRenderer(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)
            || string.Equals(styleId, LogoPlaybackOptions.BuiltInCleanFadeStyle, StringComparison.OrdinalIgnoreCase))
            return null;

        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is { } ext && ext.HandlesStyle(styleId))
                    return ext.CreateRenderer(styleId);
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null)
                return new WebAnimatedLogoRenderer(web.Manifest, web.EntryHtmlPath);
        }
        return null;
    }

    public UIElement? CreateLogoOptionsEditor(
        string? styleId,
        LogoPlaybackOptions current,
        Action<Func<LogoPlaybackOptions, LogoPlaybackOptions>, bool> updateOption,
        Action? onRequestReplay = null)
    {
        if (string.IsNullOrWhiteSpace(styleId)
            || string.Equals(styleId, LogoPlaybackOptions.BuiltInCleanFadeStyle, StringComparison.OrdinalIgnoreCase))
            return null;

        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is { } ext && ext.HandlesStyle(styleId))
                    return ext.CreateOptionsEditor(styleId, current, updateOption, onRequestReplay);
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null && (web.Manifest.Themes.Count > 0 || web.Manifest.Options.Count > 0))
                return BuildWebOptionsEditor(web.Manifest, current, updateOption, onRequestReplay);
        }
        return null;
    }

    private static UIElement BuildWebOptionsEditor(
        CultoPackageManifest manifest,
        LogoPlaybackOptions current,
        Action<Func<LogoPlaybackOptions, LogoPlaybackOptions>, bool> updateOption,
        Action? onRequestReplay)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };

        if (manifest.Themes.Count > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Tema visual",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 2, 0, 6)
            });
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var activeTheme = current.GetExtensionSetting("theme", manifest.Themes[0].Id);
            var buttons = new List<(string Id, Button Btn)>();
            void RefreshThemeStyles(string selected)
            {
                foreach (var (id, btn) in buttons)
                {
                    btn.Style = string.Equals(id, selected, StringComparison.OrdinalIgnoreCase)
                        ? (Style?)Application.Current?.TryFindResource("PrimaryButton")
                        : (Style?)Application.Current?.TryFindResource(typeof(Button));
                }
            }
            foreach (var theme in manifest.Themes)
            {
                var tid = theme.Id;
                var btn = new Button
                {
                    Content = theme.Label,
                    Margin = new Thickness(0, 0, 8, 6),
                    Padding = new Thickness(12, 6, 12, 6)
                };
                btn.Click += (_, _) =>
                {
                    RefreshThemeStyles(tid);
                    updateOption(o => o.WithExtensionSetting("theme", tid), true);
                };
                buttons.Add((tid, btn));
                row.Children.Add(btn);
            }
            RefreshThemeStyles(activeTheme);
            panel.Children.Add(row);
        }

        foreach (var opt in manifest.Options)
        {
            var key = opt.Key;
            var currentVal = current.GetExtensionSetting(key, opt.DefaultValue);

            if (string.Equals(opt.Type, "choice", StringComparison.OrdinalIgnoreCase) && opt.Choices.Count > 0)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = opt.Label,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 4, 0, 6)
                });
                var choiceRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                var cButtons = new List<(string Id, Button Btn)>();
                var selectedChoice = string.IsNullOrWhiteSpace(currentVal) ? opt.Choices[0].Id : currentVal;
                void RefreshChoices(string sel)
                {
                    foreach (var (cid, cbtn) in cButtons)
                    {
                        cbtn.Style = string.Equals(cid, sel, StringComparison.OrdinalIgnoreCase)
                            ? (Style?)Application.Current?.TryFindResource("PrimaryButton")
                            : (Style?)Application.Current?.TryFindResource(typeof(Button));
                    }
                }
                foreach (var ch in opt.Choices)
                {
                    var cid = ch.Id;
                    var replays = opt.ReplaysEntrance;
                    var btn = new Button
                    {
                        Content = ch.Label,
                        Margin = new Thickness(0, 0, 8, 6),
                        Padding = new Thickness(11, 5, 11, 5),
                        FontSize = 12
                    };
                    btn.Click += (_, _) =>
                    {
                        RefreshChoices(cid);
                        updateOption(o => o.WithExtensionSetting(key, cid), true);
                        if (replays) onRequestReplay?.Invoke();
                    };
                    cButtons.Add((cid, btn));
                    choiceRow.Children.Add(btn);
                }
                RefreshChoices(selectedChoice);
                panel.Children.Add(choiceRow);
            }
            else if (string.Equals(opt.Type, "bool", StringComparison.OrdinalIgnoreCase))
            {
                var replays = opt.ReplaysEntrance;
                var check = new CheckBox
                {
                    Content = opt.Label,
                    IsChecked = string.Equals(currentVal, "true", StringComparison.OrdinalIgnoreCase),
                    Margin = new Thickness(0, 4, 0, 6),
                    ToolTip = string.IsNullOrWhiteSpace(opt.Description) ? null : opt.Description
                };
                check.Checked += (_, _) =>
                {
                    updateOption(o => o.WithExtensionSetting(key, "true"), true);
                    if (replays) onRequestReplay?.Invoke();
                };
                check.Unchecked += (_, _) =>
                {
                    updateOption(o => o.WithExtensionSetting(key, "false"), true);
                    if (replays) onRequestReplay?.Invoke();
                };
                panel.Children.Add(check);
            }
            else if (string.Equals(opt.Type, "audio", StringComparison.OrdinalIgnoreCase))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = opt.Label,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 6, 0, 5)
                });
                var audioRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var fileLabel = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(currentVal) ? "Usando pista del paquete" : Path.GetFileName(currentVal),
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                var clearBtn = new Button
                {
                    Content = "Usar integrada",
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(6, 0, 0, 0),
                    FontSize = 11.5,
                    Visibility = string.IsNullOrWhiteSpace(currentVal) ? Visibility.Collapsed : Visibility.Visible
                };
                var pickBtn = new Button
                {
                    Content = "♪ Elegir MP3/WAV…",
                    Padding = new Thickness(10, 4, 10, 4),
                    FontSize = 11.5
                };
                pickBtn.Click += (_, _) =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = opt.Label,
                        Filter = "Audio (*.mp3;*.wav;*.m4a;*.ogg)|*.mp3;*.wav;*.m4a;*.ogg|Todos los archivos|*.*",
                        CheckFileExists = true
                    };
                    if (dlg.ShowDialog() != true) return;
                    fileLabel.Text = Path.GetFileName(dlg.FileName);
                    clearBtn.Visibility = Visibility.Visible;
                    updateOption(o => o.WithExtensionSetting(key, dlg.FileName), true);
                    onRequestReplay?.Invoke();
                };
                clearBtn.Click += (_, _) =>
                {
                    fileLabel.Text = "Usando pista del paquete";
                    clearBtn.Visibility = Visibility.Collapsed;
                    updateOption(o => o.WithExtensionSetting(key, ""), true);
                    onRequestReplay?.Invoke();
                };
                DockPanel.SetDock(clearBtn, Dock.Right);
                DockPanel.SetDock(pickBtn, Dock.Right);
                audioRow.Children.Add(clearBtn);
                audioRow.Children.Add(pickBtn);
                audioRow.Children.Add(fileLabel);
                panel.Children.Add(audioRow);
            }
            else
            {
                panel.Children.Add(new TextBlock
                {
                    Text = opt.Label,
                    FontSize = 12,
                    Margin = new Thickness(0, 4, 0, 4)
                });
                var box = new TextBox
                {
                    Text = currentVal,
                    MaxLength = 90,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                box.TextChanged += (_, _) => updateOption(o => o.WithExtensionSetting(key, box.Text), true);
                panel.Children.Add(box);
            }
        }
        return panel;
    }

    public bool SupportsPhraseOnce(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return false;
        if (string.Equals(styleId, "PhraseMorph", StringComparison.OrdinalIgnoreCase)) return true;
        lock (_gate)
        {
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            return web?.Manifest.SupportsPhraseOnce == true;
        }
    }

    public bool ShouldSkipPhrase(LogoPlaybackOptions options, bool alreadyPlayedOnce)
    {
        if (!SupportsPhraseOnce(options.AnimatedStyle)) return false;
        var playMode = options.GetExtensionSetting("playMode", options.PhraseMorphPlayOnce ? "once" : "always");
        if (string.Equals(playMode, "logoOnly", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(playMode, "always", StringComparison.OrdinalIgnoreCase)) return false;
        return alreadyPlayedOnce;
    }

    public (double OutgoingOpacity, double OutgoingScale) ComputeOutgoingTransform(LogoPlaybackOptions options, double progress)
    {
        var styleId = options.AnimatedStyle;
        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is { } ext && ext.HandlesStyle(styleId))
                    return ext.ComputeOutgoingTransform(options, progress);
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null)
                return WebAnimatedLogoRenderer.ComputeOutgoingTransformFor(web.Manifest, progress);
        }
        return AnimatedLogoView.ComputeBuiltInOutgoingTransform(progress);
    }

    public (double IncomingOpacity, double IncomingScale) ComputeIncomingTransformOnExit(LogoPlaybackOptions options, double exitProgress)
    {
        var styleId = options.AnimatedStyle;
        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is { } ext && ext.HandlesStyle(styleId))
                    return ext.ComputeIncomingTransformOnExit(options, exitProgress);
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null)
                return WebAnimatedLogoRenderer.ComputeIncomingTransformOnExitFor(web.Manifest, exitProgress);
        }
        return AnimatedLogoView.ComputeBuiltInIncomingTransformOnExit(exitProgress);
    }

    public int GetEffectiveEntranceMilliseconds(LogoPlaybackOptions options)
    {
        var styleId = options.AnimatedStyle;
        lock (_gate)
        {
            foreach (var np in _nativePacks)
            {
                if (np.Pack.AnimatedLogos is { } ext && ext.HandlesStyle(styleId))
                {
                    if (ext.GetEffectiveEntranceMilliseconds(options) is int custom && custom >= 400)
                        return custom;
                }
            }
            var web = _webLogoPacks.FirstOrDefault(w =>
                string.Equals(w.Descriptor.Id, styleId, StringComparison.OrdinalIgnoreCase));
            if (web is not null && web.Manifest.FullPhraseEntranceMilliseconds > 0)
            {
                var playMode = options.GetExtensionSetting("playMode", "once");
                bool skip = options.PhraseMorphSkipPhrase
                    || string.Equals(playMode, "logoOnly", StringComparison.OrdinalIgnoreCase);
                return skip ? options.EntranceMilliseconds : web.Manifest.FullPhraseEntranceMilliseconds;
            }
        }
        return options.EntranceMilliseconds;
    }

    public PackageImportResult ImportPackage(string filePath)
    {
        EnsureDirectories();
        if (!File.Exists(filePath))
            throw new FileNotFoundException("No se encontró el archivo seleccionado.", filePath);

        if (string.Equals(Path.GetExtension(filePath), ".dll", StringComparison.OrdinalIgnoreCase))
        {
            var destDll = Path.Combine(ExtensionsDirectory, Path.GetFileName(filePath));
            File.Copy(filePath, destDll, overwrite: true);
            ReloadAll();
            var loaded = InstalledPackages.FirstOrDefault(p =>
                string.Equals(p.InstallPath, destDll, StringComparison.OrdinalIgnoreCase));
            if (loaded is null)
            {
                try { File.Delete(destDll); } catch { }
                throw new InvalidDataException("La biblioteca DLL no contiene ningún paquete válido de Luxon (ICultoExtensionPack).");
            }
            UnhideStylesForPackage(loaded.Id);
            return new PackageImportResult(loaded);
        }

        var installedDir = CultoPackageArchive.InstallFromZip(filePath, PackagesRootDirectory, out var manifest);
        ReloadAll();

        UnhideStylesForPackage(manifest.Id);

        var info = InstalledPackages.FirstOrDefault(p =>
            string.Equals(p.Id, manifest.Id, StringComparison.OrdinalIgnoreCase))
            ?? new InstalledPackageInfo(manifest.Id, manifest.Name, manifest.Kind, manifest.Version, manifest.Author, manifest.Description, installedDir, false, manifest);

        TransitionPreset? generatedPreset = BuildPresetFromTransitionPackage(manifest, installedDir);
        return new PackageImportResult(info, generatedPreset);
    }

    private void UnhideStylesForPackage(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId)) return;
        bool changed = false;
        lock (_gate)
        {
            var ids = GetStyleIdsForPackageLocked(packId);
            foreach (var id in ids)
                changed |= _hiddenLogoStyles.Remove(id);
            if (changed) SavePreferencesLocked();
        }
        if (changed) PackagesChanged?.Invoke();
    }

    private List<string> GetStyleIdsForPackageLocked(string packId)
    {
        var ids = new List<string>();
        foreach (var np in _nativePacks)
        {
            if (np.Pack.AnimatedLogos is not { } ext) continue;
            foreach (var s in ext.Styles)
                if (string.Equals(s.SourcePackId, packId, StringComparison.OrdinalIgnoreCase))
                    ids.Add(s.Id);
        }
        foreach (var wp in _webLogoPacks)
        {
            if (string.Equals(wp.Descriptor.SourcePackId, packId, StringComparison.OrdinalIgnoreCase))
                ids.Add(wp.Descriptor.Id);
        }
        ids.Add(LogoPlaybackOptions.WebStylePrefix + packId);
        return ids;
    }

    private static TransitionPreset? BuildPresetFromTransitionPackage(CultoPackageManifest manifest, string installedDir)
    {
        var entryFullPath = string.IsNullOrWhiteSpace(manifest.Entry)
            ? null
            : Path.GetFullPath(Path.Combine(installedDir, manifest.Entry.Replace('/', Path.DirectorySeparatorChar)));

        return manifest.Kind switch
        {
            CultoPackageKind.TransitionStinger when entryFullPath is not null => new TransitionPreset
            {
                Id = "pack-" + manifest.Id,
                Name = manifest.Name,
                Options = new TransitionOptions
                {
                    Kind = "Stinger",
                    DurationMilliseconds = manifest.DurationMilliseconds,
                    Stinger = new StingerOptions
                    {
                        Mode = "VideoFile",
                        VideoPath = entryFullPath,
                        MatteMode = manifest.MatteMode,
                        CutPointPercent = manifest.CutPointPercent
                    }
                }.Normalize()
            },
            CultoPackageKind.TransitionLuma when entryFullPath is not null => new TransitionPreset
            {
                Id = "pack-" + manifest.Id,
                Name = manifest.Name,
                Options = new TransitionOptions
                {
                    Kind = "LumaWipe",
                    DurationMilliseconds = manifest.DurationMilliseconds,
                    Luma = new LumaWipeOptions
                    {
                        CustomMaskPath = entryFullPath,
                        Softness = manifest.LumaSoftness
                    }
                }.Normalize()
            },
            CultoPackageKind.TransitionPreset when manifest.Preset is not null => manifest.Preset with
            {
                Id = "pack-" + manifest.Id,
                Name = string.IsNullOrWhiteSpace(manifest.Preset.Name) ? manifest.Name : manifest.Preset.Name,
                Options = manifest.Preset.Options.Normalize()
            },
            _ => null
        };
    }

    public bool RemovePackage(string packId)
    {
        var pkg = InstalledPackages.FirstOrDefault(p =>
            string.Equals(p.Id, packId, StringComparison.OrdinalIgnoreCase));
        if (pkg is null || pkg.IsBuiltInOrAppBundled) return false;

        lock (_gate)
        {
            var styleIds = GetStyleIdsForPackageLocked(packId);
            bool prefChanged = false;
            foreach (var id in styleIds)
                prefChanged |= _hiddenLogoStyles.Remove(id);
            if (prefChanged) SavePreferencesLocked();
        }

        if (Directory.Exists(pkg.InstallPath))
            Directory.Delete(pkg.InstallPath, recursive: true);
        else if (File.Exists(pkg.InstallPath))
            File.Delete(pkg.InstallPath);

        ReloadAll();
        return true;
    }

    public void ExportBackup(string outputBackupPath)
    {
        EnsureDirectories();
        CultoPackageArchive.CreateBackupZip(PackagesRootDirectory, outputBackupPath);
    }

    public int RestoreBackup(string backupPath)
    {
        EnsureDirectories();
        int count = CultoPackageArchive.RestoreBackupZip(backupPath, PackagesRootDirectory);
        ReloadAll();
        return count;
    }

    public void ExportTransitionPresetAsPackage(TransitionPreset preset, string outputCultopackPath)
    {
        var staging = Path.Combine(Path.GetTempPath(), "CultoPackExport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var opts = preset.Options.Normalize();
            var id = CultoPackageManifest.SanitizeId(preset.Name);
            CultoPackageManifest manifest;

            if (opts.Kind == "Stinger" && opts.Stinger.Mode == "VideoFile" && !string.IsNullOrWhiteSpace(opts.Stinger.VideoPath) && File.Exists(opts.Stinger.VideoPath))
            {
                var fileName = Path.GetFileName(opts.Stinger.VideoPath);
                File.Copy(opts.Stinger.VideoPath, Path.Combine(staging, fileName), overwrite: true);
                manifest = new CultoPackageManifest
                {
                    Id = id,
                    Name = preset.Name,
                    Kind = CultoPackageKind.TransitionStinger,
                    Entry = fileName,
                    DurationMilliseconds = opts.DurationMilliseconds,
                    CutPointPercent = opts.Stinger.CutPointPercent,
                    MatteMode = opts.Stinger.MatteMode,
                    Description = "Transición Stinger exportada desde Luxon."
                };
            }
            else if (opts.Kind == "LumaWipe" && !string.IsNullOrWhiteSpace(opts.Luma.CustomMaskPath) && File.Exists(opts.Luma.CustomMaskPath))
            {
                var fileName = Path.GetFileName(opts.Luma.CustomMaskPath);
                File.Copy(opts.Luma.CustomMaskPath, Path.Combine(staging, fileName), overwrite: true);
                manifest = new CultoPackageManifest
                {
                    Id = id,
                    Name = preset.Name,
                    Kind = CultoPackageKind.TransitionLuma,
                    Entry = fileName,
                    DurationMilliseconds = opts.DurationMilliseconds,
                    LumaSoftness = opts.Luma.Softness,
                    Description = "Máscara Luma Wipe exportada desde Luxon."
                };
            }
            else
            {
                manifest = new CultoPackageManifest
                {
                    Id = id,
                    Name = preset.Name,
                    Kind = CultoPackageKind.TransitionPreset,
                    Preset = preset with { Options = opts },
                    Description = "Preset de transición exportado desde Luxon."
                };
            }

            File.WriteAllText(
                Path.Combine(staging, CultoPackageArchive.ManifestFileName),
                System.Text.Json.JsonSerializer.Serialize(manifest.Normalize(), CultoPackageArchive.JsonOptions));
            CultoPackageArchive.CreatePackageZip(staging, outputCultopackPath);
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { }
        }
    }
}
