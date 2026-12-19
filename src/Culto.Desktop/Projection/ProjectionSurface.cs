using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Culto.Core;
using LibVLCSharp.Shared;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace Culto.Desktop.Projection;

public sealed partial class ProjectionSurface : UserControl, IDisposable
{
    private readonly bool _preview;
    private readonly bool _smoothAudio;
    private readonly Func<LibVLC>? _sharedVlc;
    private readonly ProjectionMixer? _mixer;
    private Cue? _shownCue;
    private bool _loop;
    private string? _backgroundImagePath;
    private LogoPlaybackOptions _logoOptions = new();
    private AnimatedLogoView? _animatedLogoView;
    private bool _showingAnimatedLogo;
    private readonly Grid _root = new() { Background = BackgroundBrush, ClipToBounds = true };
    private readonly TextBlock _body = Text(72);
    private readonly TextBlock _reference = Text(40);
    private readonly TextBlock _version = Text(28);
    private readonly Viewbox _text;
    private readonly StackPanel _words;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly CompositedVideo _compositedVideo = new() { Visibility = Visibility.Collapsed };
    private LibVLC? _vlc;
    private Task<LibVLC>? _previewInitialization;
    private int _previewPresentationGeneration;
    private MediaPlayer? _player;
    private DefaultAudioDeviceFollower? _audioDeviceFollower;
    private Media? _media;
    private string? _mediaKey;
    private bool _mediaHasStartTime;
    private bool _suppressed;
    private bool _pauseRequested;
    private bool _started;
    private bool _disposed;
    private int _volume = 80;
    private static readonly Brush BackgroundBrush = new SolidColorBrush(Color.FromRgb(16, 23, 34));

    public event Action<string>? PlaybackError;

