using System.Text.Json;
using Culto.Core;
using Xunit;

namespace Culto.Core.Tests;

public sealed class ProgramTitleTests
{
    [Fact]
    public void TextPagesCanAdvanceToAnImageAndBackWithoutMutatingTheSavedScene()
    {
        var cue = JsonSerializer.Deserialize<Cue>("""
            {"ProgramTitle":{"ThemeImagePath":"","PurposeImagePath":"purpose.png",
             "ThemeText":"Tema escrito","PurposeText":"Propósito escrito"}}
            """)!;
        var session = new PresentationSession();
        session.Prepare(cue); session.GoLive();
        Assert.Equal(CueKind.Text, session.Live!.Kind);
        Assert.Equal("Tema escrito", session.Live.Body);
        Assert.Null(session.Live.FilePath);
        Assert.True(session.MoveProgramTitle(1));
        Assert.Equal(CueKind.Image, session.Live.Kind);
        Assert.Equal("purpose.png", session.Live.FilePath);
        Assert.Equal("", session.Live.Body);
        Assert.True(session.MoveProgramTitle(-1));
        Assert.Equal("Tema escrito", session.Live.Body);
        Assert.Equal("", cue.Body);
        var restored = JsonSerializer.Deserialize<Cue>(JsonSerializer.Serialize(cue))!;
        session.Prepare(restored);
        Assert.Equal("Tema escrito", session.Prepared!.Body);
    }

    [Fact]
    public void ThemeAndPurposeAdvanceWithoutLeavingTheSceneOrChangingTheSavedCue()
    {
        var cue = new Cue { Title = "Programa", Kind = CueKind.Image, FilePath = "tema.png",
            ProgramTitle = new("tema.png", "proposito.jpg") };
        var session = new PresentationSession();
        session.Prepare(cue); session.GoLive();
        Assert.False(session.MoveProgramTitle(-1));
        Assert.True(session.MoveProgramTitle(1));
        Assert.Equal(cue.Id, session.Live!.Id);
        Assert.Equal("proposito.jpg", session.Live.FilePath);
        Assert.Equal(CueKind.Image, session.Live.Kind);
        Assert.Equal("", session.Live.Body);
        Assert.Equal("", session.Live.Reference);
        Assert.Equal("tema.png", cue.FilePath);
        Assert.False(session.MoveProgramTitle(1));
        Assert.True(session.MoveProgramTitle(-1));
        Assert.Equal("tema.png", session.Live.FilePath);
        session.Prepare(cue); session.GoLive();
        Assert.Equal("tema.png", session.Live.FilePath);
        Assert.False(session.MoveProgramTitle(0));
    }

    [Fact]
    public void ProgramTitleIsSavedAndCopiedAndOldCuesStillWork()
    {
        var cue = new Cue { ProgramTitle = new("Tema", "Propósito") };
        var restored = JsonSerializer.Deserialize<Cue>(JsonSerializer.Serialize(cue))!;
        Assert.Equal(cue.ProgramTitle, restored.ProgramTitle);
        Assert.Equal(cue.ProgramTitle, cue.Copy(newId: true).ProgramTitle);
        Assert.Null(JsonSerializer.Deserialize<Cue>("{}")!.ProgramTitle);
        var session = new PresentationSession();
        session.Prepare(new Cue()); session.GoLive();
        Assert.False(session.MoveProgramTitle(1));
    }

    [Fact]
    public void MovingToProgramTitleCueExpandsItsThemePage()
    {
        var intro = new Cue { Title = "Bienvenida", Kind = CueKind.Text, Body = "Hola" };
        var title = JsonSerializer.Deserialize<Cue>("""
            {"Title":"Título","ProgramTitle":{"ThemeImagePath":"","PurposeImagePath":"",
             "ThemeText":"Tema del Sábado","PurposeText":"Propósito del Día"}}
            """)!;
        var plan = new ServicePlan();
        plan.Items.Add(intro);
        plan.Items.Add(title);

        var session = new PresentationSession();
        session.Prepare(intro);
        session.GoLive();

        Assert.True(session.Move(plan, 1));
        Assert.Equal(CueKind.Text, session.Live?.Kind);
        Assert.Equal("Tema del Sábado", session.Live?.Body);
        Assert.Equal(0, session.Live?.ProgramTitlePage);
    }

    [Fact]
    public void ImagePagesAdvanceForwardAndBackwardAndRoundTripInJson()
    {
        var cue = new Cue
        {
            Title = "Títulos",
            Kind = CueKind.Image,
            FilePath = "titulo-1.png",
            ImagePages = ["titulo-1.png", "titulo-2.png", "titulo-3.png"]
        };
        Assert.True(cue.HasMultiplePages);
        Assert.Equal(3, cue.PageCount);

        var session = new PresentationSession();
        session.Prepare(cue);
        Assert.True(session.MovePreparedPage(1));
        Assert.Equal(1, session.Prepared!.ProgramTitlePage);
        Assert.Equal("titulo-2.png", session.Prepared.FilePath);
        Assert.False(session.MovePreparedPage(0));

        session.GoLive();
        Assert.Equal("titulo-2.png", session.Live!.FilePath);
        Assert.True(session.PreviewFollowsLive);
        Assert.True(session.MovePreparedPage(1));
        Assert.False(session.PreviewFollowsLive);

        Assert.True(session.MoveProgramTitle(1));
        Assert.Equal(2, session.Live.ProgramTitlePage);
        Assert.Equal("titulo-3.png", session.Live.FilePath);
        Assert.False(session.MoveProgramTitle(1));

        Assert.True(session.MoveProgramTitle(-1));
        Assert.True(session.MoveProgramTitle(-1));
        Assert.Equal(0, session.Live.ProgramTitlePage);
        Assert.Equal("titulo-1.png", session.Live.FilePath);
        Assert.False(session.MoveProgramTitle(-1));

        var copy = cue.Copy(newId: true);
        Assert.Equal(cue.ImagePages, copy.ImagePages);
        copy.ImagePages!.Add("titulo-4.png");
        Assert.Equal(3, cue.ImagePages.Count);

        var restored = JsonSerializer.Deserialize<Cue>(JsonSerializer.Serialize(cue))!;
        Assert.Equal(["titulo-1.png", "titulo-2.png", "titulo-3.png"], restored.ImagePages);
    }

    [Fact]
    public void SingleImageCueDoesNotExposeMultiPageNavigation()
    {
        var single = new Cue { Title = "Imagen", Kind = CueKind.Image, FilePath = "unica.png" };
        Assert.False(single.HasMultiplePages);
        Assert.Equal(0, single.PageCount);
        var session = new PresentationSession();
        session.Prepare(single);
        Assert.False(session.MovePreparedPage(1));
        session.GoLive();
        Assert.False(session.MoveProgramTitle(1));
    }
}
