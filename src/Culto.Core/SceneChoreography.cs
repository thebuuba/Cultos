namespace Culto.Core;

public sealed record SceneChoreographyPreset(string Id, string Name, string Description);

/// <summary>
/// One-click multi-object choreography presets that animate layers independently
/// and settle them permanently on screen (HoldMilliseconds = 0) until the operator switches scenes.
/// </summary>
public static class SceneChoreography
{
    public static readonly IReadOnlyList<SceneChoreographyPreset> Presets =
    [
        new("logo_clash", "⚡ Choque: Logo ↓ + Fondo ↑", "El fondo entra con zoom rápido hacia arriba y el objeto frontal cae con zoom rápido hacia abajo hasta chocar en el centro y quedarse fijos."),
        new("side_converge", "↔ Convergencia ← →", "Los objetos entran con zoom desde izquierda y derecha chocando en el centro."),
        new("slam_title", "🎯 Impacto Slam + Fondo", "El fondo enfoca rápido y el objeto principal aterriza con un golpe firme 120 ms después."),
        new("worship_cascade", "✨ Cascada suave", "Cada capa entra escalonada con enfoque cinematográfico suave ideal para adoración.")
    ];

    public static void Apply(SceneComposition scene, string presetId)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Layers.Count == 0) return;

        switch (presetId)
        {
            case "logo_clash":
                scene.ImpactOnMeet = true;
                for (int i = 0; i < scene.Layers.Count; i++)
                {
                    bool isBackground = i == 0 && scene.Layers.Count > 1;
                    scene.Layers[i].Animation = new SceneAnimationOptions
                    {
                        Entrance = isBackground ? "ZoomRiseUp" : "ZoomDropDown",
                        Exit = isBackground ? "ZoomDropDown" : "ZoomRiseUp",
                        Easing = "Impact",
                        IntensityPercent = isBackground ? 140 : 165,
                        DurationMilliseconds = 480,
                        DelayMilliseconds = 0,
                        HoldMilliseconds = 0
                    };
                }
                break;

            case "side_converge":
                scene.ImpactOnMeet = true;
                for (int i = 0; i < scene.Layers.Count; i++)
                {
                    bool left = i % 2 == 0;
                    scene.Layers[i].Animation = new SceneAnimationOptions
                    {
                        Entrance = left ? "ZoomLeft" : "ZoomRight",
                        Exit = left ? "ZoomLeft" : "ZoomRight",
                        Easing = "Impact",
                        IntensityPercent = 145,
                        DurationMilliseconds = 500,
                        DelayMilliseconds = 0,
                        HoldMilliseconds = 0
                    };
                }
                break;

            case "slam_title":
                scene.ImpactOnMeet = true;
                for (int i = 0; i < scene.Layers.Count; i++)
                {
                    bool isBackground = i == 0 && scene.Layers.Count > 1;
                    scene.Layers[i].Animation = new SceneAnimationOptions
                    {
                        Entrance = isBackground ? "BlurFocus" : "Slam",
                        Exit = "Fade",
                        Easing = isBackground ? "FastSnap" : "Impact",
                        IntensityPercent = isBackground ? 110 : 140,
                        DurationMilliseconds = isBackground ? 420 : 460,
                        DelayMilliseconds = isBackground ? 0 : 120 * i,
                        HoldMilliseconds = 0
                    };
                }
                break;

            case "worship_cascade":
                scene.ImpactOnMeet = false;
                for (int i = 0; i < scene.Layers.Count; i++)
                {
                    bool isBackground = i == 0 && scene.Layers.Count > 1;
                    scene.Layers[i].Animation = new SceneAnimationOptions
                    {
                        Entrance = isBackground ? "BlurFocus" : "Rise",
                        Exit = "Fade",
                        Easing = "Smooth",
                        IntensityPercent = 100,
                        DurationMilliseconds = 750,
                        DelayMilliseconds = i * 180,
                        HoldMilliseconds = 0
                    };
                }
                break;

            default:
                throw new ArgumentException("La coreografía no existe.", nameof(presetId));
        }
    }
}