    public ProjectionSurface(bool preview = false, bool smoothTransitions = false, Func<LibVLC>? sharedVlc = null, LayerSourcePool? layers = null, bool transparentBackground = false, bool smoothAudio = false)
    {
        _preview = preview;
        _smoothAudio = smoothAudio;
        _sharedVlc = sharedVlc;
        _layerPool = layers;
        _transparentBackground = transparentBackground;
        _words = new StackPanel { Width = 1400, VerticalAlignment = VerticalAlignment.Center };
        _words.Children.Add(_body);
        _reference.Margin = new Thickness(0, 48, 0, 0);
        _words.Children.Add(_reference);
        _version.Margin = new Thickness(0, 18, 0, 0);
        _words.Children.Add(_version);
        var canvas = new Grid { Width = 1600, Height = 900 };
        canvas.Children.Add(_words);
        canvas.Children.Add(_bibleTextOverlay);
        _text = new Viewbox { Stretch = Stretch.Uniform, Child = canvas, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _root.Children.Add(_image);
        _root.Children.Add(_bibleDim);
        _root.Children.Add(_text);
        _root.Children.Add(_compositedVideo);
        InitializeAudioFade();
        InitializeDissolve();
        ShowCue(null);
        if (smoothTransitions && !preview)
        {
            _mixer = new ProjectionMixer();
            _mixer.PlaybackError += message => PlaybackError?.Invoke(message);
            _clockOverlayLayer = new Grid();
            _clockOverlayLayer.Children.Add(_mixer);
            Content = _clockOverlayLayer;
        }
    }

    private static TextBlock Text(double size) => new()
    {
        FontFamily = new FontFamily("Segoe UI"), FontSize = size, Foreground = Brushes.White,
        TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap
    };

    public int Volume
    {
        get => _mixer?.Volume ?? (_preview ? 0 : _volume);
        set
        {
            if (_mixer is not null) { _mixer.Volume = value; return; }
            _mixGain = _transportAudioGain = 1; _volume = Math.Clamp(value, 0, 100);
            ApplyAudioVolume();
            ApplyBrowserAudioMute();
            ApplyScenePlayback();
            ApplyAnimatedLogoAudio();
        }
    }
    public bool Loop { get => _mixer?.Loop ?? _loop; set { _loop = value; if (_mixer is not null) _mixer.Loop = value; ApplyScenePlayback(); } }
    public Cue? AudioCue => _mixer?.AudioCue ?? _sceneCanvas?.PrimarySurface?.AudioCue ?? (_mixer is null && HasLoadedMedia && !HasEnded && _shownCue?.Kind is CueKind.Video or CueKind.Audio ? _shownCue : null);
    public void TransitionVisual(Cue? cue, bool blackout = false, bool hideText = false)
    {
        SuppressClockOverlay(blackout);
        if (_mixer is not null) _mixer.TransitionVisual(cue, blackout, hideText);
        else TransitionToBackdrop(cue, blackout, hideText);
    }
    public void PlayAudioKeepingVisual(Cue cue) => _mixer?.PlayAudioKeepingVisual(cue);
    public void StopBackgroundMedia() => _mixer?.StopBackgroundMedia();
    public Cue? RetainedMediaCue => _mixer?.RetainedMediaCue;
    public bool HasBackgroundMedia => _mixer?.HasBackgroundMedia == true;
    public string? BackgroundImagePath { get => _mixer?.BackgroundImagePath ?? _backgroundImagePath;
        set { _backgroundImagePath = value; if (_mixer is not null) _mixer.BackgroundImagePath = value; } }
    public LogoPlaybackOptions LogoOptions
    {
        get => _mixer?.LogoOptions ?? _logoOptions with { };
        set { _logoOptions = (value ?? new()).Normalize(); if (_mixer is not null) _mixer.LogoOptions = _logoOptions; }
    }
    public AnimatedLogoView? ActiveAnimatedLogoView => _mixer?.ActiveAnimatedLogoView ?? (_animatedLogoView is { Visibility: Visibility.Visible } ? _animatedLogoView : null);
    internal bool PrepareAnimatedLogoEntrance { get; set; }
    internal bool IsAnimatedLogoReady => _animatedLogoView is null || _animatedLogoView.IsReady;
    internal void BeginAnimatedLogoPlayback() { ApplyAnimatedLogoAudio(); _animatedLogoView?.BeginEntrancePlayback(); }
    internal void SyncAnimatedLogoEntrance(double progress) => _animatedLogoView?.SyncEntranceProgress(progress);
    internal void CompleteAnimatedLogoEntrance() => _animatedLogoView?.CompleteEntranceToLive();
    internal void StartAnimatedLogoExit(LogoPlaybackOptions options) => _animatedLogoView?.StartExit(options, externalProgressSync: true);
    internal void SyncAnimatedLogoExit(double progress) => _animatedLogoView?.SyncExitProgress(progress);
    public double Position => _mixer?.Position ?? _sceneCanvas?.PrimarySurface?.Position ?? (_player is null || _disposed ? 0 : Math.Max(0, _player.Time / 1000d));
    public double Duration => _mixer?.Duration ?? _sceneCanvas?.PrimarySurface?.Duration ?? (_player is null || _disposed ? 0 : Math.Max(0, _player.Length / 1000d));
    public bool IsPlaying => !_disposed && (_mixer?.IsPlaying ?? _sceneCanvas?.IsPlaying ?? (_browserSource is not null ? _browserSource.IsReady && !_pauseRequested && !_suppressed : _captureClient is not null
        ? _captureReady && !_pauseRequested && !_suppressed : _player?.IsPlaying == true));
    public bool HasEnded => _mixer is not null ? !_mixer.IsTransitioning && _mixer.ActiveSurface.HasEnded : _sceneCanvas?.HasEnded ?? _ended;
    public bool IsPreparingPlaybackEngine => _mixer?.IsPreparingPlaybackEngine == true;
    public void PreparePlaybackEngine() => _mixer?.PreparePlaybackEngine();
    internal bool HasVideoFrame => _sceneCanvas is not null ? _sceneCanvas.IsReady : _browserSource is not null ? _browserSource.IsReady : _captureClient is not null ? _captureReady : _compositedVideo.Source is not null;
    internal CompositedVideo? LiveVideoPixels => !_mediaFill && _mediaZoom == 1 && !_cueFailed && !_suppressed && !_preview && _shownCue?.Kind == CueKind.Video
        && _compositedVideo.Visibility == Visibility.Visible && _compositedVideo.Source is not null ? _compositedVideo : null;
    internal bool HasLoadedMedia => _sceneCanvas is not null
        ? GetLiveLayers().Any(x => x.Cue.Kind is CueKind.Video or CueKind.Audio or CueKind.BrowserSource or CueKind.WindowCapture)
        : _media is not null || _captureClient is not null || _browserSource is not null;
    internal bool HasPlaybackError => _cueFailed;
    public bool DisplayedBlackout => _mixer?.DisplayedBlackout ?? _suppressed;
    public bool DisplayedHidden => _mixer?.DisplayedHidden ?? false;
    public ProjectionSurface ActiveSurface => _mixer?.ActiveSurface ?? this;
    public Cue? DisplayedCue => _mixer?.DisplayedCue ?? _shownCue;
    public TransitionOptions PresentedTransitions => _mixer?.PresentedTransitions ?? _presentedTransitions with { };

    internal void SetTransitionCache(bool enabled)
    {
        bool canCache = enabled
            && !HasLoadedMedia
            && !_showingAnimatedLogo
            && _clockContentView?.Visibility != Visibility.Visible
            && _openBibleView?.IsAnimating != true
            && !_bibleTextAnimating;
        if (canCache)
        {
            if (_root.CacheMode is null) _root.CacheMode = new BitmapCache();
        }
        else if (_root.CacheMode is not null)
        {
            _root.CacheMode = null;
        }
    }

    public void ShowCue(Cue? cue, bool blackout = false, bool hideText = false)
    {
        if (cue?.Kind == CueKind.Note) return;
        SuppressClockOverlay(blackout);
        if (_mixer is not null) _mixer.ShowCue(cue, blackout, hideText);
        else Present(CreatePresentation(cue, blackout, hideText, false));
    }

    private void ShowCueCore(Cue? cue, bool blackout = false, bool hideText = false, bool paused = false)
    {
        if (_disposed) return;
        SetTransitionCache(false);
        _shownCue = cue;
        if (cue?.Kind != CueKind.Scene) StopScene();
        if (_sceneCanvas is not null) _sceneCanvas.Visibility = Visibility.Collapsed;
        if (cue?.Kind != CueKind.WindowCapture) StopWindowCapture();
        if (cue?.Kind != CueKind.BrowserSource) StopBrowserSource();
        if (_browserSource is not null) _browserSource.Visibility = Visibility.Collapsed;
        CancelDissolve();
        _cueFailed = false;
        _suppressed = blackout || hideText;
        _root.Background = blackout || (!hideText && cue?.Kind == CueKind.Video) ? Brushes.Black : _transparentBackground ? Brushes.Transparent : BackgroundBrush;
        _image.Visibility = _text.Visibility = _compositedVideo.Visibility = Visibility.Collapsed;
        if (_openBibleView is not null) { _openBibleView.StopAnimation(); _openBibleView.Visibility = Visibility.Collapsed; }
        if (_clockContentView is not null) _clockContentView.Visibility = Visibility.Collapsed;
        _showingAnimatedLogo = false;
        bool keepPreviewAnimatedLogo = _preview && hideText && !blackout && _logoOptions.IsAnimated;
        if (_animatedLogoView is not null)
        {
            _animatedLogoView.Stop();
            ApplyAnimatedLogoAudio();
            if (!keepPreviewAnimatedLogo && _preview)
            {
                _root.Children.Remove(_animatedLogoView);
                _animatedLogoView.Dispose();
                _animatedLogoView = null;
            }
            else
            {
                _animatedLogoView.Visibility = Visibility.Collapsed;
            }
        }
        ResetVisualStyle();
        ApplyMediaView();
        if (_suppressed) SetPaused(true);

        bool mediaCue = cue?.Kind is CueKind.Video or CueKind.Audio;
        double startTime = mediaCue && cue!.StartTimeSeconds is > 0.25 and var s && double.IsFinite(s) ? s : 0;
        string? key = mediaCue ? $"{cue!.Id}|{cue.Kind}|{cue.FilePath}|{(startTime > 0 ? startTime.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : "")}" : null;
        if (key != _mediaKey)
        {
            _playbackGeneration++;
            CancelAudioFade(silence: true);
            _player?.Stop();
            _compositedVideo.Clear();
            if (_player is not null) _player.Media = null;
            _media?.Dispose(); _media = null;
            _mediaKey = key;
            _mediaHasStartTime = false;
            _started = false;
            _ended = false;
            _pauseRequested = paused || _suppressed;
        }
        if (paused) SetPaused(true);
        if (_suppressed)
        {
            if (hideText && !blackout)
            {
                if (_logoOptions.IsAnimated)
                {
                    _root.Background = _preview ? Brushes.Black : Brushes.Transparent;
                    ShowAnimatedLogo();
                }
                else if (!_preview)
                {
                    _root.Background = Brushes.Black;
                    ShowBackgroundImage();
                }
            }
            return;
        }

        try
        {
            if (cue is null)
            {
                if (_preview) ShowText("Vista previa");
                return;
            }
            switch (cue.Kind)
            {
                case CueKind.Scene:
                    ShowScene(cue, paused);
                    break;
                case CueKind.Text:
                    if (cue.Clock is { } clock) ShowClock(clock);
                    else ShowText(string.IsNullOrWhiteSpace(cue.Body) ? cue.Title : cue.Body, cue.Reference, cue.Version);
                    break;
                case CueKind.PowerPoint:
                    // The native slideshow supplies the pixels. Keep its waiting
                    // and outgoing surface blank so file names never reach output.
                    _root.Background = Brushes.Black;
                    break;
                case CueKind.Bible:
                    if (_presentedBibleStyle.OpenBibleMode)
                    {
                        ShowOpenBible(cue);
                    }
                    else
                    {
                        ApplyBibleStyle();
                        ShowText(string.IsNullOrWhiteSpace(cue.Body) ? cue.Title : cue.Body, cue.Reference, cue.Version, _presentedBibleStyle.FontSize, bible: true);
                    }
                    break;
                case CueKind.Image:
                    _image.Source = ReadImage(cue.FilePath);
                    _image.Visibility = Visibility.Visible;
                    break;
                case CueKind.BrowserSource:
                    ShowBrowserSource(cue, paused);
                    if (_transparentBackground) _root.Background = Brushes.Transparent;
                    break;
                case CueKind.WindowCapture:
                    ShowWindowCapture(cue, paused);
                    break;
                case CueKind.Video:
                case CueKind.Audio:
                    RequireFile(cue.FilePath);
                    EnsurePlayer();
                    if (cue.Kind == CueKind.Video)
                    {
                        _compositedVideo.Visibility = Visibility.Visible;
                    }
                    else ShowText(cue.Title);
                    if (_media is null)
                    {
                        _media = new Media(_vlc!, Path.GetFullPath(cue.FilePath!), FromType.FromPath);
                        if (_preview) _media.AddOption(":no-audio");
                        if (startTime > 0)
                        {
                            _media.AddOption($":start-time={startTime.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
                            _mediaHasStartTime = true;
                        }
                        _player!.Media = _media;
                    }
                    if (!_started && !_pauseRequested) Start();
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or FileFormatException or VLCException
            || cue?.Kind == CueKind.WindowCapture && ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ReportError("No se pudo mostrar el contenido. " + ex.Message);
        }
    }

    private const string MemoryImagePrefix = "memory://frame/";
    private static readonly object MemoryImagesLock = new();
    private static readonly Dictionary<string, BitmapSource> MemoryImages = new(StringComparer.Ordinal);
    private static readonly Queue<string> MemoryImageOrder = new();

    internal static string RegisterMemoryImage(BitmapSource bitmap)
    {
        if (!bitmap.IsFrozen && bitmap.CanFreeze) bitmap.Freeze();
        var key = MemoryImagePrefix + Guid.NewGuid().ToString("N");
        lock (MemoryImagesLock)
        {
            MemoryImages[key] = bitmap;
            MemoryImageOrder.Enqueue(key);
            while (MemoryImageOrder.Count > 10)
            {
                var evicted = MemoryImageOrder.Dequeue();
                MemoryImages.Remove(evicted);
            }
        }
        return key;
    }

    internal static bool IsMemoryImage(string? path) =>
        !string.IsNullOrEmpty(path) && path.StartsWith(MemoryImagePrefix, StringComparison.Ordinal);

    internal static void ClearMemoryImages()
    {
        lock (MemoryImagesLock)
        {
            MemoryImages.Clear();
            MemoryImageOrder.Clear();
        }
    }

    private static void RequireFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("El archivo ya no está disponible.");
    }

    private static BitmapSource ReadImage(string? path, int maxDecodeWidth = 2560)
    {
        if (IsMemoryImage(path))
        {
            lock (MemoryImagesLock)
            {
                if (MemoryImages.TryGetValue(path!, out var cached)) return cached;
            }
            throw new FileNotFoundException("El fotograma en memoria ya no está disponible.");
        }
        RequireFile(path);
        using var stream = File.Open(path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var shouldCap = false;
        if (maxDecodeWidth > 0)
        {
            try
            {
                var probe = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                shouldCap = probe.PixelWidth > maxDecodeWidth;
            }
            catch (Exception) { }
            stream.Position = 0;
        }
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (shouldCap) bitmap.DecodePixelWidth = maxDecodeWidth;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ShowBackgroundImage()
    {
        _image.Source = null;
        if (string.IsNullOrWhiteSpace(BackgroundImagePath)) return;
        try
        {
            _image.Source = ReadImage(BackgroundImagePath);
            _image.Visibility = Visibility.Visible;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or FileFormatException)
        {
            // A removed or damaged optional logo leaves its black backdrop and paused media.
            _image.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyAnimatedLogoAudio()
    {
        if (_animatedLogoView is null) return;
        bool muted = _preview || !_showingAnimatedLogo || _volume == 0;
        _animatedLogoView.SetAudioState(muted, _volume);
    }

    internal bool HasWarmAnimatedLogoFor(string? styleId) =>
        !_disposed
        && !string.IsNullOrWhiteSpace(styleId)
        && styleId.StartsWith("web:", StringComparison.OrdinalIgnoreCase)
        && _animatedLogoView is not null
        && string.Equals(_animatedLogoView.ActiveStyleId, styleId.Trim(), StringComparison.OrdinalIgnoreCase);

    internal void PrewarmAnimatedLogo(LogoPlaybackOptions options)
    {
        if (_disposed || _preview) return;
        _logoOptions = (options ?? new()).Normalize();
        if (!_logoOptions.IsAnimated) return;
        _showingAnimatedLogo = false;
        _suppressed = true;
        _root.Background = Brushes.Transparent;
        if (_animatedLogoView is null)
        {
            _animatedLogoView = new AnimatedLogoView { Visibility = Visibility.Collapsed };
            _root.Children.Add(_animatedLogoView);
        }
        _animatedLogoView.PreferredRenderSize = ComputeAnimatedLogoRenderSize();
        _animatedLogoView.SetAudioState(true, _volume);
        _animatedLogoView.Visibility = Visibility.Visible;
        _animatedLogoView.Prewarm(_logoOptions);
    }

    internal void ParkAnimatedLogo()
    {
        if (_disposed) return;
        _showingAnimatedLogo = false;
        _suppressed = true;
        if (_animatedLogoView is not null)
        {
            _animatedLogoView.Stop();
            _animatedLogoView.SetAudioState(true, _volume);
            _animatedLogoView.Visibility = Visibility.Collapsed;
        }
        _root.Background = Brushes.Transparent;
    }

    private (int Width, int Height) ComputeAnimatedLogoRenderSize() =>
        _preview ? (960, 540) : (1280, 720);

    private void ShowAnimatedLogo()
    {
        _showingAnimatedLogo = true;
        if (_animatedLogoView is null)
        {
            _animatedLogoView = new AnimatedLogoView { Visibility = Visibility.Collapsed };
            _root.Children.Add(_animatedLogoView);
        }
        _animatedLogoView.PreferredRenderSize = ComputeAnimatedLogoRenderSize();
        ApplyAnimatedLogoAudio();
        _animatedLogoView.Visibility = Visibility.Visible;
        if (PrepareAnimatedLogoEntrance)
        {
            PrepareAnimatedLogoEntrance = false;
            _animatedLogoView.StartEntrance(_logoOptions, externalProgressSync: true);
        }
        else
        {
            _animatedLogoView.ShowSettled(_logoOptions);
        }
    }

    private void ShowText(string body, string reference = "", string version = "", double maximumSize = 76, bool bible = false)
    {
        _text.Visibility = Visibility.Visible;
        _body.Text = body; _reference.Text = reference; _version.Text = version;
        _reference.Visibility = string.IsNullOrWhiteSpace(reference) ? Visibility.Collapsed : Visibility.Visible;
        _version.Visibility = string.IsNullOrWhiteSpace(version) || bible && !_presentedBibleStyle.ShowVersion
            ? Visibility.Collapsed : Visibility.Visible;
        // Fit wrapped text to a full-width 16:9 canvas, keeping room for citations.
        void SetSizes(double size)
        {
            _body.FontSize = size;
            _reference.FontSize = bible ? Math.Clamp(size * .56, 22, 48) : size * .56;
            _version.FontSize = bible ? Math.Clamp(size * .39, 18, 32) : size * .39;
            _words.InvalidateMeasure();
            _words.Measure(new Size(1400, double.PositiveInfinity));
        }
        SetSizes(maximumSize);
        if (_words.DesiredSize.Height <= 760) return;
        double small = 1, large = maximumSize;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            double size = (small + large) / 2;
            SetSizes(size);
            if (_words.DesiredSize.Height > 760) large = size; else small = size;
        }
        SetSizes(small);
    }

    private void EnsurePlayer()
    {
        if (_player is not null) return;
        _vlc ??= _sharedVlc?.Invoke() ?? CreatePlaybackEngine();
        _player = new MediaPlayer(_vlc) { Volume = 0, Mute = true, EnableMouseInput = false, EnableKeyInput = false };
        AttachCathedralAudio();
        _compositedVideo.Attach(_player);
        _player.EncounteredError += OnPlaybackError;
        _player.Playing += OnPlaying;
        _player.EndReached += OnEndReached;
        _player.TimeChanged += OnAudioOutputChanged;
        _audioDeviceFollower?.Dispose();
        _audioDeviceFollower = new DefaultAudioDeviceFollower(DefaultAudioWaveOutput.CurrentDeviceId, id =>
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed || _player is null || _cathedralAudio is not null || id is null) return;
                // DirectSound does not observe Windows default-device changes.
                // Reselecting its default restarts only the audio sink, keeping
                // the decoder's time, pause state and independent buffer volume.
                // libVLC 3 ignores a null device ID; "" selects DirectSound's
                // default endpoint. Leave the module null to apply it live.
                _player.SetOutputDevice(string.Empty);
                ApplyAudioVolume();
            }));
        });
        _audioDeviceFollower.Start();
    }

