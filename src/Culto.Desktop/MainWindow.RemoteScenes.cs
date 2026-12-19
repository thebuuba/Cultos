using Culto.Core;
using Culto.Remote;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public partial class MainWindow
{
    private static bool ProgramTitleAvailable(ProgramTitle program) =>
        (string.IsNullOrWhiteSpace(program.ThemeImagePath) ? !string.IsNullOrWhiteSpace(program.ThemeText) : File.Exists(program.ThemeImagePath))
        && (string.IsNullOrWhiteSpace(program.PurposeImagePath) ? !string.IsNullOrWhiteSpace(program.PurposeText) : File.Exists(program.PurposeImagePath));

    private static bool ImagePagesAvailable(Cue cue) => cue.ImagePages is { Count: > 0 } pages
        ? pages.All(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path))
        : File.Exists(cue.FilePath);
    private long _lastRemoteYouTubeRefreshTick;

    private IReadOnlyList<RemoteScene> BuildRemoteScenes()
    {
        // A phone can use Scenes even while its desktop panel is hidden.
        var now = Environment.TickCount64;
        if (_lastRemoteYouTubeRefreshTick == 0 || now - _lastRemoteYouTubeRefreshTick >= 2000)
        {
            _lastRemoteYouTubeRefreshTick = now;
            RefreshYouTube();
        }
        return _workspace.SceneTiles.Select(scene =>
        {
            var cue = ConfiguredSceneCue(scene);
            var kind = scene.Action is "cue" or "program" ? cue?.Kind switch
            {
                CueKind.BrowserSource => "browser", CueKind.WindowCapture => "youtube",
                { } value => value.ToString().ToLowerInvariant(), _ => "cue"
            } : scene.Action;
            var available = cue?.ProgramTitle is { } program ? ProgramTitleAvailable(program) : scene.Action switch
            {
                "logo" => _workspace.LogoPlayback.Normalize().IsAnimated || AvailableLogoPaths().Any(),
                "logos-variados" => _workspace.VariedLogoPlayback.Normalize().IsAnimated || AvailableLogoPaths(varied: true).Any(),
                "blackout" => true,
                _ => cue?.Kind switch
                {
                    CueKind.Image => ImagePagesAvailable(cue),
                    CueKind.Video or CueKind.Audio or CueKind.PowerPoint => File.Exists(cue.FilePath),
                    CueKind.WindowCapture => cue.Capture is { } capture && WindowCaptureCatalog.WindowStillExists(capture),
                    CueKind.BrowserSource => cue.Browser is not null,
                    CueKind.Scene => SceneSourcesAvailable(cue.Scene),
                    CueKind.Text or CueKind.Bible => true, _ => false
                }
            };
            return new RemoteScene(scene.Id, scene.Label, kind, available, ConfiguredSceneActive(scene), cue?.Title, scene.ImageData, scene.Color);
        }).ToArray();
    }

    private static bool SceneSourcesAvailable(SceneComposition? scene)
    {
        if (scene is null) return false;
        try { scene.Validate(); }
        catch (ArgumentException) { return false; }
        return scene.Layers.Where(layer => layer.Visible).All(layer => layer.Source.Kind switch
        {
            CueKind.Image or CueKind.Video or CueKind.Audio => File.Exists(layer.Source.FilePath),
            CueKind.BrowserSource => layer.Source.Browser is not null,
            CueKind.WindowCapture => layer.Source.Capture is { } capture && WindowCaptureCatalog.WindowStillExists(capture),
            _ => true
        });
    }

    private CommandResult ExecuteRemoteSceneMode(string? id, bool preserve) =>
        ExecuteRemoteSceneModeAtPage(id, preserve, 0);

    private CommandResult ExecuteRemoteSceneModeAtPage(string? id, bool preserve, int initialPage)
    {
        CommandResult result = new(false, "Esta escena ya no está disponible.");
        if (_workspace.SceneTiles.FirstOrDefault(scene => scene.Id == id) is not { } configured) return result;
        WithSceneTransition(configured, () => result = ExecuteRemoteSceneModeCore(id, preserve, initialPage));
        return result;
    }

    private CommandResult ExecuteRemoteSceneModeCore(string? id, bool preserve, int initialPage = 0)
    {
        var scene = BuildRemoteScenes().FirstOrDefault(item => item.Id == id);
        if (scene is null) return new(false, "Esta escena ya no está disponible.");
        if (!scene.Available) return new(false, scene.Detail ?? "Elige el contenido de esta escena en la PC.");
        if (preserve && scene.Kind is not ("logo" or "logos-variados" or "blackout" or "image" or "video" or "audio" or "text" or "bible")) return new(false, "Esta escena se controla normalmente.");
        var configured = _workspace.SceneTiles.First(item => item.Id == id);
        if (configured.Cue is { } fixedCue)
        {
            if (!CheckMedia(fixedCue)) return new(false, "Revisa el contenido de esta escena en la PC.");
            if (!preserve && fixedCue.Kind == CueKind.Video)
                return new(ShowSceneVideo(fixedCue), "Video en pantalla.");
            var copy = CopyCue(fixedCue);
            if (initialPage > 0 && copy.HasMultiplePages)
                copy.ProgramTitlePage = Math.Clamp(initialPage, 0, copy.PageCount - 1);
            PrepareCue(copy);
            if (preserve) return new(ProjectPreparedPreservingOther(), StatusText.Text);
            ProjectPrepared();
            return new(IsCueOnAir(fixedCue), StatusText.Text);
        }
        switch (configured.Action)
        {
            case "blackout":
                if (preserve) ShowBlackPreservingAudio(); else ShowBlackBackdrop();
                return new(_output is not null, _session.IsBlackout ? "Fondo negro." : "Contenido restaurado.");
            case "logo":
                return new(preserve ? ShowLogoPreservingAudio() : ShowLogo(), "Logo en pantalla.");
            case "logos-variados":
                return new(preserve ? ShowVariedLogoPreservingAudio() : ShowVariedLogo(), "Logos variados en pantalla.");
            case "youtube":
                if (_session.Prepared is { YouTubeUrl: not null } link)
                {
                    ProjectPrepared();
                    return new(_session.Live?.Id == link.Id, StatusText.Text);
                }
                var source = SceneYouTubeSource();
                if (source is not { IsAvailable: true } || !CheckMedia(source.Cue))
                    return new(false, "Abre YouTube en Chrome en la PC.");
                ProjectSceneYouTube(source);
                return new(_output is not null && _session.Live?.Capture?.WindowHandle == source.Cue.Capture?.WindowHandle,
                    "YouTube enviado a pantalla.");
            case "image":
            case "video":
                var cue = SceneMedia(configured.Action == "image" ? CueKind.Image : CueKind.Video);
                if (configured.Action == "video" && !preserve)
                {
                    if (cue is null || !CheckMedia(cue)) return new(false, "Prepara un video en la PC.");
                    return new(ShowSceneVideo(cue), "Video en pantalla.");
                }
                if (cue is null || !CheckMedia(cue) || !RememberSceneMedia(cue)) return new(false, "Elige el archivo en la PC.");
                PrepareCue(CopyCue(cue));
                if (preserve) return new(ProjectPreparedPreservingOther(), StatusText.Text);
                ProjectPrepared();
                return new(_output is not null && _session.Live?.Id == cue.Id, "Escena enviada a pantalla.");
            case "browser":
                var browser = _workspace.BrowserSources.FirstOrDefault(c => c.Id == _selectedBrowserSource)
                    ?? _workspace.BrowserSources.FirstOrDefault();
                if (browser is null || !CheckMedia(browser)) return new(false, "Revisa la fuente navegador en la PC.");
                ProjectBrowserSource(browser);
                return new(_output is not null && _session.Live?.Id == browser.Id, "Navegador enviado a pantalla.");
            case "powerpoint":
                if (_powerPoint?.IsRunning != true || _powerPointCue is not { } presentation)
                    return new(false, "Inicia una presentación desde PowerPoint en Luxon.");
                PrepareCue(presentation.Copy()); ProjectPrepared();
                return new(_session.Live?.Kind == CueKind.PowerPoint, "PowerPoint enviado a pantalla sin reiniciar.");
            default:
                return new(false, "Escena no disponible.");
        }
    }
}
