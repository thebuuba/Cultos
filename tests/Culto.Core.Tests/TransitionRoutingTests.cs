using System.Text.Json;
using Culto.Core;
using Xunit;

namespace Culto.Core.Tests;

public sealed class TransitionRoutingTests
{
    private static readonly TransitionOptions SystemDefault = new()
    {
        Kind = "Dissolve",
        DurationMilliseconds = 300,
        AudioFadeOutMilliseconds = 250,
        AudioFadeInMilliseconds = 250
    };

    private static readonly TransitionPreset VideoPreset = new()
    {
        Id = "p-video",
        Name = "Video suave",
        Options = new TransitionOptions
        {
            Kind = "LightLeak",
            DurationMilliseconds = 750,
            AudioFadeOutMilliseconds = 800,
            AudioFadeInMilliseconds = 400
        }
    };

    private static readonly TransitionPreset StingerPreset = new()
    {
        Id = "p-stinger",
        Name = "Stinger Iglesia",
        Options = new TransitionOptions
        {
            Kind = "Stinger",
            DurationMilliseconds = 900,
            AudioFadeOutMilliseconds = 300,
            AudioFadeInMilliseconds = 300
        }
    };

    private static readonly TransitionPreset ScenePreset = new()
    {
        Id = "p-scene",
        Name = "Zoom escena",
        Options = new TransitionOptions
        {
            Kind = "Zoom",
            DurationMilliseconds = 450,
            AudioFadeOutMilliseconds = 100,
            AudioFadeInMilliseconds = 100
        }
    };

    [Fact]
    public void PriorityFollowsSceneThenOrderThenCategoryThenSystem()
    {
        var presets = new[] { VideoPreset, StingerPreset, ScenePreset };
        var routing = new TransitionRouting
        {
            Enabled = true,
            Video = TransitionBinding.ForPreset(VideoPreset.Id),
            Blackout = TransitionBinding.ForKind("Cut")
        };

        var videoCue = new Cue { Kind = CueKind.Video, Title = "Intro" };
        var orderVideoCue = new Cue
        {
            Kind = CueKind.Video,
            Title = "Especial",
            TransitionOverride = TransitionBinding.ForPreset(StingerPreset.Id)
        };

        // 1. SceneTile preset beats Order and Category
        var fromScene = TransitionResolver.Resolve(
            SystemDefault, presets, routing,
            cue: orderVideoCue,
            scenePresetId: ScenePreset.Id,
            sceneLabel: "Bienvenida");
        Assert.Equal("Zoom", fromScene.Options.Kind);
        Assert.Equal(450, fromScene.Options.DurationMilliseconds);
        Assert.Equal("Escena: Bienvenida", fromScene.SourceLabel);

        // 2. Order override beats Category
        var fromOrder = TransitionResolver.Resolve(SystemDefault, presets, routing, cue: orderVideoCue);
        Assert.Equal("Stinger", fromOrder.Options.Kind);
        Assert.Equal("Stinger Iglesia", fromOrder.EffectLabel);
        Assert.Equal("Orden", fromOrder.SourceLabel);

        // 3. Category rule beats System default
        var fromCategory = TransitionResolver.Resolve(SystemDefault, presets, routing, cue: videoCue);
        Assert.Equal("LightLeak", fromCategory.Options.Kind);
        Assert.Equal(750, fromCategory.Options.DurationMilliseconds);
        Assert.Equal(800, fromCategory.Options.AudioFadeOutMilliseconds);
        Assert.Equal("Videos", fromCategory.SourceLabel);

        // 4. Quick kind binding preserves system timing
        var blackout = TransitionResolver.Resolve(SystemDefault, presets, routing, blackout: true);
        Assert.Equal("Cut", blackout.Options.Kind);
        Assert.Equal(250, blackout.Options.AudioFadeOutMilliseconds);
        Assert.Equal("Fondo negro", blackout.SourceLabel);

        // 5. Unconfigured category falls back to System default
        var imageCue = new Cue { Kind = CueKind.Image, Title = "Anuncio" };
        var fallback = TransitionResolver.Resolve(SystemDefault, presets, routing, cue: imageCue);
        Assert.Equal(SystemDefault, fallback.Options);
        Assert.Equal("Sistema", fallback.SourceLabel);
    }

