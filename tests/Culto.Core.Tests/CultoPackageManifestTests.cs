using System.Text.Json;
using Culto.Core;
using Xunit;

public class CultoPackageManifestTests
{
    [Fact]
    public void NormalizeClampsPhraseEntranceAndPreservesAdaptableOptions()
    {
        var manifest = new CultoPackageManifest
        {
            Id = "frase-feliz-sabado-dima",
            Name = "Frase · ¡Feliz Sábado! + Logo",
            Kind = CultoPackageKind.LogoWeb,
            Entry = "index.html",
            SupportsPhraseOnce = true,
            DefaultEntranceMilliseconds = 2400,
            FullPhraseEntranceMilliseconds = 7300,
            Options =
            [
                new CultoPackageOptionDefinition
                {
                    Key = " playMode ",
                    Label = "Modo de reproducción",
                    Type = "CHOICE",
                    DefaultValue = "once",
                    ReplaysEntrance = true,
                    Choices =
                    [
                        new CultoPackageThemeOption { Id = "once", Label = "Frase 1 vez, luego solo logo" },
                        new CultoPackageThemeOption { Id = " ", Label = "Ignorar" }
                    ]
                },
                new CultoPackageOptionDefinition
                {
                    Key = "audioFull",
                    Type = "bool",
                    DefaultValue = "true"
                },
                new CultoPackageOptionDefinition
                {
                    Key = "customAudioPath",
                    Label = "Audio personalizado",
                    Type = "audio"
                },
                new CultoPackageOptionDefinition
                {
                    Key = "unknownType",
                    Type = "color"
                },
                new CultoPackageOptionDefinition
                {
                    Key = "   ",
                    Label = "Sin clave"
                }
            ]
        }.Normalize();

        Assert.True(manifest.SupportsPhraseOnce);
        Assert.Equal(7300, manifest.FullPhraseEntranceMilliseconds);
        Assert.Equal(4, manifest.Options.Count);

        var playMode = manifest.Options[0];
        Assert.Equal("playMode", playMode.Key);
        Assert.Equal("choice", playMode.Type);
        Assert.True(playMode.ReplaysEntrance);
        Assert.Single(playMode.Choices);

        var audioFull = manifest.Options[1];
        Assert.Equal("audioFull", audioFull.Label);
        Assert.Equal("bool", audioFull.Type);

        Assert.Equal("audio", manifest.Options[2].Type);
        Assert.Equal("text", manifest.Options[3].Type);
    }

    [Fact]
    public void NormalizeClampsOutOfRangeFullPhraseEntrance()
    {
        var tooShort = new CultoPackageManifest { Id = "short-pack", FullPhraseEntranceMilliseconds = 500 }.Normalize();
        var tooLong = new CultoPackageManifest { Id = "long-pack", FullPhraseEntranceMilliseconds = 99000 }.Normalize();
        var disabled = new CultoPackageManifest { Id = "off-pack", FullPhraseEntranceMilliseconds = 0 }.Normalize();

        Assert.Equal(1200, tooShort.FullPhraseEntranceMilliseconds);
        Assert.Equal(12000, tooLong.FullPhraseEntranceMilliseconds);
        Assert.Equal(0, disabled.FullPhraseEntranceMilliseconds);
    }

    [Fact]
    public void LogoPlaybackOptionsDoesNotSerializeTransientSkipFlag()
    {
        var options = new LogoPlaybackOptions
        {
            Mode = "Animated",
            AnimatedStyle = "web:frase-feliz-sabado-dima",
            PhraseMorphSkipPhrase = true,
            ExtensionSettings = new()
            {
                ["playMode"] = "once",
                ["audioFull"] = "true",
                ["audioLogoOnly"] = "false"
            }
        };

        var json = JsonSerializer.Serialize(options);
        Assert.DoesNotContain("PhraseMorphSkipPhrase", json);

        var roundTrip = JsonSerializer.Deserialize<LogoPlaybackOptions>(json);
        Assert.NotNull(roundTrip);
        Assert.False(roundTrip!.PhraseMorphSkipPhrase);
        Assert.Equal("once", roundTrip.GetExtensionSetting("playMode"));
        Assert.Equal("true", roundTrip.GetExtensionSetting("audioFull"));
        Assert.Equal("false", roundTrip.GetExtensionSetting("audioLogoOnly"));
    }

    [Fact]
    public void ExtractZipSafelyRejectsReservedWindowsDeviceNames()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "culto-zip-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var zipPath = Path.Combine(tempRoot, "reserved.zip");
            using (var zip = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("sub/CON.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("blocked");
            }
            var outDir = Path.Combine(tempRoot, "out");
            Assert.Throws<InvalidDataException>(() => CultoPackageArchive.ExtractZipSafely(zipPath, outDir));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }
}
