namespace Culto.Core;

public sealed record TransitionOptions
{
    public string Kind { get; set; } = "Dissolve";
    public int DurationMilliseconds { get; set; } = 300;
    public int AudioFadeOutMilliseconds { get; set; } = 250;
    public int AudioFadeInMilliseconds { get; set; } = 250;
    public string AudioFadeEffect { get; set; } = "Normal";
    public int CathedralIntensityPercent { get; set; } = 25;
    public int CathedralTailMilliseconds { get; set; } = 2500;
    public MoveOptions Move { get; set; } = new();
    public string Direction { get; set; } = "Left";
    public string SwipeMode { get; set; } = "In";
    public LumaWipeOptions Luma { get; set; } = new();
    public FadeToColorOptions ColorFade { get; set; } = new();
    public StingerOptions Stinger { get; set; } = new();
    public BlurTransitionOptions Blur { get; set; } = new();
    public LightLeakOptions LightLeak { get; set; } = new();
    public ThreeDTransitionOptions ThreeD { get; set; } = new();
    public SplitTransitionOptions Split { get; set; } = new();
    public StopMotionLogoOptions StopMotion { get; set; } = new();
    // Only the old factory tuple is upgraded; later deliberate choices retain their timing.
    public TransitionOptions UpgradeStoredDefaults(int defaultsVersion) => defaultsVersion < 1
        && Kind == "Dissolve" && DurationMilliseconds == 500
        && AudioFadeOutMilliseconds == 1500 && AudioFadeInMilliseconds == 1500
        ? new TransitionOptions() : Normalize();
    public TransitionOptions Normalize() => this with
    {
        Kind = TransitionCatalog.IsValidKind(Kind) ? Kind : "Dissolve",
        DurationMilliseconds = Math.Clamp(DurationMilliseconds, 100, 3000),
        AudioFadeOutMilliseconds = Math.Clamp(AudioFadeOutMilliseconds, 0, 5000),
        AudioFadeInMilliseconds = Math.Clamp(AudioFadeInMilliseconds, 0, 5000),
        AudioFadeEffect = AudioFadeEffect == "Cathedral" ? "Cathedral" : "Normal",
        CathedralIntensityPercent = Math.Clamp(CathedralIntensityPercent, 0, 60),
        CathedralTailMilliseconds = Math.Clamp(CathedralTailMilliseconds, 500, 8000),
        Move = (Move ?? new()).Normalize(),
        Direction = TransitionCatalog.NormalizeDirection(Direction),
        SwipeMode = SwipeMode is "In" or "Out" ? SwipeMode : "In",
        Luma = (Luma ?? new()).Normalize(),
        ColorFade = (ColorFade ?? new()).Normalize(),
        Stinger = (Stinger ?? new()).Normalize(),
        Blur = (Blur ?? new()).Normalize(),
        LightLeak = (LightLeak ?? new()).Normalize(),
        ThreeD = (ThreeD ?? new()).Normalize(),
        Split = (Split ?? new()).Normalize(),
        StopMotion = (StopMotion ?? new()).Normalize()
    };
}