    [Fact]
    public void BibleSeparatesEntryFromVerseToVerse()
    {
        var presets = new[] { VideoPreset };
        var routing = new TransitionRouting
        {
            Enabled = true,
            BibleEntry = TransitionBinding.ForPreset(VideoPreset.Id)
        };
        var bibleStyle = new BibleVisualStyle
        {
            Transition = "TextLines",
            TransitionMilliseconds = 550
        };
        var verse = new Cue { Kind = CueKind.Bible, Reference = "Juan 3:16", Body = "Porque de tal manera..." };

        // Entering Bible from another screen uses BibleEntry rule
        var entry = TransitionResolver.Resolve(SystemDefault, presets, routing, bibleStyle, cue: verse, alreadyOnBible: false);
        Assert.True(entry.IsBibleEntry);
        Assert.False(entry.IsBibleVerseChange);
        Assert.Equal("LightLeak", entry.Options.Kind);
        Assert.Equal(750, entry.Options.DurationMilliseconds);

        // Moving to next verse while already on Bible uses BibleStyle verse transition
        var nextVerse = TransitionResolver.Resolve(SystemDefault, presets, routing, bibleStyle, cue: verse, alreadyOnBible: true);
        Assert.False(nextVerse.IsBibleEntry);
        Assert.True(nextVerse.IsBibleVerseChange);
        Assert.Equal("Cut", nextVerse.Options.Kind);
        Assert.Equal(550, nextVerse.Options.DurationMilliseconds);
        Assert.Equal("Entrada por líneas", nextVerse.EffectLabel);
    }

    [Fact]
    public void GlobalModeBypassesCategoryAndOrderOverrides()
    {
        var presets = new[] { VideoPreset, StingerPreset };
        var routing = new TransitionRouting
        {
            Enabled = false,
            Video = TransitionBinding.ForPreset(VideoPreset.Id)
        };
        var cue = new Cue
        {
            Kind = CueKind.Video,
            TransitionOverride = TransitionBinding.ForPreset(StingerPreset.Id)
        };

        var resolved = TransitionResolver.Resolve(SystemDefault, presets, routing, cue: cue);
        Assert.Equal(SystemDefault, resolved.Options);
        Assert.Equal("Sistema (global)", resolved.SourceLabel);
    }

    [Fact]
    public void AnimatedLogoKeepsDedicatedEntrance()
    {
        var routing = new TransitionRouting { Enabled = true, Logo = TransitionBinding.ForKind("Cut") };
        var logoOpts = new LogoPlaybackOptions { Mode = "Animated", AnimatedStyle = "RadiantSlam", EntranceMilliseconds = 2400 };

        var resolved = TransitionResolver.Resolve(SystemDefault, [], routing, logoOptions: logoOpts, logo: true);
        Assert.Equal("Dissolve", resolved.Options.Kind);
        Assert.Equal(2400, resolved.Options.DurationMilliseconds);
        Assert.Equal("Logo animado", resolved.EffectLabel);

        var prevLabelResolver = TransitionResolver.AnimatedLogoLabelResolver;
        var prevEntranceResolver = LogoPlaybackOptions.EffectiveEntranceResolver;
        try
        {
            TransitionResolver.AnimatedLogoLabelResolver = id => id == "web:custom" ? "Mi Logo HTML" : null;
            LogoPlaybackOptions.EffectiveEntranceResolver = o => o.AnimatedStyle == "web:custom" ? 3100 : o.EntranceMilliseconds;

            var webOpts = new LogoPlaybackOptions { Mode = "Animated", AnimatedStyle = "web:custom", EntranceMilliseconds = 2400 };
            var webResolved = TransitionResolver.Resolve(SystemDefault, [], routing, logoOptions: webOpts, logo: true);
            Assert.Equal("Dissolve", webResolved.Options.Kind);
            Assert.Equal(3100, webResolved.Options.DurationMilliseconds);
            Assert.Equal("Mi Logo HTML", webResolved.EffectLabel);
        }
        finally
        {
            TransitionResolver.AnimatedLogoLabelResolver = prevLabelResolver;
            LogoPlaybackOptions.EffectiveEntranceResolver = prevEntranceResolver;
        }
    }

    [Fact]
    public void NormalizationDropsDeletedPresetsAndCueCopyPreservesOverride()
    {
        var routing = new TransitionRouting
        {
            Video = TransitionBinding.ForPreset("deleted-id"),
            Image = TransitionBinding.ForPreset(VideoPreset.Id),
            Blackout = "Slide"
        }.Normalize([VideoPreset]);

        Assert.Null(routing.Video);
        Assert.Equal(TransitionBinding.ForPreset(VideoPreset.Id), routing.Image);
        Assert.Equal(TransitionBinding.ForKind("Slide"), routing.Blackout);

        var cue = new Cue { Kind = CueKind.Video, Title = "Clip", TransitionOverride = TransitionBinding.ForKind("Zoom") };
        var copied = cue.Copy(newId: true);
        Assert.Equal("kind:Zoom", copied.TransitionOverride);

        var json = JsonSerializer.Serialize(cue);
        var roundTrip = JsonSerializer.Deserialize<Cue>(json)!;
        Assert.Equal("kind:Zoom", roundTrip.TransitionOverride);
    }
}
