using Culto.Core;
using Xunit;

public class BibleVisualStyleTests
{
    [Fact]
    public void ReferenceTransitionCanFollowTextOrPersistAnIndependentChoice()
    {
        var legacy = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>("""{"Transition":"Cut"}""")!.Normalize();
        Assert.Null(legacy.ReferenceTransition);
        Assert.False(legacy.UsesTextTransition);
        var separate = (legacy with { ReferenceTransition = "TextFocus" }).Normalize();
        Assert.True(separate.UsesTextTransition);
        var restored = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>(System.Text.Json.JsonSerializer.Serialize(separate))!.Normalize();
        Assert.Equal("Cut", restored.Transition);
        Assert.Equal("TextFocus", restored.ReferenceTransition);
        Assert.Equal("Cut", (separate with { ReferenceTransition = "Cut" }).Normalize().ReferenceTransition);
        Assert.Null((separate with { ReferenceTransition = "Invalid" }).Normalize().ReferenceTransition);
        Assert.Equal("System", (separate with { Transition = "Invalid" }).Normalize().Transition);
    }

    [Fact]
    public void IndependentReferenceColorAndHiddenVersionSurvivePersistenceWithLegacyDefaults()
    {
        var legacy = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>("""{"TextColor":"#aabbcc"}""")!.Normalize();
        Assert.Null(legacy.ReferenceColor);
        Assert.True(legacy.ShowVersion);
        var style = legacy with { ReferenceColor = "#ffe08a", ShowVersion = false };
        var restored = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>(
            System.Text.Json.JsonSerializer.Serialize(style))!.Normalize();
        Assert.Equal("#FFE08A", restored.ReferenceColor);
        Assert.Equal("#AABBCC", restored.TextColor);
        Assert.False(restored.ShowVersion);
        Assert.Null((style with { ReferenceColor = "invalid" }).Normalize().ReferenceColor);
    }

    [Theory]
    [InlineData("TextRise")]
    [InlineData("TextLines")]
    [InlineData("TextFocus")]
    public void TextTransitionsSurviveNormalizationAndPersistence(string transition)
    {
        var style = new BibleVisualStyle { Transition = transition, TransitionMilliseconds = 650 }.Normalize();
        Assert.Equal(transition, style.Transition);
        var restored = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>(System.Text.Json.JsonSerializer.Serialize(style))!.Normalize();
        Assert.Equal(transition, restored.Transition);
        Assert.Equal(650, restored.TransitionMilliseconds);
    }

    [Fact]
    public void ReferenceFontIsOptionalAndNormalizesWithoutChangingThePassageFont()
    {
        var style = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>(
            """{"FontFamily":"Georgia","ReferenceFontFamily":" Arial "}""")!;
        var json = System.Text.Json.JsonSerializer.Serialize(style.Normalize());
        Assert.Contains("\"ReferenceFontFamily\":\"Arial\"", json);
        Assert.Equal("Georgia", style.Normalize().FontFamily);
        var legacy = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>("""{"FontFamily":"Georgia"}""")!;
        Assert.Equal(new BibleVisualStyle { FontFamily = "Georgia" }, legacy.Normalize());
    }

    [Fact]
    public void InvalidPersistedValuesFallBackToReadableSafeStyle()
    {
        var style = new BibleVisualStyle { FontFamily = "", FontSize = double.NaN, TextColor = "red",
            BackgroundColor = "invalid", BackgroundDim = double.PositiveInfinity, TextEffect = "Invalid",
            Alignment = "Invalid", Transition = "Invalid", TransitionMilliseconds = int.MaxValue };
        var value = style.Normalize();
        Assert.Equal("Segoe UI", value.FontFamily);
        Assert.Equal(76, value.FontSize);
        Assert.Equal("#FFFFFF", value.TextColor);
        Assert.Equal("#101722", value.BackgroundColor);
        Assert.Equal(.35, value.BackgroundDim);
        Assert.Equal("None", value.TextEffect);
        Assert.Equal("Center", value.Alignment);
        Assert.Equal("System", value.Transition);
        Assert.Equal(2000, value.TransitionMilliseconds);
        Assert.True(double.IsNaN(style.FontSize));
    }

