using Culto.Core;

namespace Culto.Desktop.Services;

public sealed record SceneTile
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Label { get; init; } = "";
    public string Action { get; init; } = "image";
    public string Color { get; init; } = "#1C2F46";
    public string? ImageData { get; init; }
    public Cue? Cue { get; init; }
    public string? TransitionPresetId { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string AccessibleName => !string.IsNullOrWhiteSpace(Label) ? Label : Action switch
    {
        "logo" => "Logo", "logos-variados" => "Logos variados", "blackout" => "Fondo negro", "image" => "Imagen", "video" => "Video",
        "audio" => "Audio", "youtube" => "YouTube", "browser" => "Navegador", "powerpoint" => "PowerPoint",
        _ => string.IsNullOrWhiteSpace(Cue?.Title) ? "Escena" : Cue.Title
    };

    public static List<SceneTile> Defaults() =>
    [
        new() { Id = "logo", Label = "Logo", Action = "logo", Color = "#1A332B" },
        new() { Id = "logos-variados", Label = "Logos variados", Action = "logos-variados", Color = "#163664" },
        new() { Id = "blackout", Label = "Fondo negro", Action = "blackout", Color = "#0E1117" },
        new() { Id = "image", Label = "Imagen", Action = "image", Color = "#1C2F46" },
        new() { Id = "video", Label = "Video", Action = "video", Color = "#36281A" },
        new() { Id = "youtube", Label = "YouTube", Action = "youtube", Color = "#3B1D24" },
        new() { Id = "browser", Label = "Navegador", Action = "browser", Color = "#1E3249" },
        new() { Id = "powerpoint", Label = "PowerPoint", Action = "powerpoint", Color = "#3A231B" }
    ];

    public static SceneTile UpgradeLegacyDefaultColor(SceneTile scene)
    {
        var upgraded = (scene.Action, scene.Color?.ToUpperInvariant()) switch
        {
            ("logo", "#F5FBF3") => "#1A332B",
            ("blackout", "#08090C") => "#0E1117",
            ("image", "#E6F3FC") => "#1C2F46",
            ("video", "#FFF0D7") => "#36281A",
            ("youtube", "#FFFFFF") => "#3B1D24",
            ("browser", "#354E6D") => "#1E3249",
            ("powerpoint", "#FFF0E9") => "#3A231B",
            _ => null
        };
        return upgraded is null ? scene : scene with { Color = upgraded };
    }
}
