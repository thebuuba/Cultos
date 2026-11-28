namespace Culto.Core;

public sealed record LayerAnimationEffectInfo(string Id, string EntranceLabel, string ExitLabel, string Category);

public sealed record LayerEasingInfo(string Id, string Name, string Description);

public static class SceneAnimationCatalog
{
    public static readonly IReadOnlyList<LayerAnimationEffectInfo> Effects =
    [
        new("None", "Sin efecto", "Sin efecto", "Básico"),
        new("Fade", "Fundido", "Fundido", "Básico"),
        new("Zoom", "Zoom suave", "Zoom suave", "Zoom"),
        new("ZoomOut", "Zoom de impacto (desde grande)", "Zoom hacia afuera", "Zoom"),
        new("Rise", "Desde abajo", "Hacia abajo", "Dirección"),
        new("DropDown", "Desde arriba", "Hacia arriba", "Dirección"),
        new("SlideLeft", "Desde la izquierda", "Hacia la izquierda", "Dirección"),
        new("SlideRight", "Desde la derecha", "Hacia la derecha", "Dirección"),
        new("ZoomDropDown", "Zoom rápido hacia abajo ↓", "Zoom rápido hacia abajo ↓", "Zoom + Movimiento"),
        new("ZoomRiseUp", "Zoom rápido hacia arriba ↑", "Zoom rápido hacia arriba ↑", "Zoom + Movimiento"),
        new("ZoomLeft", "Zoom desde la izquierda →", "Zoom hacia la izquierda ←", "Zoom + Movimiento"),
        new("ZoomRight", "Zoom desde la derecha ←", "Zoom hacia la derecha →", "Zoom + Movimiento"),
        new("Slam", "Golpe / Aterrizaje (Slam)", "Retirada de impacto", "Impacto"),
        new("PopBounce", "Aparición elástica (Pop)", "Encoger rápido", "Impacto"),
        new("SpinZoom", "Giro + Zoom", "Giro + Salida", "Creativo"),
        new("BlurFocus", "Enfoque cinematográfico", "Desenfoque al salir", "Creativo")
    ];

    public static readonly IReadOnlyList<LayerEasingInfo> Easings =
    [
        new("Smooth", "Suave", "Desaceleración elegante clásica"),
        new("FastSnap", "Rápido / Enérgico", "Entrada veloz con frenado firme"),
        new("Impact", "Impacto / Choque", "Acelera hasta chocar y se asienta con pulso firme"),
        new("Bounce", "Rebote", "Rebote físico suave al llegar a su lugar"),
        new("Elastic", "Elástico / Resorte", "Oscilación viva tipo resorte moderno")
    ];

    private static readonly HashSet<string> ValidEffects = Effects.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
    private static readonly HashSet<string> ValidEasings = Easings.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

    public static bool IsEffect(string? effect) => effect is not null && ValidEffects.Contains(effect);
    public static bool IsEasing(string? easing) => easing is not null && ValidEasings.Contains(easing);
}

public sealed record SceneAnimationOptions
{
    public string Entrance { get; set; } = "None";
    public string Exit { get; set; } = "None";
    public string Easing { get; set; } = "Smooth";
    public int IntensityPercent { get; set; } = 100;
    public int DurationMilliseconds { get; set; } = 600;
    public int DelayMilliseconds { get; set; }
    public int HoldMilliseconds { get; set; }

    public void Validate()
    {
        if (!SceneAnimationCatalog.IsEffect(Entrance) || !SceneAnimationCatalog.IsEffect(Exit))
            throw new ArgumentException("El efecto de animación no es válido.");
        if (!SceneAnimationCatalog.IsEasing(Easing))
            throw new ArgumentException("La curva de velocidad de la animación no es válida.");
        if (IntensityPercent is < 25 or > 250)
            throw new ArgumentException("La intensidad de la animación debe estar entre 25% y 250%.");
        if (DurationMilliseconds is < 100 or > 3000 || DelayMilliseconds is < 0 or > 10000
            || HoldMilliseconds is < 0 or > 3600000)
            throw new ArgumentException("Revisa la duración, demora y permanencia de la animación.");
    }
}

