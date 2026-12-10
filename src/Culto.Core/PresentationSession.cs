namespace Culto.Core;

public sealed class PresentationSession
{
    public Cue? Prepared { get; private set; }
    public Cue? Live { get; private set; }
    // Compare rendered content, not just the ID: an edited copy must stay prepared
    // until it is sent, while selecting the unchanged live item follows its output.
    public bool PreviewFollowsLive => Prepared is null || Live is not null
        && Prepared.Id == Live.Id && Prepared.Kind == Live.Kind
        && Prepared.Title == Live.Title && Prepared.Body == Live.Body
        && Prepared.Reference == Live.Reference && Prepared.Version == Live.Version
        && Prepared.FilePath == Live.FilePath && Prepared.ProgramTitle == Live.ProgramTitle
        && Prepared.YouTubeUrl == Live.YouTubeUrl && Prepared.Capture == Live.Capture && Prepared.Browser == Live.Browser
        && ReferenceEquals(Prepared.Clock, Live.Clock);
    public bool IsBlackout { get; private set; }
    public bool IsTextHidden { get; private set; }
    public event Action? Changed;
    public void FollowLive()
    {
        Prepared = Live is null ? null : Live.Copy();
        Changed?.Invoke();
    }
    private static Cue ExpandCue(Cue cue)
    {
        if (cue.Kind != CueKind.Note && cue.ProgramTitle is { } program)
        {
            cue = cue.Copy();
            var path = cue.ProgramTitlePage == 0 ? program.ThemeImagePath : program.PurposeImagePath;
            cue.Kind = string.IsNullOrWhiteSpace(path) ? CueKind.Text : CueKind.Image;
            cue.FilePath = cue.Kind == CueKind.Image ? path : null;
            cue.Body = cue.Kind == CueKind.Text ? (cue.ProgramTitlePage == 0 ? program.ThemeText : program.PurposeText) : "";
            cue.Reference = "";
            cue.Version = "";
        }
        return cue;
    }

    public void Prepare(Cue cue)
    {
        ArgumentNullException.ThrowIfNull(cue);
        Prepared = ExpandCue(cue);
        Changed?.Invoke();
    }

    public void GoLive()
    {
        if (Prepared is null || Prepared.Kind == CueKind.Note) return;
        Live = Prepared.Copy();
        IsBlackout = false;
        IsTextHidden = false;
        Changed?.Invoke();
    }

    public void RestoreOutput(Cue? cue, bool blackout, bool hidden)
    {
        if (cue?.Kind == CueKind.Note) return;
        Live = cue is null ? null : cue.Copy();
        IsBlackout = blackout;
        IsTextHidden = hidden;
        Changed?.Invoke();
    }

    public void ToggleBlackout()
    {
        IsBlackout = !IsBlackout;
        Changed?.Invoke();
    }

    public void ShowBackground()
    {
        IsTextHidden = true;
        IsBlackout = false;
        Changed?.Invoke();
    }

    public void RestoreContent()
    {
        IsBlackout = false;
        IsTextHidden = false;
        Changed?.Invoke();
    }

    public void ShowBlackout()
    {
        IsBlackout = true;
        IsTextHidden = false;
        Changed?.Invoke();
    }

    public bool Move(ServicePlan plan, int delta)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Live is null || delta == 0) return false;
        var current = plan.Items.FindIndex(cue => cue.Id == Live.Id);
        var next = (long)current + delta;
        while (next >= 0 && next < plan.Items.Count && plan.Items[(int)next].Kind == CueKind.Note)
            next += Math.Sign(delta);
        if (current < 0 || next < 0 || next >= plan.Items.Count) return false;
        Prepared = ExpandCue(plan.Items[(int)next]);
        GoLive();
        return true;
    }

    public bool MoveProgramTitle(int delta)
    {
        if (Live is not { ProgramTitle: not null } || delta is not (-1 or 1)) return false;
        var next = Live.ProgramTitlePage + delta;
        if (next is < 0 or > 1) return false;
        var cue = Live.Copy();
        cue.ProgramTitlePage = next;
        Prepare(cue); GoLive();
        return true;
    }
}
