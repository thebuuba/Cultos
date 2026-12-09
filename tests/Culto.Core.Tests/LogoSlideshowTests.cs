using Culto.Core;
using Xunit;

public class LogoSlideshowTests
{
    [Fact]
    public void StartsAtSelectedImageAndHoldsForFullIntervalAfterTransition()
    {
        var slideshow = new LogoSlideshow();
        Assert.Equal("b.png", slideshow.Start(["a.png", "b.png", "c.png"], "b.png", new() { IntervalSeconds = 2 }));
        Assert.Null(slideshow.Advance(0, true));
        Assert.Null(slideshow.Advance(800, true));
        Assert.Null(slideshow.Advance(1000, false));
        Assert.Null(slideshow.Advance(2999, false));
        Assert.Equal("c.png", slideshow.Advance(3000, false));
        Assert.Null(slideshow.Advance(3200, true));
        Assert.Null(slideshow.Advance(3300, false));
        Assert.Equal("a.png", slideshow.Advance(5300, false));
    }

    [Fact]
    public void LateTickAdvancesOnlyOneImageAndStartsANewHold()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png", "c.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        Assert.Equal("b.png", slideshow.Advance(50000, false));
        Assert.Null(slideshow.Advance(50001, false));
        Assert.Null(slideshow.Advance(51000, false));
        Assert.Equal("c.png", slideshow.Advance(51001, false));
    }

    [Fact]
    public void StopAndRestartDiscardThePreviousCountdown()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        slideshow.Stop();
        Assert.False(slideshow.IsRunning);
        Assert.Null(slideshow.CurrentPath);
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Equal("new.png", slideshow.Start(["new.png", "other.png"], null, new() { IntervalSeconds = 2 }));
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Null(slideshow.Advance(3000, false));
        Assert.Equal("other.png", slideshow.Advance(4000, false));
    }

    [Fact]
    public void OlderClockSamplesDoNotOverwriteTheCurrentCountdown()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(1000, false);
        Assert.Null(slideshow.Advance(500, true));
        Assert.Equal("b.png", slideshow.Advance(2000, false));
    }

    [Fact]
    public void ATransitionDuringTheHoldRestartsTheHoldWhenComplete()
    {
        var slideshow = new LogoSlideshow();
        slideshow.Start(["a.png", "b.png"], null, new() { IntervalSeconds = 1 });
        slideshow.Advance(0, false);
        slideshow.Advance(900, true);
        Assert.Null(slideshow.Advance(1100, false));
        Assert.Null(slideshow.Advance(2000, false));
        Assert.Equal("b.png", slideshow.Advance(2100, false));
    }

    [Fact]
    public void ListAndTimingAreSnapshotsAndMissingSelectionUsesFirstImage()
    {
        var paths = new List<string> { "a.png", "", "A.PNG", "b.png" };
        var options = new LogoPlaybackOptions { IntervalSeconds = 1 };
        var slideshow = new LogoSlideshow();
        Assert.Equal("a.png", slideshow.Start(paths, "missing.png", options));
        paths.Clear();
        options.IntervalSeconds = 60;
        slideshow.Advance(0, false);
        Assert.Equal("b.png", slideshow.Advance(1000, false));
        slideshow.Advance(1100, false);
        Assert.Equal("a.png", slideshow.Advance(2100, false));
    }

    [Fact]
    public void EmptyListStopsAndSingleImageNeverTransitionsToItself()
    {
        var slideshow = new LogoSlideshow();
        Assert.Equal("a.png", slideshow.Start(["a.png"], "A.PNG", new()));
        Assert.True(slideshow.IsRunning);
        Assert.Null(slideshow.Advance(0, false));
        Assert.Null(slideshow.Advance(long.MaxValue, false));
        Assert.Null(slideshow.Start([], null, new()));
        Assert.False(slideshow.IsRunning);
        Assert.Null(slideshow.CurrentPath);
    }

    [Theory]
    [InlineData(-10, 0, 1, 100)]
    [InlineData(4000, 5000, 3600, 3000)]
    [InlineData(1.5, 250, 1.5, 250)]
    [InlineData(double.NaN, 300, 10, 300)]
    [InlineData(double.PositiveInfinity, 300, 10, 300)]
    public void OptionsNormalizeWithoutChangingTheSource(double seconds, int transition, double expectedSeconds, int expectedTransition)
    {
        var source = new LogoPlaybackOptions { IntervalSeconds = seconds, TransitionMilliseconds = transition };
        var normalized = source.Normalize();
        Assert.Equal(expectedSeconds, normalized.IntervalSeconds);
        Assert.Equal(expectedTransition, normalized.TransitionMilliseconds);
        Assert.Equal(seconds, source.IntervalSeconds);
        Assert.Equal(transition, source.TransitionMilliseconds);
    }

    [Fact]
    public void AnimatedLogoOptionsNormalizeWithNeutralPublicDefaultsAndOpenExtensionStyles()
    {
        var raw = new LogoPlaybackOptions
        {
            Mode = "animated",
            AnimatedStyle = "  web:mi-logo-custom  ",
            AnimatedTheme = "Midnight",
            EntranceMilliseconds = 9000,
            ShowChurchText = true,
            ChurchName = "  " + new string('B', 80) + "  ",
            GlowIntensity = 5,
            ImpactStrength = 150,
            CustomSymbolPath = "   "
        };
        var normalized = raw.Normalize();
        Assert.Equal("Animated", normalized.Mode);
        Assert.True(normalized.IsAnimated);
        Assert.True(normalized.IsWebStyle);
        Assert.Equal("web:mi-logo-custom", normalized.AnimatedStyle);
        Assert.Equal(5000, normalized.EntranceMilliseconds);
        Assert.Equal(60, normalized.ChurchName.Length);
        Assert.Equal(20, normalized.GlowIntensity);
        Assert.Equal(100, normalized.ImpactStrength);
        Assert.Null(normalized.CustomSymbolPath);

        var withExt = normalized.WithExtensionSetting("theme", "gold");
        Assert.Equal("gold", withExt.GetExtensionSetting("theme"));
        Assert.Equal("fallback", withExt.GetExtensionSetting("missing", "fallback"));

        var legacy = System.Text.Json.JsonSerializer.Deserialize<LogoPlaybackOptions>(
            """{"IntervalSeconds":12,"TransitionMilliseconds":400}""")!.Normalize();
        Assert.Equal("Images", legacy.Mode);
        Assert.False(legacy.IsAnimated);
        Assert.True(legacy.IsCleanFade);
        Assert.Equal(LogoPlaybackOptions.BuiltInCleanFadeStyle, legacy.AnimatedStyle);
        Assert.Equal("", legacy.ChurchName);
        Assert.True(legacy.UseAnimatedExit);
        Assert.Equal(1150, legacy.ExitMilliseconds);

        var clampedExit = new LogoPlaybackOptions { ExitMilliseconds = 100, UseAnimatedExit = false }.Normalize();
        Assert.False(clampedExit.UseAnimatedExit);
        Assert.Equal(400, clampedExit.ExitMilliseconds);
        var clampedExitHigh = new LogoPlaybackOptions { ExitMilliseconds = 9000 }.Normalize();
        Assert.Equal(3000, clampedExitHigh.ExitMilliseconds);
    }

    [Fact]
    public void CultoPackageArchivePackagesInstallsBacksUpAndBlocksZipSlip()
    {
        var root = Path.Combine(Path.GetTempPath(), "CultoPackTests-" + Guid.NewGuid().ToString("N"));
        var srcDir = Path.Combine(root, "src-pack");
        var packagesDir = Path.Combine(root, "Paquetes");
        var restoredDir = Path.Combine(root, "Restored");
        Directory.CreateDirectory(srcDir);
        try
        {
            var manifest = new CultoPackageManifest
            {
                Id = "mi-logo-prueba",
                Name = "Logo HTML de Prueba",
                Kind = CultoPackageKind.LogoWeb,
                Entry = "index.html",
                Themes = [new() { Id = "royal", Label = "Azul Real" }]
            };
            File.WriteAllText(Path.Combine(srcDir, CultoPackageArchive.ManifestFileName),
                System.Text.Json.JsonSerializer.Serialize(manifest, CultoPackageArchive.JsonOptions));
            File.WriteAllText(Path.Combine(srcDir, "index.html"), "<html><body>OK</body></html>");

            var packPath = Path.Combine(root, "mi-logo-prueba.cultopack");
            CultoPackageArchive.CreatePackageZip(srcDir, packPath);
            Assert.True(File.Exists(packPath));

            var installedDir = CultoPackageArchive.InstallFromZip(packPath, packagesDir, out var loadedManifest);
            Assert.Equal("mi-logo-prueba", loadedManifest.Id);
            Assert.True(File.Exists(Path.Combine(installedDir, "index.html")));

            var backupPath = Path.Combine(root, "respaldo.cultobackup");
            CultoPackageArchive.CreateBackupZip(packagesDir, backupPath);
            int restored = CultoPackageArchive.RestoreBackupZip(backupPath, restoredDir);
            Assert.True(restored >= 2);
            Assert.True(File.Exists(Path.Combine(restoredDir, "Logos", "mi-logo-prueba", "index.html")));

            // Security: Zip-Slip traversal entry must be rejected cleanly
            var maliciousZip = Path.Combine(root, "evil.zip");
            using (var zip = System.IO.Compression.ZipFile.Open(maliciousZip, System.IO.Compression.ZipArchiveMode.Create))
            {
                var badEntry = zip.CreateEntry("../escape.txt");
                using var w = new StreamWriter(badEntry.Open());
                w.Write("nope");
            }
            Assert.Throws<InvalidDataException>(() => CultoPackageArchive.ExtractZipSafely(maliciousZip, restoredDir));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