public readonly record struct SceneAnimationSample(
    double Opacity,
    double OffsetX,
    double OffsetY,
    double Scale,
    bool Complete,
    double RotationDelta = 0,
    double BlurRadius = 0);

public readonly record struct SceneImpactPulse(double Scale, double ShakeX, double ShakeY);

public static class SceneAnimationTimeline
{
    public static SceneAnimationSample SampleEntry(SceneAnimationOptions options, double elapsedMilliseconds)
    {
        Validate(options, elapsedMilliseconds);
        var elapsed = Math.Max(0, elapsedMilliseconds) - options.DelayMilliseconds;
        if (elapsed < 0) return Effect(options.Entrance, 1, 0, options.IntensityPercent / 100.0, false) with { Opacity = 0 };
        var entranceDuration = options.Entrance == "None" ? 0 : options.DurationMilliseconds;
        if (elapsed < entranceDuration)
        {
            var progress = elapsed / entranceDuration;
            var eased = Ease(progress, options.Easing);
            return Effect(options.Entrance, 1 - eased, progress, options.IntensityPercent / 100.0, false);
        }
        if (options.HoldMilliseconds > 0 && options.Exit != "None")
        {
            var exitElapsed = elapsed - entranceDuration - options.HoldMilliseconds;
            return exitElapsed < 0 ? new(1, 0, 0, 1, false) : SampleExit(options, exitElapsed);
        }
        return new(1, 0, 0, 1, true);
    }

    public static SceneAnimationSample SampleExit(SceneAnimationOptions options, double elapsedMilliseconds)
    {
        Validate(options, elapsedMilliseconds);
        if (options.Exit == "None") return new(1, 0, 0, 1, true);
        var progress = Math.Clamp(elapsedMilliseconds / options.DurationMilliseconds, 0, 1);
        var eased = Ease(progress, options.Easing);
        return Effect(options.Exit, eased, 1 - progress, options.IntensityPercent / 100.0, progress >= 1);
    }

    /// <summary>
    /// Computes the total entrance duration across all visible layers so timeline scrubbers
    /// span every object's arrival and collision point cleanly.
    /// </summary>
    public static int TotalEntranceDurationMilliseconds(SceneComposition scene)
    {
        int max = 0;
        foreach (var layer in scene.Layers)
        {
            if (!layer.Visible) continue;
            int dur = layer.Animation.Entrance == "None" ? 0 : layer.Animation.DurationMilliseconds;
            max = Math.Max(max, layer.Animation.DelayMilliseconds + dur);
        }
        return Math.Max(300, max);
    }

    /// <summary>
    /// Evaluates a subtle collision pulse when layers with Impact/Slam easing converge.
    /// </summary>
    public static SceneImpactPulse SampleSceneImpact(SceneComposition scene, double elapsedMilliseconds)
    {
        if (!scene.ImpactOnMeet || elapsedMilliseconds < 0) return new(1, 0, 0);
        double bestScale = 1, bestX = 0, bestY = 0;
        foreach (var layer in scene.Layers)
        {
            if (!layer.Visible || layer.Animation.Entrance == "None") continue;
            bool impactful = layer.Animation.Easing == "Impact" || layer.Animation.Entrance is "Slam" or "ZoomDropDown" or "ZoomRiseUp";
            if (!impactful) continue;
            // Collision occurs around 72% for Impact curves or 90% for other punchy curves.
            double hitFraction = layer.Animation.Easing == "Impact" ? 0.72 : 0.88;
            double hitTime = layer.Animation.DelayMilliseconds + layer.Animation.DurationMilliseconds * hitFraction;
            double dt = elapsedMilliseconds - hitTime;
            if (dt < 0 || dt > 220) continue;
            double t = dt / 220.0;
            double env = Math.Pow(1 - t, 2.2);
            double wave = Math.Sin(t * Math.PI * 3.0);
            double pulseScale = 1.0 + 0.022 * env * Math.Abs(Math.Sin(t * Math.PI * 1.5));
            if (pulseScale > bestScale)
            {
                bestScale = pulseScale;
                bestY = 6.0 * env * wave;
                bestX = 2.0 * env * Math.Cos(t * Math.PI * 4.0);
            }
        }
        return new(bestScale, bestX, bestY);
    }

