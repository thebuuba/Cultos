using Culto.Core;

namespace Culto.Desktop.Services;

public sealed record SceneTile
{
    public const int CurrentVersion = 4;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Label { get; init; } = "";
    public string Action { get; init; } = "image";
    public string Color { get; init; } = "#E6F1FE";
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
        new() { Id = "logo", Label = "Logo", Action = "logo", Color = "#F2FAF6" },
        new() { Id = "logos-variados", Label = "Logos variados", Action = "logos-variados", Color = "#E3F2FD" },
        new() { Id = "blackout", Label = "Fondo negro", Action = "blackout", Color = "#161B24" },
        new() { Id = "image", Label = "Imagen", Action = "image", Color = "#E6F1FE" },
        new() { Id = "video", Label = "Video", Action = "video", Color = "#FFF4DF" },
        new() { Id = "youtube", Label = "YouTube", Action = "youtube", Color = "#FFFFFF" },
        new() { Id = "browser", Label = "Navegador", Action = "browser", Color = "#EAEFFF" },
        new() { Id = "powerpoint", Label = "PowerPoint", Action = "powerpoint", Color = "#FFEDE4" }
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

    public static SceneTile UpgradeToLightDefaultColor(SceneTile scene)
    {
        var color = scene.Color?.ToUpperInvariant();
        var upgraded = (scene.Action, color) switch
        {
            ("logo", "#1A332B") => "#F2FAF6",
            ("logos-variados", "#163664") => "#E3F2FD",
            ("blackout", "#0E1117") => "#161B24",
            ("image" or "program", "#1C2F46" or "#1E3249" or "#263345") => "#E6F1FE",
            ("video", "#36281A") => "#FFF4DF",
            ("audio", "#1A332B") => "#E6F8F0",
            ("youtube", "#3B1D24") => "#FFFFFF",
            ("browser", "#1E3249" or "#354E6D" or "#1C2F46") => "#EAEFFF",
            ("powerpoint", "#3A231B") => "#FFEDE4",
            (_, "#1C2F46") => "#E6F1FE",
            (_, "#1E3249") => "#EAEFFF",
            (_, "#36281A") => "#FFF4DF",
            (_, "#3A231B") => "#FFEDE4",
            (_, "#3B1D24") => "#FFF1F3",
            (_, "#1A332B") => "#F2FAF6",
            (_, "#163664") => "#E3F2FD",
            (_, "#263345") => "#EEF2F7",
            _ => null
        };
        return upgraded is null ? scene : scene with { Color = upgraded };
    }
}
