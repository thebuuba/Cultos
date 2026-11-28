using System.Text.RegularExpressions;

namespace Culto.Core;

public sealed record TransitionEffectInfo(string Kind, string Name, string ShortLabel, string Description, string Category);

public static class TransitionCatalog
{
    public static readonly IReadOnlyList<TransitionEffectInfo> Effects =
    [
        new("Cut", "Corte", "Corte", "Cambio instantáneo sin animación", "Básicas"),
        new("Dissolve", "Disolución", "Fundido", "Mezcla suave entre la escena actual y la nueva", "Básicas"),
        new("Slide", "Deslizar", "Deslizar", "Empuja la escena actual en cualquiera de las 4 direcciones", "Movimiento"),
        new("Swipe", "Cortinilla", "Cortinilla", "Revela la nueva escena con un barrido direccional suave", "Movimiento"),
        new("Zoom", "Zoom", "Zoom", "Acercamiento suave entre escenas", "Movimiento"),
        new("FadeToColor", "Fundido color", "Fundido color", "Fundido limpio pasando por negro, blanco o color de marca", "Básicas"),
        new("LumaWipe", "Luma Wipe", "Luma Wipe", "33 barridos orgánicos y geométricos (acuarela, nubes, iris, reloj…)", "Creativas"),
        new("Stinger", "Stinger / Logo", "Stinger", "Animación con tu logo de iglesia o video personalizado al cambiar", "Creativas"),
        new("StopMotionLogos", "Stop Motion", "Stop Motion", "Llenado y vaciado de muchos logos en estilo stop-motion a pocos FPS con fondo en movimiento", "Creativas"),
        new("Blur", "Desenfoque", "Desenfoque", "Enfoque de cámara cinematográfico o barrido rápido (Whip Pan)", "Cine"),
        new("LightLeak", "Fuga de luz", "Fuga de luz", "Destello luminoso cálido o celestial ideal para adoración", "Cine"),
        new("Cube3D", "3D", "3D", "Giro real en perspectiva: Cubo 3D, Volteo de tarjeta o Puerta", "3D"),
        new("Split", "Telón", "Telón", "Abre la escena desde el centro revelando el nuevo contenido detrás", "Creativas"),
        new("Move", "Move", "Move", "Motor nativo OBS a 60 FPS para escenas, capas y trayectorias curvas", "Avanzado")
    ];

    private static readonly HashSet<string> ValidKinds = Effects.Select(e => e.Kind).ToHashSet(StringComparer.Ordinal);

    public static bool IsValidKind(string? kind) => kind is not null && ValidKinds.Contains(kind);

    public static string DisplayName(string? kind) =>
        Effects.FirstOrDefault(e => e.Kind == kind)?.Name ?? "Disolución";

    public static string ShortName(string? kind) =>
        Effects.FirstOrDefault(e => e.Kind == kind)?.ShortLabel ?? "Fundido";

    public static string NormalizeDirection(string? value, string fallback = "Left") =>
        value is "Left" or "Right" or "Up" or "Down" ? value : fallback;

    public static string NormalizeHexColor(string? value, string fallback)
    {
        var trimmed = value?.Trim() ?? "";
        if (Regex.IsMatch(trimmed, "^#[0-9a-fA-F]{6}$")) return trimmed.ToUpperInvariant();
        return fallback;
    }
}

public sealed record LumaWipeOptions
{
    public string MaskId { get; init; } = "watercolor.png";
    public string? CustomMaskPath { get; init; }
    public double Softness { get; init; } = 0.25;
    public bool Invert { get; init; }

    public LumaWipeOptions Normalize() => this with
    {
        MaskId = string.IsNullOrWhiteSpace(MaskId) ? "watercolor.png" : MaskId.Trim(),
        CustomMaskPath = string.IsNullOrWhiteSpace(CustomMaskPath) ? null : CustomMaskPath.Trim(),
        Softness = double.IsFinite(Softness) ? Math.Clamp(Softness, 0.0, 1.0) : 0.25
    };
}

public sealed record FadeToColorOptions
{
    public string Color { get; init; } = "#000000";
    public double PeakPoint { get; init; } = 0.5;