    [Fact]
    public void NormalizationCreatesAnIndependentSnapshotAndRetainsChosenStyle()
    {
        var original = new BibleVisualStyle { FontFamily = " Georgia ", FontSize = 96, TextColor = "#aabbcc",
            Bold = true, Italic = true, Alignment = "Right", TextEffect = "Shadow", Transition = "Cut",
            BackgroundImagePath = "background.png", BackgroundDim = .6 };
        var copy = original.Normalize();
        original.FontFamily = "Arial";
        Assert.Equal("Georgia", copy.FontFamily);
        Assert.Equal("#AABBCC", copy.TextColor);
        Assert.Equal("background.png", copy.BackgroundImagePath);
        Assert.Equal("Right", copy.Alignment);
        Assert.Equal("Shadow", copy.TextEffect);
        Assert.Equal("Cut", copy.Transition);
        Assert.True(copy.Bold && copy.Italic);
        Assert.Equal(96, copy.FontSize);
    }

    [Fact]
    public void OpenBibleModeDefaultsOffAndNormalizesThemeAndDuration()
    {
        var legacy = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>("""{"FontFamily":"Georgia"}""")!.Normalize();
        Assert.False(legacy.OpenBibleMode);
        Assert.Equal("Cinema", legacy.OpenBibleTheme);
        Assert.Equal(2400, legacy.OpenBibleDurationMilliseconds);

        var custom = new BibleVisualStyle
        {
            OpenBibleMode = true,
            OpenBibleTheme = "Parchment",
            OpenBibleDurationMilliseconds = 3200,
            Transition = "TextRise"
        }.Normalize();
        Assert.True(custom.OpenBibleMode);
        Assert.Equal("Parchment", custom.OpenBibleTheme);
        Assert.Equal(3200, custom.OpenBibleDurationMilliseconds);
        Assert.False(custom.UsesTextTransition);

        var restored = System.Text.Json.JsonSerializer.Deserialize<BibleVisualStyle>(
            System.Text.Json.JsonSerializer.Serialize(custom))!.Normalize();
        Assert.Equal(custom, restored);

        var invalid = (custom with { OpenBibleTheme = "Unknown", OpenBibleDurationMilliseconds = 500 }).Normalize();
        Assert.Equal("Cinema", invalid.OpenBibleTheme);
        Assert.Equal(1400, invalid.OpenBibleDurationMilliseconds);
        var tooLong = (custom with { OpenBibleDurationMilliseconds = 99999 }).Normalize();
        Assert.Equal(4000, tooLong.OpenBibleDurationMilliseconds);
    }

    [Fact]
    public void BibleCatalogPopulatesChapterPageContextOnCues()
    {
        var doc = new BibleDocument
        {
            Name = "RVR1960",
            Verses =
            [
                new BibleVerse("Juan", 3, 15, "para que todo aquel que en él cree..."),
                new BibleVerse("Juan", 3, 16, "Porque de tal manera amó Dios al mundo..."),
                new BibleVerse("Juan", 3, 17, "Porque no envió Dios a su Hijo al mundo...")
            ]
        };
        var catalog = new BibleCatalog(doc);
        var cue = catalog.ToCue(doc.Verses[1]);
        Assert.NotNull(cue.BiblePage);
        Assert.Equal("Juan", cue.BiblePage!.Book);
        Assert.Equal(42, cue.BiblePage.BookIndex);
        Assert.Equal(3, cue.BiblePage.Chapter);
        Assert.Equal(16, cue.BiblePage.VerseStart);
        Assert.Equal(16, cue.BiblePage.VerseEnd);
        Assert.Equal(3, cue.BiblePage.ChapterVerses.Count);

        var copy = cue.Copy();
        Assert.Equal(cue.BiblePage, copy.BiblePage);
        var fromRef = catalog.TryBuildPageContextFromReference("Juan 3:16-17");
        Assert.NotNull(fromRef);
        Assert.Equal(16, fromRef!.VerseStart);
        Assert.Equal(17, fromRef.VerseEnd);
        Assert.Equal(66, BibleCatalog.CanonicalBooks.Count);
        Assert.Equal("Génesis", BibleCatalog.CanonicalBooks[0]);
        Assert.Equal("Juan", BibleCatalog.CanonicalBooks[42]);
        Assert.Equal("Apocalipsis", BibleCatalog.CanonicalBooks[65]);
    }
}
