using Culto.Core;
using Xunit;

namespace Culto.Core.Tests;

public sealed class PrivateOrderNoteTests
{
    [Fact]
    public void SendingAPrivateNoteKeepsTheLiveContentAndOutputMode()
    {
        var session = new PresentationSession();
        session.Prepare(new Cue { Title = "Himno", Body = "Letra proyectable" });
        session.GoLive();
        session.ShowBlackout();
        var live = session.Live;

        session.Prepare(new Cue { Kind = CueKind.Note, Title = "Recordatorio", Body = "Información privada" });
        session.GoLive();

        Assert.Same(live, session.Live);
        Assert.True(session.IsBlackout);
    }

    [Fact]
    public void NavigationSkipsPrivateNotesInBothDirectionsAndAtTheEnds()
    {
        var first = new Cue { Title = "Primer himno" };
        var second = new Cue { Title = "Segundo himno" };
        var plan = new ServicePlan { Items = [Note(), first, Note(), Note(), second, Note()] };
        var session = new PresentationSession();
        session.Prepare(first); session.GoLive();

        Assert.True(session.Move(plan, 1));
        Assert.Equal(second.Id, session.Live?.Id);
        Assert.False(session.Move(plan, 1));
        Assert.Equal(second.Id, session.Live?.Id);
        Assert.True(session.Move(plan, -1));
        Assert.Equal(first.Id, session.Live?.Id);
        Assert.False(session.Move(plan, -1));
    }

    [Fact]
    public void PrivateNotesCannotBecomeSceneLayers()
    {
        var scene = new SceneComposition { Layers = [new SceneLayer { Source = Note() }] };
        Assert.Throws<ArgumentException>(() => scene.Validate());
    }

    [Fact]
    public void SavingAndCopyingKeepNotesPrivate()
    {
        var note = Note();
        var copy = note.Copy(newId: true);
        var json = System.Text.Json.JsonSerializer.Serialize(new ServicePlan { Items = [copy] });
        var saved = System.Text.Json.JsonSerializer.Deserialize<ServicePlan>(json)!.Items.Single();
        Assert.Equal(CueKind.Note, saved.Kind);
        Assert.Equal(note.Body, saved.Body);
        Assert.NotEqual(note.Id, saved.Id);
    }

    private static Cue Note() => new() { Kind = CueKind.Note, Title = "Nota del culto", Body = "Solo para el operador" };
}