    private static double Ease(double p, string easing)
    {
        p = Math.Clamp(p, 0, 1);
        return easing switch
        {
            "FastSnap" => 1 - Math.Pow(1 - p, 5),
            "Impact" => EaseImpact(p),
            "Bounce" => EaseOutBounce(p),
            "Elastic" => p >= 1 ? 1 : p <= 0 ? 0 : 1 - Math.Pow(2, -8 * p) * Math.Cos(p * Math.PI * 3.5),
            _ => 1 - Math.Pow(1 - p, 3)
        };
    }

    private static double EaseImpact(double p)
    {
        const double hit = 0.72;
        if (p <= hit)
        {
            double u = p / hit;
            return u * u * u;
        }
        double v = (p - hit) / (1.0 - hit);
        return 1.0 + 0.08 * Math.Sin(v * Math.PI * 1.5) * (1.0 - v);
    }

    private static double EaseOutBounce(double x)
    {
        const double n1 = 7.5625, d1 = 2.75;
        if (x < 1 / d1) return n1 * x * x;
        if (x < 2 / d1) { x -= 1.5 / d1; return n1 * x * x + 0.75; }
        if (x < 2.5 / d1) { x -= 2.25 / d1; return n1 * x * x + 0.9375; }
        x -= 2.625 / d1; return n1 * x * x + 0.984375;
    }

    private static SceneAnimationSample Effect(string effect, double amount, double linearVisible, double k, bool complete)
    {
        // Preserve exact legacy math for the 5 original effects when k == 1 and amount >= 0.
        double clampedFade = Math.Clamp(1 - Math.Max(0, amount), 0, 1);
        double fastOpaque = effect == "None" ? 1 : Math.Clamp(linearVisible / 0.25, 0, 1);

        return effect switch
        {
            "None" => new(1, 0, 0, 1, complete),
            "Fade" => new(clampedFade, 0, 0, 1, complete),
            "Rise" => new(clampedFade, 0, 0.12 * k * amount, 1, complete),
            "DropDown" => new(clampedFade, 0, -0.22 * k * amount, 1, complete),
            "SlideLeft" => new(clampedFade, -0.12 * k * amount, 0, 1, complete),
            "SlideRight" => new(clampedFade, 0.22 * k * amount, 0, 1, complete),
            "Zoom" => new(clampedFade, 0, 0, Math.Max(0.15, 1 - 0.1 * k * amount), complete),
            "ZoomOut" => new(fastOpaque, 0, 0, Math.Max(0.15, 1 + 0.50 * k * amount), complete),
            "ZoomDropDown" => new(fastOpaque, 0, -0.34 * k * amount, Math.Max(0.15, 1 + 0.52 * k * amount), complete),
            "ZoomRiseUp" => new(fastOpaque, 0, 0.34 * k * amount, Math.Max(0.15, 1 + 0.44 * k * amount), complete),
            "ZoomLeft" => new(fastOpaque, -0.36 * k * amount, 0, Math.Max(0.15, 1 + 0.42 * k * amount), complete),
            "ZoomRight" => new(fastOpaque, 0.36 * k * amount, 0, Math.Max(0.15, 1 + 0.42 * k * amount), complete),
            "Slam" => new(fastOpaque, 0, 0, Math.Max(0.15, 1 + 0.85 * k * amount), complete, BlurRadius: Math.Max(0, amount) * 14 * k),
            "PopBounce" => new(fastOpaque, 0, 0, Math.Max(0.12, 1 - 0.65 * k * amount), complete),
            "SpinZoom" => new(fastOpaque, 0, 0, Math.Max(0.15, 1 - 0.35 * k * amount), complete, RotationDelta: -24 * k * amount),
            "BlurFocus" => new(clampedFade, 0, 0, Math.Max(0.15, 1 + 0.08 * k * amount), complete, BlurRadius: Math.Max(0, amount) * 20 * k),
            _ => new(clampedFade, 0, 0, 1, complete)
        };
    }

    private static void Validate(SceneAnimationOptions options, double elapsedMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!double.IsFinite(elapsedMilliseconds)) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
    }
}