    // VLC's default mmdevice output changes a shared Windows audio session.
    // Muting/preloading one decoder would also mute the live decoder. DirectSound
    // controls each decoder's own buffer, including independent volume and mute.
    internal static LibVLC CreatePlaybackEngine() => new("--no-video-title-show", "--quiet",
        "--aout=directsound", "--no-volume-save",
        // Memory output is S16N at 48 kHz. VLC's automatic fallback can select
        // nearest-neighbor resampling for 44.1 kHz media, adding fine clicks.
        "--audio-resampler=speex", "--speex-resampler-quality=10");

    private void OnPlaybackError(object? sender, EventArgs args)
    {
        var generation = System.Threading.Volatile.Read(ref _playbackGeneration);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_disposed && generation == _playbackGeneration && _pendingPresentation is null)
                ReportError("No se pudo reproducir el archivo. Compruebe que sea compatible y esté disponible.");
        }));
    }

    private void OnPlaying(object? sender, EventArgs args)
    {
        var generation = System.Threading.Volatile.Read(ref _playbackGeneration);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed || _player is null || generation != _playbackGeneration) return;
            if (_suppressed || _pauseRequested)
            {
                CancelAudioFade(silence: true);
                _player.SetPause(true);
                return;
            }
            if (_pendingPresentation is not null) return;
            if (_awaitingAudioStart)
            {
                _awaitingAudioStart = false;
                ApplyAudioVolume();
                FadeAudio(1, _presentedTransitions.AudioFadeInMilliseconds);
            }
            else ApplyAudioVolume();
        }));
    }

    private void OnEndReached(object? sender, EventArgs args)
    {
        var generation = System.Threading.Volatile.Read(ref _playbackGeneration);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed || generation != _playbackGeneration || _pendingPresentation is not null) return;
            _ended = true;
            _started = false;
            CancelAudioFade(silence: true);
            if (Loop && !_suppressed && !_pauseRequested) Restart();
            else _pauseRequested = true;
        }));
    }

    private void ReportError(string message)
    {
        if (_disposed) return;
        _cueFailed = true;
        _pendingPresentation = null;
        _playbackGeneration++;
        CancelAudioFade(silence: true);
        _pauseRequested = true;
        _started = false;
        CancelDissolve();
        _player?.Stop();
        if (_browserSource is not null) { _browserSource.SetMuted(true); _browserSource.Visibility = Visibility.Collapsed; }
        _compositedVideo.Visibility = _image.Visibility = Visibility.Collapsed;
        if (!_suppressed) ShowText("No se pudo mostrar el contenido");
        PlaybackError?.Invoke(message);
    }

    private void Start()
    {
        if (_player is null || _media is null) return;
        _playbackGeneration++;
        BeginAudioPlayback();
        if (_ended) { _player.Stop(); _ended = false; }
        _cathedralAudio?.ResetPlayback();
        _started = _player.Play();
        if (!_started) ReportError("No se pudo iniciar la reproducción del archivo.");
    }

    public void SetPausedWithFade(bool paused)
    {
        if (_mixer is not null) _mixer.SetPausedWithFade(paused);
        else SetPaused(paused);
    }
    public void SeekWithFade(double fraction)
    {
        if (_mixer is not null) _mixer.SeekWithFade(fraction);
        else Seek(fraction);
    }

    public void SetPaused(bool paused)
    {
        if (_mixer is not null) { _mixer.SetPaused(paused); return; }
        if (_disposed) return;
        if (_preview && _vlc is null && _previewInitialization is not null && _pendingPresentation is { } preparing)
        {
            _pendingPresentation = preparing with { PauseAfter = paused };
            return;
        }
        var wasPaused = _pauseRequested;
        _pauseRequested = paused || _suppressed;
        if (_pauseRequested)
        {
            var pending = _pendingPresentation;
            _pendingPresentation = null;
            CancelAudioFade(silence: true);
            if (pending is not null) ApplyPresentation(pending, paused: true);
            if (_waitingForFrame) CancelDissolve();
        }
        else if (_pendingPresentation is { } queued)
        {
            if (!queued.Blackout && !queued.HideText)
                _pendingPresentation = queued with { PauseAfter = false };
            return;
        }
        if (_sceneCanvas is not null) { ApplyScenePlayback(); return; }
        if (_browserSource is not null) { ApplyBrowserAudioMute(); return; }
        if (_captureClient is not null)
        {
            if (!_pauseRequested)
            {
                if (wasPaused) _ = _captureClient.RefreshAsync();
                FadeAudio(1, _presentedTransitions.AudioFadeInMilliseconds);
            }
            else ApplyCapturedAudioVolume();
            return;
        }
        if (_player is null) return;
        if (!_pauseRequested && !_started) Start();
        else
        {
            if (!_pauseRequested && (wasPaused || !_player.IsPlaying)) BeginAudioPlayback();
            _player.SetPause(_pauseRequested);
            if (!_pauseRequested && _awaitingAudioStart && _player.IsPlaying)
            {
                _awaitingAudioStart = false;
                ApplyAudioVolume();
                FadeAudio(1, _presentedTransitions.AudioFadeInMilliseconds);
            }
        }
    }

    public void Restart()
    {
        if (_mixer is not null) { _mixer.Restart(); return; }
        if (_sceneCanvas is not null)
        {
            foreach (var source in GetLiveLayers().Select(x => x.Surface).Distinct()) source.Restart();
            _pauseRequested = _suppressed; ApplyScenePlayback(); return;
        }
        if (_disposed || _player is null || _media is null) return;
        if (_pendingPresentation is { } pending)
        {
            // A new cue already starts at its beginning. A backdrop restore needs an explicit restart.
            if (pending.Blackout || pending.HideText) return;
            var cue = pending.Cue;
            var key = cue?.Kind is CueKind.Video or CueKind.Audio ? $"{cue.Id}|{cue.Kind}|{cue.FilePath}" : null;
            if (!pending.PauseAfter && key != _mediaKey) return;
            _pendingPresentation = null;
            CancelAudioFade(silence: true);
            ApplyPresentation(pending with { PauseAfter = false });
        }
        _playbackGeneration++;
        CancelAudioFade(silence: true);
        _player.Stop();
        if (_mediaHasStartTime && _shownCue?.FilePath is { } restartPath && File.Exists(restartPath))
        {
            _player.Media = null;
            _media?.Dispose();
            _media = new Media(_vlc!, Path.GetFullPath(restartPath), FromType.FromPath);
            if (_preview) _media.AddOption(":no-audio");
            _player.Media = _media;
            _mediaHasStartTime = false;
        }
        _started = false;
        _ended = false;
        _pauseRequested = _suppressed;
        if (!_suppressed) Start();
    }

    public void Seek(double fraction)
    {
        if (_mixer is not null) { _mixer.Seek(fraction); return; }
        if (_sceneCanvas is not null) { _sceneCanvas.PrimarySurface?.Seek(fraction); return; }
        if (_disposed || _player is null || _pendingPresentation is not null || !double.IsFinite(fraction)) return;
        _player.Position = (float)Math.Clamp(fraction, 0, 1);
    }

    public void Dispose() => DisposePlayback(background: false).GetAwaiter().GetResult();
    internal Task RetireAsync() => DisposePlayback(background: true);

    private Task DisposePlayback(bool background)
    {
        if (_disposed) return Task.CompletedTask;
        _pendingPresentation = null;
        _playbackGeneration++;
        CancelAudioFade(silence: true);
        CancelDissolve();
        _openBibleView?.StopAnimation();
        _showingAnimatedLogo = false;
        _animatedLogoView?.Dispose();
        _disposed = true;
        DisposeClocks();
        if (_previewInitialization is { } initialization && _vlc is null)
            _ = initialization.ContinueWith(task =>
            {
                if (task.Status == TaskStatus.RanToCompletion && _sharedVlc is null) task.Result.Dispose();
                else if (task.Exception is { } error) System.Diagnostics.Debug.WriteLine(error);
            }, TaskScheduler.Default);
        _audioDeviceFollower?.Dispose(); _audioDeviceFollower = null;
        var cathedralAudio = _cathedralAudio; _cathedralAudio = null;
        StopWindowCapture();
        StopBrowserSource();
        DisposeLayers();
        _mixer?.Dispose();
        _moveClient?.Dispose(); _moveClient = null;
        if (_player is not null)
        {
            _player.EncounteredError -= OnPlaybackError; _player.Playing -= OnPlaying; _player.EndReached -= OnEndReached;
            _player.TimeChanged -= OnAudioOutputChanged;
        }
        _compositedVideo.BeginDispose();
        _image.Source = null;
        void ReleaseNative()
        {
            try { _player?.Stop(); }
            finally
            {
                _player?.Dispose(); cathedralAudio?.Dispose(); _media?.Dispose(); _compositedVideo.FinishDispose();
                if (_sharedVlc is null) _vlc?.Dispose();
            }
        }
        if (background) return Task.Run(ReleaseNative);
        ReleaseNative();
        return Task.CompletedTask;
    }
}
