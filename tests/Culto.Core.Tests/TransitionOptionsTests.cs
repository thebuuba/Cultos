using System.Text.Json;
using Culto.Core;
using Xunit;

namespace Culto.Core.Tests;

public sealed class TransitionOptionsTests
{
    [Theory]
    [InlineData("Cut")]
    [InlineData("Dissolve")]
    [InlineData("Slide")]
    [InlineData("Swipe")]
    [InlineData("Zoom")]
    [InlineData("FadeToColor")]
    [InlineData("LumaWipe")]
    [InlineData("Stinger")]
    [InlineData("StopMotionLogos")]
    [InlineData("Blur")]
    [InlineData("LightLeak")]
    [InlineData("Cube3D")]
    [InlineData("Split")]
    [InlineData("Move")]
    public void NormalizePreservesAllCatalogKinds(string kind)
    {
        var options = new TransitionOptions { Kind = kind }.Normalize();
        Assert.Equal(kind, options.Kind);
        Assert.True(TransitionCatalog.IsValidKind(kind));
        Assert.False(string.IsNullOrWhiteSpace(TransitionCatalog.DisplayName(kind)));
    }

    [Fact]
    public void NormalizeClampsAndSanitizesAllSubOptions()
    {
        var raw = new TransitionOptions
        {
            Kind = "Unknown",
            Direction = "Diagonal",
            SwipeMode = "Sideways",
            Luma = new LumaWipeOptions { MaskId = "  ", Softness = 5.0, Invert = true },
            ColorFade = new FadeToColorOptions { Color = "not-a-color", PeakPoint = 0.01 },
            Stinger = new StingerOptions { Mode = "Weird", BuiltInStyle = "Nope", AccentColor = "#abcdef", CutPointPercent = 99, AudioVolume = 200 },
            Blur = new BlurTransitionOptions { Style = "Invalid", Intensity = 5 },
            LightLeak = new LightLeakOptions { Color = "#123456", Angle = -30, Intensity = 150 },
            ThreeD = new ThreeDTransitionOptions { Style = "Sphere", Perspective = 10 },
            Split = new SplitTransitionOptions { Orientation = "Diagonal", Reverse = true, DepthZoom = 90 }
        };

        var normalized = raw.Normalize();
        Assert.Equal("Dissolve", normalized.Kind);
        Assert.Equal("Left", normalized.Direction);
        Assert.Equal("In", normalized.SwipeMode);
        Assert.Equal("watercolor.png", normalized.Luma.MaskId);
        Assert.Equal(1.0, normalized.Luma.Softness);
        Assert.True(normalized.Luma.Invert);
        Assert.Equal("#000000", normalized.ColorFade.Color);
        Assert.Equal(0.15, normalized.ColorFade.PeakPoint);
        Assert.Equal("BuiltInLogo", normalized.Stinger.Mode);
        Assert.Equal("Ribbon", normalized.Stinger.BuiltInStyle);
        Assert.Equal("#ABCDEF", normalized.Stinger.AccentColor);
        Assert.Equal(85, normalized.Stinger.CutPointPercent);
        Assert.Equal(100, normalized.Stinger.AudioVolume);
        Assert.Equal("RackFocus", normalized.Blur.Style);
        Assert.Equal(10, normalized.Blur.Intensity);
        Assert.Equal("#123456", normalized.LightLeak.Color);
        Assert.Equal(330, normalized.LightLeak.Angle);
        Assert.Equal(100, normalized.LightLeak.Intensity);
        Assert.Equal("Cube", normalized.ThreeD.Style);
        Assert.Equal(25, normalized.ThreeD.Perspective);
        Assert.Equal("Horizontal", normalized.Split.Orientation);
        Assert.True(normalized.Split.Reverse);
        Assert.Equal(15, normalized.Split.DepthZoom);
    }

    [Fact]
    public void LegacyJsonDeserializesWithDefaultNewOptions()
    {
        const string legacyJson = """
        {
          "Kind": "Slide",
          "DurationMilliseconds": 600,
          "AudioFadeOutMilliseconds": 250,
          "AudioFadeInMilliseconds": 250
        }
        """;

        var loaded = JsonSerializer.Deserialize<TransitionOptions>(legacyJson)!.Normalize();
        Assert.Equal("Slide", loaded.Kind);
        Assert.Equal("Left", loaded.Direction);
        Assert.Equal("watercolor.png", loaded.Luma.MaskId);
        Assert.Equal("#000000", loaded.ColorFade.Color);
        Assert.Equal("BuiltInLogo", loaded.Stinger.Mode);
        Assert.Equal("Cube", loaded.ThreeD.Style);
        Assert.Equal(new TransitionOptions { Kind = "Slide", DurationMilliseconds = 600 }, loaded);
    }
}