    public FadeToColorOptions Normalize() => this with
    {
        Color = TransitionCatalog.NormalizeHexColor(Color, "#000000"),
        PeakPoint = double.IsFinite(PeakPoint) ? Math.Clamp(PeakPoint, 0.15, 0.85) : 0.5
    };
}

public sealed record StingerOptions
{
    public string Mode { get; init; } = "BuiltInLogo";
    public string BuiltInStyle { get; init; } = "Ribbon";
    public string AccentColor { get; init; } = "#0D73E8";
    public string? VideoPath { get; init; }
    public string MatteMode { get; init; } = "Auto";
    public int CutPointPercent { get; init; } = 50;
    public bool AudioEnabled { get; init; } = true;
    public int AudioVolume { get; init; } = 80;

    public StingerOptions Normalize() => this with
    {
        Mode = Mode is "BuiltInLogo" or "VideoFile" ? Mode : "BuiltInLogo",
        BuiltInStyle = BuiltInStyle is "Ribbon" or "LogoBurst" or "LightSweep" ? BuiltInStyle : "Ribbon",
        AccentColor = TransitionCatalog.NormalizeHexColor(AccentColor, "#0D73E8"),
        VideoPath = string.IsNullOrWhiteSpace(VideoPath) ? null : VideoPath.Trim(),
        MatteMode = MatteMode is "Auto" or "LumaBlack" or "Alpha" ? MatteMode : "Auto",
        CutPointPercent = Math.Clamp(CutPointPercent, 15, 85),
        AudioVolume = Math.Clamp(AudioVolume, 0, 100)
    };
}

public sealed record BlurTransitionOptions
{
    public string Style { get; init; } = "RackFocus";
    public int Intensity { get; init; } = 65;

    public BlurTransitionOptions Normalize() => this with
    {
        Style = Style is "RackFocus" or "Whip" ? Style : "RackFocus",
        Intensity = Math.Clamp(Intensity, 10, 100)
    };
}

public sealed record LightLeakOptions
{
    public string Color { get; init; } = "#FFB84D";
    public int Angle { get; init; } = 25;
    public int Intensity { get; init; } = 75;

    public LightLeakOptions Normalize() => this with
    {
        Color = TransitionCatalog.NormalizeHexColor(Color, "#FFB84D"),
        Angle = ((Angle % 360) + 360) % 360,
        Intensity = Math.Clamp(Intensity, 20, 100)
    };
}

public sealed record ThreeDTransitionOptions
{
    public string Style { get; init; } = "Cube";
    public int Perspective { get; init; } = 55;

    public ThreeDTransitionOptions Normalize() => this with
    {
        Style = Style is "Cube" or "Flip" or "Door" ? Style : "Cube",
        Perspective = Math.Clamp(Perspective, 25, 85)
    };
}

public sealed record SplitTransitionOptions
{
    public string Orientation { get; init; } = "Horizontal";
    public bool Reverse { get; init; }
    public int DepthZoom { get; init; } = 8;

    public SplitTransitionOptions Normalize() => this with
    {
        Orientation = Orientation is "Horizontal" or "Vertical" ? Orientation : "Horizontal",
        DepthZoom = Math.Clamp(DepthZoom, 0, 15)
    };
}

public sealed record StopMotionLogoOptions
{
    public string LogoStyle { get; init; } = "Both";
    public string Pattern { get; init; } = "Collage";
    public int Fps { get; init; } = 10;
    public int LogoCount { get; init; } = 32;
    public string BackgroundColor { get; init; } = "#0D73E8";
    public int CutPointPercent { get; init; } = 50;
    public string? CustomLogoPath { get; init; }

    public StopMotionLogoOptions Normalize() => this with
    {
        LogoStyle = LogoStyle is "Both" or "Light" or "Dark" or "Custom" ? LogoStyle : "Both",
        Pattern = Pattern is "Collage" or "Wave" or "Spiral" or "Explosion" ? Pattern : "Collage",
        Fps = Math.Clamp(Fps, 6, 18),
        LogoCount = Math.Clamp(LogoCount, 16, 48),
        BackgroundColor = TransitionCatalog.NormalizeHexColor(BackgroundColor, "#0D73E8"),
        CutPointPercent = Math.Clamp(CutPointPercent, 35, 65),
        CustomLogoPath = string.IsNullOrWhiteSpace(CustomLogoPath) ? null : CustomLogoPath.Trim()
    };
}
