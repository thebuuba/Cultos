using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Culto.Core;

namespace Culto.Desktop.Projection;

internal sealed record OpenBibleSnapshot(
    Cue Cue,
    BibleVisualStyle Style,
    BiblePageContext Context,
    BitmapSource SpreadBitmap,
    Rect TargetVerseRect,
    int PageBlockStart,
    IReadOnlyDictionary<int, Rect> VerseRects,
    double AdaptiveMacroScale,
    DateTimeOffset PresentedUtc,
    double PaceFactor);

internal enum OpenBibleMotionMode
{
    OpenAndSearch,
    PullBackAndSearch,
    SinglePageTurn,
    SameChapterGlide
}

/// <summary>
/// Renders a photorealistic open Bible with real printed Spanish chapter text and intelligent camera choreography:
/// 1) Real intermediate canonical book headers on turning leaves + flip count/cadence proportional to Bible distance.
/// 2) Full-page multi-column physical navigation (panning across columns without zoom, single-page turn across page blocks/adjacent chapters).
/// 3) Preacher-pace adaptive timing (automatically speeds up on rapid consecutive citations).
/// 4) Adaptive macro zoom depth based on verse length (tighter on brief verses, wider on long passages).
/// </summary>
internal sealed class OpenBibleView : UserControl
{
    private const double StageWidth = 1600;
    private const double StageHeight = 900;
    private const double SpineX = 806;
    private const int VersesPerPageBlock = 14;
    private const double MinOverviewScale = 1.08;
    private const double SearchDollyEndScale = 1.22;
    private const double SingleTurnOverviewScale = 1.44;
    private const double DefaultMacroScale = 2.68;

    // Measured clean paper margins on bible-open-base.jpg (1600x900 virtual stage).
    private static readonly Rect LeftPageRect = new(240, 88, 538, 708);
    private static readonly Rect RightPageRect = new(834, 88, 534, 708);
    private static readonly Rect LeftPrintRect = new(274, 126, 472, 636);
    private static readonly Rect RightPrintRect = new(864, 126, 472, 636);

    private static BitmapSource? _baseArtwork;
    private static bool _artworkAttempted;
    private static (string Key, BitmapSource Bitmap, int PageBlockStart, Dictionary<int, Rect> VerseRects)? _sharedSpreadCache;

    private readonly Viewbox _viewbox;
    private readonly Grid _stage;
    private readonly Image _overscanBackdrop;
    private readonly Grid _cameraLayer;
    private readonly Image _spreadImage;
    private readonly BlurEffect _spreadBlur;
    private readonly Border _highlightGlow;
    private readonly Border _highlightFill;
    private readonly Border _highlightAccent;
    private readonly Canvas _highlightCanvas;
    private readonly Canvas _flipCanvas;
    private readonly Border _flipCastShadow;
    private readonly Border _flipSheet;
    private readonly Border _flipPrintOverlay;
    private readonly ScaleTransform _flipPrintCounterFlip;
    private readonly Border _flipEdgeGilt;
    private readonly ScaleTransform _flipScale;
    private readonly Border _themeScrim;
    private readonly Border _vignetteLayer;
    private readonly Grid _heroHost;
    private readonly StackPanel _heroWords;
    private readonly TextBlock _heroBody;
    private readonly TextBlock _heroReference;
    private readonly TextBlock _heroVersion;
    private readonly TranslateTransform _heroTranslate;
    private readonly ScaleTransform _heroScale;
    private readonly ScaleTransform _cameraScale;
    private readonly TranslateTransform _cameraTranslate;
    private readonly RotateTransform _cameraRotate;

    private Cue? _cue;
    private BibleVisualStyle _style = new();
    private BiblePageContext? _context;
    private BitmapSource? _newSpreadBitmap;
    private BitmapSource? _introSpreadBitmap;
    private string? _introSpreadTheme;
    private Rect _targetVerseRect = new(890, 340, 224, 96);
    private int _pageBlockStart;
    private Dictionary<int, Rect> _verseRects = [];
    private double _targetMacroScale = DefaultMacroScale;
    private double _previousMacroScale = DefaultMacroScale;
    private OpenBibleSnapshot? _previousSnapshot;
    private Rect _previousGlideRect = new(890, 340, 224, 96);
    private BitmapSource? _activeGlideSpread;
    private string? _spreadCacheKey;
    private bool _showingPreviousHero;

    private readonly Stopwatch _clock = new();
    private readonly VSyncFrameLoop _frameLoop;
    private bool _animating;
    private OpenBibleMotionMode _motionMode = OpenBibleMotionMode.OpenAndSearch;
    private int _flipDirection = 1;
    private int _flipCount = 3;
    private string[] _flipLeafHeaders = ["SAGRADAS ESCRITURAS"];
    private int[] _flipLeafPages = [500];
    private readonly Dictionary<string, Brush> _flipLeafBrushCache = new(StringComparer.Ordinal);
    private int _renderedFlipLeafIndex = -1;
    private double _durationMs = 2400;
    private double _paceFactor = 1.0;
    private DateTimeOffset _presentedUtc = DateTimeOffset.UtcNow;
    private double _progress = 1.0;

    public bool IsAnimating => _animating;
    public BiblePageContext? CurrentContext => _context;
    public OpenBibleMotionMode CurrentMotionMode => _motionMode;
    public double TargetMacroScale => _targetMacroScale;
    public double CurrentPaceFactor => _paceFactor;
    public int CurrentFlipCount => _flipCount;

    public OpenBibleView()
    {
        Background = new SolidColorBrush(Color.FromRgb(26, 17, 11));
        ClipToBounds = true;

        _stage = new Grid { Width = StageWidth, Height = StageHeight, Background = new SolidColorBrush(Color.FromRgb(26, 17, 11)), ClipToBounds = true };

        _overscanBackdrop = new Image
        {
            Width = StageWidth,
            Height = StageHeight,
            Stretch = Stretch.UniformToFill,
            Source = LoadBaseArtwork(),
            Opacity = 0.72,
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1.22, 1.22),
            Effect = new BlurEffect { Radius = 18, RenderingBias = RenderingBias.Performance },
            CacheMode = new BitmapCache()
        };

        _spreadBlur = new BlurEffect { Radius = 0, RenderingBias = RenderingBias.Performance };
        _spreadImage = new Image { Width = StageWidth, Height = StageHeight, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_spreadImage, BitmapScalingMode.Linear);

        _highlightCanvas = new Canvas { Width = StageWidth, Height = StageHeight, IsHitTestVisible = false };
        _highlightGlow = new Border
        {
            CornerRadius = new CornerRadius(8),
            Opacity = 0,
            Effect = new BlurEffect { Radius = 14, RenderingBias = RenderingBias.Performance }
        };
        _highlightFill = new Border
        {
            CornerRadius = new CornerRadius(4),
            Opacity = 0
        };
        _highlightAccent = new Border
        {
            Width = 4,
            CornerRadius = new CornerRadius(2),
            Opacity = 0
        };
        _highlightCanvas.Children.Add(_highlightGlow);
        _highlightCanvas.Children.Add(_highlightFill);
        _highlightCanvas.Children.Add(_highlightAccent);

        _flipCanvas = new Canvas { Width = StageWidth, Height = StageHeight, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _flipCastShadow = new Border { Height = LeftPageRect.Height, IsHitTestVisible = false };
        _flipScale = new ScaleTransform(1, 1);
        _flipEdgeGilt = new Border { Width = 3, HorizontalAlignment = HorizontalAlignment.Right, Background = new SolidColorBrush(Color.FromRgb(210, 174, 96)) };
        _flipPrintCounterFlip = new ScaleTransform(1, 1);
        _flipPrintOverlay = new Border
        {
            Margin = new Thickness(32, 36, 34, 40),
            Background = CreateFlipPagePrintBrush("SAGRADAS ESCRITURAS", 500),
            Opacity = 0.68,
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _flipPrintCounterFlip
        };
        var flipContent = new Grid();
        flipContent.Children.Add(_flipPrintOverlay);
        flipContent.Children.Add(_flipEdgeGilt);
        _flipSheet = new Border
        {
            Width = RightPageRect.Width,
            Height = RightPageRect.Height,
            CornerRadius = new CornerRadius(2, 8, 8, 2),
            RenderTransform = _flipScale,
            RenderTransformOrigin = new Point(0, 0.5),
            Child = flipContent,
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 8, Opacity = 0.55 }
        };
        _flipCanvas.Children.Add(_flipCastShadow);
        _flipCanvas.Children.Add(_flipSheet);

        _cameraScale = new ScaleTransform(1, 1);
        _cameraRotate = new RotateTransform(0);
        _cameraTranslate = new TranslateTransform(0, 0);
        var cameraTransforms = new TransformGroup();
        cameraTransforms.Children.Add(_cameraScale);
        cameraTransforms.Children.Add(_cameraRotate);
        cameraTransforms.Children.Add(_cameraTranslate);

        _cameraLayer = new Grid
        {
            Width = StageWidth,
            Height = StageHeight,
            RenderTransformOrigin = new Point(0, 0),
            RenderTransform = cameraTransforms
        };
        _cameraLayer.Children.Add(_spreadImage);
        _cameraLayer.Children.Add(_highlightCanvas);
        _cameraLayer.Children.Add(_flipCanvas);

        _themeScrim = new Border { IsHitTestVisible = false, Opacity = 0 };
        _vignetteLayer = new Border
        {
            IsHitTestVisible = false,
            Background = CreateVignetteBrush(0.72)
        };

        _heroBody = CreateHeroText(76);
        _heroReference = CreateHeroText(40);
        _heroReference.Margin = new Thickness(0, 44, 0, 0);
        _heroVersion = CreateHeroText(26);
        _heroVersion.Margin = new Thickness(0, 16, 0, 0);

        _heroWords = new StackPanel { Width = 1360, VerticalAlignment = VerticalAlignment.Center, CacheMode = new BitmapCache() };
        _heroWords.Children.Add(_heroBody);
        _heroWords.Children.Add(_heroReference);
        _heroWords.Children.Add(_heroVersion);

        _heroScale = new ScaleTransform(1, 1);
        _heroTranslate = new TranslateTransform(0, 0);
        var heroTransform = new TransformGroup();
        heroTransform.Children.Add(_heroScale);
        heroTransform.Children.Add(_heroTranslate);

        _heroHost = new Grid
        {
            Width = StageWidth,
            Height = StageHeight,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = heroTransform,
            IsHitTestVisible = false
        };
        _heroHost.Children.Add(_heroWords);

        _stage.Children.Add(_overscanBackdrop);
        _stage.Children.Add(_cameraLayer);
        _stage.Children.Add(_themeScrim);
        _stage.Children.Add(_vignetteLayer);
        _stage.Children.Add(_heroHost);

        _viewbox = new Viewbox
        {
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _stage
        };
        Content = _viewbox;
        _frameLoop = new VSyncFrameLoop(OnRenderTick);
        Unloaded += (_, _) => StopAnimation();
    }

    private static TextBlock CreateHeroText(double size) => new()
    {
        FontFamily = new FontFamily("Segoe UI"),
        FontSize = size,
        Foreground = Brushes.White,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap
    };

    public OpenBibleSnapshot? CaptureSnapshot()
    {
        if (_cue is null || _context is null || _newSpreadBitmap is null) return null;
        var spread = _activeGlideSpread ?? _newSpreadBitmap;
        return new OpenBibleSnapshot(
            _cue.Copy(), _style with { }, _context, spread, _targetVerseRect,
            _pageBlockStart, new Dictionary<int, Rect>(_verseRects),
            _targetMacroScale, _presentedUtc, _paceFactor);
    }

    public void SetPassage(Cue cue, BibleVisualStyle style)
    {
        _stage.CacheMode = null;
        _cue = cue.Copy();
        _style = style.Normalize();
        _context = ResolveContext(_cue);
        _previousSnapshot = null;
        _activeGlideSpread = null;
        _showingPreviousHero = false;
        ApplyThemeBrushes();
        ApplyHeroStyleAndText(_cue, _style);
        EnsureSpreadRendered();
        _targetMacroScale = ComputeAdaptiveMacroScale(_cue, _targetVerseRect);
        _previousMacroScale = _targetMacroScale;
        _spreadImage.CacheMode = null;
        _spreadImage.Source = _newSpreadBitmap;
    }

    public void ShowSettled()
    {
        StopAnimation();
        _previousSnapshot = null;
        _activeGlideSpread = null;
        _motionMode = OpenBibleMotionMode.OpenAndSearch;
        _paceFactor = 1.0;
        _presentedUtc = DateTimeOffset.UtcNow;
        _progress = 1.0;
        EnsureHeroText(showPrevious: false);
        _spreadImage.Source = _newSpreadBitmap;
        RenderFrame(1.0);
        _stage.CacheMode = new BitmapCache();
    }

    public void BeginAnimation(OpenBibleSnapshot? previous, bool forceFull = false)
    {
        StopAnimation();
        _stage.CacheMode = null;
        if (_cue is null || _context is null) { ShowSettled(); return; }

        var now = DateTimeOffset.UtcNow;
        _previousSnapshot = forceFull ? null : previous;
        _activeGlideSpread = null;
        _renderedFlipLeafIndex = -1;
        _paceFactor = ComputePaceFactor(_previousSnapshot, now);
        _presentedUtc = now;

        if (_previousSnapshot is null)
        {
            _motionMode = OpenBibleMotionMode.OpenAndSearch;
            _previousMacroScale = _targetMacroScale;
            _flipDirection = 1;
            _flipCount = 3;
            BuildOpenLeafHeaders(_context);
            _durationMs = Math.Clamp(_style.OpenBibleDurationMilliseconds * _paceFactor, 900, 4000);
        }
        else
        {
            var prev = _previousSnapshot;
            _previousMacroScale = prev.AdaptiveMacroScale;
            bool sameBook = string.Equals(prev.Context.Book, _context.Book, StringComparison.OrdinalIgnoreCase);
            bool sameChapter = sameBook && prev.Context.Chapter == _context.Chapter;

            if (sameChapter)
            {
                if (prev.VerseRects.TryGetValue(_context.VerseStart, out var targetOnPrevSpread))
                {
                    // Improvement 3: target verse is physically printed on the exact same open Bible spread
                    // (same column OR across to the adjacent column) -> pure smooth physical pan with zero zoom dip!
                    _motionMode = OpenBibleMotionMode.SameChapterGlide;
                    _previousGlideRect = prev.TargetVerseRect;
                    if (prev.PageBlockStart != _pageBlockStart)
                    {
                        _activeGlideSpread = prev.SpreadBitmap;
                        _targetVerseRect = targetOnPrevSpread;
                        _verseRects = new Dictionary<int, Rect>(prev.VerseRects);
                        _pageBlockStart = prev.PageBlockStart;
                    }
                    else
                    {
                        _activeGlideSpread = _newSpreadBitmap;
                    }
                    _targetMacroScale = ComputeAdaptiveMacroScale(_cue, _targetVerseRect);
                    bool crossesColumn = Math.Abs((_targetVerseRect.X + _targetVerseRect.Width * 0.5) - (_previousGlideRect.X + _previousGlideRect.Width * 0.5)) > 120;
                    double baseMs = crossesColumn ? _style.OpenBibleDurationMilliseconds * 0.52 : _style.OpenBibleDurationMilliseconds * 0.42;
                    _durationMs = Math.Clamp(baseMs * _paceFactor, 520, 1450);
                }
                else
                {
                    // Crossed off the physical page to the next/previous block of the same chapter -> 1 graceful page turn!
                    _motionMode = OpenBibleMotionMode.SinglePageTurn;
                    _flipDirection = _context.VerseStart >= prev.Context.VerseStart ? 1 : -1;
                    _flipCount = 1;
                    BuildIntermediateLeafHeaders(prev.Context, _context, 1);
                    _durationMs = Math.Clamp(_style.OpenBibleDurationMilliseconds * 0.76 * _paceFactor, 900, 2400);
                }
            }
            else if (sameBook && Math.Abs(_context.Chapter - prev.Context.Chapter) == 1)
            {
                // Improvement 1: adjacent chapter -> single natural page turn without full overview pullback!
                _motionMode = OpenBibleMotionMode.SinglePageTurn;
                _flipDirection = _context.Chapter > prev.Context.Chapter ? 1 : -1;
                _flipCount = 1;
                BuildIntermediateLeafHeaders(prev.Context, _context, 1);
                _durationMs = Math.Clamp(_style.OpenBibleDurationMilliseconds * 0.78 * _paceFactor, 950, 2600);
            }
            else
            {
                // Distant chapter or book jump -> full continuous pullback + proportional multi-page search with real intermediate books!
                _motionMode = OpenBibleMotionMode.PullBackAndSearch;
                ComputeFlipDirectionAndCount(prev.Context, _context);
                BuildIntermediateLeafHeaders(prev.Context, _context, _flipCount);
                double distanceStretch = _flipCount >= 5 ? 1.38 : _flipCount == 4 ? 1.32 : 1.24;
                _durationMs = Math.Clamp(_style.OpenBibleDurationMilliseconds * distanceStretch * _paceFactor, 1300, 4800);
            }
        }

        _progress = 0;
        RenderFrame(0);
        _animating = true;
        _clock.Restart();
        _frameLoop.Start();
    }

    public void Seek(double progress, OpenBibleMotionMode? mode = null, int? flipDirection = null, OpenBibleSnapshot? previousSnapshot = null)
    {
        StopAnimation();
        _stage.CacheMode = null;
        if (previousSnapshot is not null)
        {
            _previousSnapshot = previousSnapshot;
            _previousMacroScale = previousSnapshot.AdaptiveMacroScale;
            if (_context is not null)
            {
                _previousGlideRect = previousSnapshot.PageBlockStart == _pageBlockStart
                    ? previousSnapshot.TargetVerseRect
                    : EstimateVerseRect(previousSnapshot.Context, _context);
            }
        }
        if (mode is { } m) _motionMode = m;
        if (flipDirection is { } dir)
        {
            _flipDirection = dir >= 0 ? 1 : -1;
            if (_motionMode == OpenBibleMotionMode.SinglePageTurn) _flipCount = 1;
        }
        _progress = Math.Clamp(progress, 0, 1);
        RenderFrame(_progress);
    }

    public void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        _clock.Stop();
        _frameLoop.Stop();
    }

    private static double ComputeAdaptiveMacroScale(Cue cue, Rect verseRect)
    {
        int chars = (cue.Body ?? "").Trim().Length;
        double byLength = chars <= 55
            ? 2.92
            : chars <= 120
                ? Lerp(2.92, 2.74, (chars - 55) / 65.0)
                : chars <= 210
                    ? Lerp(2.74, 2.54, (chars - 120) / 90.0)
                    : Lerp(2.54, 2.36, Math.Clamp((chars - 210) / 160.0, 0, 1));

        double byHeight = verseRect.Height <= 50
            ? 2.92
            : verseRect.Height >= 150
                ? 2.38
                : Lerp(2.92, 2.38, (verseRect.Height - 50) / 100.0);

        return Math.Clamp(Math.Min(byLength, byHeight + 0.08), 2.35, 2.95);
    }

    private static double ComputePaceFactor(OpenBibleSnapshot? previous, DateTimeOffset now)
    {
        if (previous is null) return 1.0;
        double elapsed = Math.Max(0, (now - previous.PresentedUtc).TotalSeconds);
        if (elapsed < 3.5)
        {
            double rapidTarget = Lerp(0.62, 0.80, elapsed / 3.5);
            return Math.Clamp(Math.Min(previous.PaceFactor * 0.92, rapidTarget), 0.60, 1.0);
        }
        if (elapsed < 6.5)
        {
            return Lerp(previous.PaceFactor, 1.0, (elapsed - 3.5) / 3.0);
        }
        return 1.0;
    }

    private void ComputeFlipDirectionAndCount(BiblePageContext prev, BiblePageContext next)
    {
        if (prev.BookIndex >= 0 && next.BookIndex >= 0)
        {
            int prevPos = prev.BookIndex * 2000 + prev.Chapter * 20 + Math.Min(prev.VerseStart, 19);
            int nextPos = next.BookIndex * 2000 + next.Chapter * 20 + Math.Min(next.VerseStart, 19);
            _flipDirection = nextPos >= prevPos ? 1 : -1;

            int bookDelta = Math.Abs(next.BookIndex - prev.BookIndex);
            int approxChapters = bookDelta == 0
                ? Math.Abs(next.Chapter - prev.Chapter)
                : bookDelta * 14 + Math.Abs(next.Chapter - prev.Chapter);
            _flipCount = approxChapters <= 6 ? 2
                : approxChapters <= 22 ? 3
                : approxChapters <= 55 ? 4
                : approxChapters <= 160 ? 5
                : 6;
        }
        else
        {
            _flipDirection = 1;
            _flipCount = 3;
        }
    }

    private void BuildOpenLeafHeaders(BiblePageContext target)
    {
        var books = BibleCatalog.CanonicalBooks;
        _flipLeafHeaders = new string[_flipCount];
        _flipLeafPages = new int[_flipCount];
        int targetBook = target.BookIndex >= 0 && target.BookIndex < books.Count ? target.BookIndex : 42;
        if (targetBook <= 0)
        {
            for (int i = 0; i < _flipCount; i++)
            {
                _flipLeafHeaders[i] = "SAGRADAS ESCRITURAS";
                _flipLeafPages[i] = i + 1;
            }
            return;
        }
        int lastPriorBook = targetBook - 1;
        int startBook = Math.Max(0, targetBook - _flipCount);
        for (int i = 0; i < _flipCount; i++)
        {
            double t = _flipCount <= 1 ? 1.0 : (double)i / (_flipCount - 1);
            int idx = Math.Clamp((int)Math.Round(Lerp(startBook, lastPriorBook, t)), 0, lastPriorBook);
            _flipLeafHeaders[i] = books[idx].ToUpperInvariant();
            _flipLeafPages[i] = Math.Max(1, idx * 18 + Math.Max(1, target.Chapter) * 2);
        }
    }

    private void BuildIntermediateLeafHeaders(BiblePageContext prev, BiblePageContext next, int count)
    {
        var books = BibleCatalog.CanonicalBooks;
        _flipLeafHeaders = new string[count];
        _flipLeafPages = new int[count];
        int fromIdx = prev.BookIndex >= 0 && prev.BookIndex < books.Count ? prev.BookIndex : -1;
        int toIdx = next.BookIndex >= 0 && next.BookIndex < books.Count ? next.BookIndex : -1;

        for (int i = 0; i < count; i++)
        {
            double t = count <= 1 ? 1.0 : (double)(i + 1) / (count + 0.35);
            if (fromIdx >= 0 && toIdx >= 0)
            {
                int idx = Math.Clamp((int)Math.Round(Lerp(fromIdx, toIdx, t)), 0, books.Count - 1);
                _flipLeafHeaders[i] = books[idx].ToUpperInvariant();
                int approxChapter = (int)Math.Max(1, Math.Round(Lerp(prev.Chapter, next.Chapter, t)));
                _flipLeafPages[i] = Math.Max(1, idx * 18 + approxChapter * 2);
            }
            else
            {
                _flipLeafHeaders[i] = next.Book.ToUpperInvariant();
                _flipLeafPages[i] = Math.Max(1, 220 + next.Chapter * 2);
            }
        }
    }

    private void SetSpreadBlur(double radius)
    {
        if (radius <= 0.05)
        {
            if (_spreadImage.Effect is not null) _spreadImage.Effect = null;
            if (_spreadImage.CacheMode is not null) _spreadImage.CacheMode = null;
            return;
        }
        bool radiusChanged = !ReferenceEquals(_spreadImage.Effect, _spreadBlur) || Math.Abs(_spreadBlur.Radius - radius) > 0.25;
        if (radiusChanged)
        {
            if (_spreadImage.CacheMode is not null) _spreadImage.CacheMode = null;
            _spreadBlur.Radius = radius;
            if (!ReferenceEquals(_spreadImage.Effect, _spreadBlur)) _spreadImage.Effect = _spreadBlur;
        }
        else if (_spreadImage.CacheMode is null)
        {
            _spreadImage.CacheMode = new BitmapCache();
        }
    }

    private void OnRenderTick()
    {
        if (!_animating) return;
        var p = _durationMs <= 1 ? 1.0 : Math.Clamp(_clock.Elapsed.TotalMilliseconds / _durationMs, 0, 1);
        _progress = p;
        RenderFrame(p);
        if (p >= 1.0)
        {
            StopAnimation();
            _stage.CacheMode = new BitmapCache();
        }
    }

    private void RenderFrame(double p)
    {
        switch (_motionMode)
        {
            case OpenBibleMotionMode.PullBackAndSearch when _previousSnapshot is not null:
                RenderPullBackAndSearch(p, _previousSnapshot);
                break;
            case OpenBibleMotionMode.SinglePageTurn when _previousSnapshot is not null:
                RenderSinglePageTurn(p, _previousSnapshot);
                break;
            case OpenBibleMotionMode.SameChapterGlide:
                RenderSameChapterGlide(p);
                break;
            default:
                RenderOpenAndSearch(p);
                break;
        }
    }

    private void RenderOpenAndSearch(double p)
    {
        EnsureHeroText(showPrevious: false);
        EnsureIntroSpreadRendered();

        double flipT = Range(p, 0.04, 0.52);
        bool flipping = flipT > 0.001 && flipT < 0.999;
        // Reveal the target book underneath right as the final turning leaf crosses the spine,
        // so the book name & verse emerge naturally from beneath the turning page.
        double paced = EaseOutCubic(flipT) * Math.Max(1, _flipCount);
        bool revealTarget = flipT >= 0.999 || paced >= Math.Max(1, _flipCount) - 0.52;
        var activeSpread = revealTarget ? _newSpreadBitmap : (_introSpreadBitmap ?? _newSpreadBitmap);
        if (activeSpread is not null && !ReferenceEquals(_spreadImage.Source, activeSpread))
        {
            _spreadImage.CacheMode = null;
            _spreadImage.Source = activeSpread;
        }

        UpdatePageFlipVisual(flipT, flipping, singleTurn: false);

        double hlSweep = EaseOutCubic(Range(p, 0.50, 0.68));
        double hlFade = Range(p, 0.48, 0.56);
        double hlSoften = Range(p, 0.74, 0.96);
        UpdateHighlightVisual(_targetVerseRect, hlSweep, hlFade, hlSoften);

        double searchDolly = EaseInOutSine(Range(p, 0.00, 0.58));
        double zoomT = EaseInOutQuart(Range(p, 0.52, 0.94));
        double basePushScale = Lerp(MinOverviewScale, SearchDollyEndScale, searchDolly);
        double scale = Lerp(basePushScale, _targetMacroScale, zoomT);

        double baseTilt = Lerp(0.45, -0.35, searchDolly);
        double tilt = Lerp(baseTilt, -1.45, zoomT);

        double targetCenterX = _targetVerseRect.X + _targetVerseRect.Width * 0.5;
        double targetCenterY = _targetVerseRect.Y + _targetVerseRect.Height * 0.5;
        double searchFocusX = Lerp(StageWidth * 0.5, targetCenterX, searchDolly * 0.16);
        double searchFocusY = Lerp(StageHeight * 0.5, targetCenterY, searchDolly * 0.16);
        double focusX = Lerp(searchFocusX, targetCenterX, zoomT);
        double focusY = Lerp(searchFocusY, targetCenterY, zoomT);
        ApplyCamera(scale, tilt, focusX, focusY);

        double blurT = EaseInOutCubic(Range(p, 0.60, 0.94));
        SetSpreadBlur(Lerp(0, 5.4, blurT));

        double scrimMax = ScrimMaxOpacity();
        _themeScrim.Opacity = Lerp(0.08, scrimMax, EaseInOutCubic(Range(p, 0.56, 0.93)));
        _vignetteLayer.Opacity = Lerp(0.62, 1.0, Math.Max(searchDolly * 0.35, zoomT));

        double heroT = EaseOutCubic(Range(p, 0.68, 1.00));
        _heroHost.Opacity = heroT;
        _heroTranslate.Y = Lerp(34, 0, heroT);
        double hScale = Lerp(0.94, 1.0, heroT);
        _heroScale.ScaleX = hScale;
        _heroScale.ScaleY = hScale;
    }

    private void RenderSinglePageTurn(double p, OpenBibleSnapshot prev)
    {
        double scrimMax = ScrimMaxOpacity();
        double prevCenterX = prev.TargetVerseRect.X + prev.TargetVerseRect.Width * 0.5;
        double prevCenterY = prev.TargetVerseRect.Y + prev.TargetVerseRect.Height * 0.5;
        double nextCenterX = _targetVerseRect.X + _targetVerseRect.Width * 0.5;
        double nextCenterY = _targetVerseRect.Y + _targetVerseRect.Height * 0.5;

        // One smooth hand-like page turn (0.20 -> 0.62) while camera stays close (~1.44x -> 1.56x)
        double flipT = Range(p, 0.20, 0.62);
        bool flipping = flipT > 0.001 && flipT < 0.999;
        UpdatePageFlipVisual(flipT, flipping, singleTurn: true);

        bool useNewSpread = flipT >= 0.44;
        var activeSpread = useNewSpread ? _newSpreadBitmap : prev.SpreadBitmap;
        if (activeSpread is not null && !ReferenceEquals(_spreadImage.Source, activeSpread))
        {
            _spreadImage.CacheMode = null;
            _spreadImage.Source = activeSpread;
        }

        double liftT = EaseInOutCubic(Range(p, 0.00, 0.26));
        double glideT = EaseInOutSine(Range(p, 0.24, 0.64));
        double settleT = EaseInOutQuart(Range(p, 0.58, 0.94));

        // Subtle mid-frame pivot around the right page so the single turning leaf stays prominent
        double midPivotX = Lerp(StageWidth * 0.56, nextCenterX, 0.28);
        double midPivotY = StageHeight * 0.50;

        double scale, tilt, focusX, focusY;
        if (p < 0.26)
        {
            scale = Lerp(_previousMacroScale, SingleTurnOverviewScale, liftT);
            tilt = Lerp(-1.45, -0.45, liftT);
            focusX = Lerp(prevCenterX, midPivotX, liftT);
            focusY = Lerp(prevCenterY, midPivotY, liftT);
        }
        else
        {
            double turnScale = Lerp(SingleTurnOverviewScale, SingleTurnOverviewScale + 0.14, glideT);
            scale = Lerp(turnScale, _targetMacroScale, settleT);
            double turnTilt = Lerp(-0.45, -0.75, glideT);
            tilt = Lerp(turnTilt, -1.45, settleT);
            focusX = Lerp(Lerp(midPivotX, nextCenterX, glideT * 0.35), nextCenterX, settleT);
            focusY = Lerp(Lerp(midPivotY, nextCenterY, glideT * 0.35), nextCenterY, settleT);
        }
        ApplyCamera(scale, tilt, focusX, focusY);

        if (!useNewSpread)
        {
            double oldFade = 1.0 - EaseOutCubic(Range(p, 0.04, 0.20));
            UpdateHighlightVisual(prev.TargetVerseRect, 1.0, oldFade, 0.65);
        }
        else
        {
            double hlSweep = EaseOutCubic(Range(p, 0.56, 0.74));
            double hlFade = Range(p, 0.54, 0.62);
            double hlSoften = Range(p, 0.76, 0.96);
            UpdateHighlightVisual(_targetVerseRect, hlSweep, hlFade, hlSoften);
        }

        double outBlur = 1.0 - EaseOutCubic(Range(p, 0.02, 0.24));
        double inBlur = EaseInOutCubic(Range(p, 0.64, 0.94));
        SetSpreadBlur(Lerp(0.6, 5.4, Math.Max(outBlur, inBlur)));

        double outScrim = 1.0 - EaseOutCubic(Range(p, 0.02, 0.24));
        double inScrim = EaseInOutCubic(Range(p, 0.62, 0.94));
        _themeScrim.Opacity = Lerp(0.14, scrimMax, Math.Max(outScrim, inScrim));
        _vignetteLayer.Opacity = Lerp(0.72, 1.0, Math.Max(outBlur, settleT));

        if (p < 0.34)
        {
            EnsureHeroText(showPrevious: true);
            double fadeOut = 1.0 - EaseOutCubic(Range(p, 0.00, 0.16));
            _heroHost.Opacity = fadeOut;
            _heroTranslate.Y = Lerp(0, 22, 1.0 - fadeOut);
            double hs = Lerp(1.0, 0.96, 1.0 - fadeOut);
            _heroScale.ScaleX = _heroScale.ScaleY = hs;
        }
        else
        {
            EnsureHeroText(showPrevious: false);
            double heroIn = EaseOutCubic(Range(p, 0.70, 1.00));
            _heroHost.Opacity = heroIn;
            _heroTranslate.Y = Lerp(28, 0, heroIn);
            double hs = Lerp(0.95, 1.0, heroIn);
            _heroScale.ScaleX = _heroScale.ScaleY = hs;
        }
    }

    private void RenderPullBackAndSearch(double p, OpenBibleSnapshot prev)
    {
        double scrimMax = ScrimMaxOpacity();
        double prevCenterX = prev.TargetVerseRect.X + prev.TargetVerseRect.Width * 0.5;
        double prevCenterY = prev.TargetVerseRect.Y + prev.TargetVerseRect.Height * 0.5;
        double nextCenterX = _targetVerseRect.X + _targetVerseRect.Width * 0.5;
        double nextCenterY = _targetVerseRect.Y + _targetVerseRect.Height * 0.5;

        double flipT = Range(p, 0.26, 0.64);
        bool flipping = flipT > 0.001 && flipT < 0.999;
        UpdatePageFlipVisual(flipT, flipping, singleTurn: false);

        double swapThreshold = 0.26 + (0.64 - 0.26) * (0.35 / Math.Max(1, _flipCount));
        bool useNewSpread = p >= swapThreshold;
        var activeSpread = useNewSpread ? _newSpreadBitmap : prev.SpreadBitmap;
        if (activeSpread is not null && !ReferenceEquals(_spreadImage.Source, activeSpread))
        {
            _spreadImage.CacheMode = null;
            _spreadImage.Source = activeSpread;
        }

        double pullT = EaseInOutCubic(Range(p, 0.00, 0.28));
        double dollyT = EaseInOutSine(Range(p, 0.28, 0.66));
        double zoomT = EaseInOutQuart(Range(p, 0.62, 0.95));

        double scale, tilt, focusX, focusY;
        if (p < 0.28)
        {
            scale = Lerp(_previousMacroScale, MinOverviewScale, pullT);
            tilt = Lerp(-1.45, 0.35, pullT);
            focusX = Lerp(prevCenterX, StageWidth * 0.5, pullT);
            focusY = Lerp(prevCenterY, StageHeight * 0.5, pullT);
        }
        else
        {
            double searchScale = Lerp(MinOverviewScale, SearchDollyEndScale, dollyT);
            scale = Lerp(searchScale, _targetMacroScale, zoomT);

            double searchTilt = Lerp(0.35, -0.35, dollyT);
            tilt = Lerp(searchTilt, -1.45, zoomT);

            double searchFocusX = Lerp(StageWidth * 0.5, nextCenterX, dollyT * 0.18);
            double searchFocusY = Lerp(StageHeight * 0.5, nextCenterY, dollyT * 0.18);
            focusX = Lerp(searchFocusX, nextCenterX, zoomT);
            focusY = Lerp(searchFocusY, nextCenterY, zoomT);
        }
        ApplyCamera(scale, tilt, focusX, focusY);

        if (!useNewSpread)
        {
            double oldFade = 1.0 - EaseOutCubic(Range(p, 0.04, 0.22));
            UpdateHighlightVisual(prev.TargetVerseRect, 1.0, oldFade, 0.65);
        }
        else
        {
            double hlSweep = EaseOutCubic(Range(p, 0.60, 0.76));
            double hlFade = Range(p, 0.58, 0.64);
            double hlSoften = Range(p, 0.78, 0.97);
            UpdateHighlightVisual(_targetVerseRect, hlSweep, hlFade, hlSoften);
        }

        double outBlur = 1.0 - EaseOutCubic(Range(p, 0.02, 0.24));
        double inBlur = EaseInOutCubic(Range(p, 0.68, 0.95));
        SetSpreadBlur(5.4 * Math.Max(outBlur, inBlur));

        double outScrim = 1.0 - EaseOutCubic(Range(p, 0.02, 0.24));
        double inScrim = EaseInOutCubic(Range(p, 0.66, 0.95));
        _themeScrim.Opacity = Lerp(0.08, scrimMax, Math.Max(outScrim, inScrim));
        _vignetteLayer.Opacity = Lerp(0.64, 1.0, Math.Max(outBlur, zoomT));

        if (p < 0.35)
        {
            EnsureHeroText(showPrevious: true);
            double fadeOut = 1.0 - EaseOutCubic(Range(p, 0.00, 0.16));
            _heroHost.Opacity = fadeOut;
            _heroTranslate.Y = Lerp(0, 26, 1.0 - fadeOut);
            double hs = Lerp(1.0, 0.95, 1.0 - fadeOut);
            _heroScale.ScaleX = hs;
            _heroScale.ScaleY = hs;
        }
        else
        {
            EnsureHeroText(showPrevious: false);
            double heroIn = EaseOutCubic(Range(p, 0.74, 1.00));
            _heroHost.Opacity = heroIn;
            _heroTranslate.Y = Lerp(32, 0, heroIn);
            double hs = Lerp(0.94, 1.0, heroIn);
            _heroScale.ScaleX = hs;
            _heroScale.ScaleY = hs;
        }
    }

    private void RenderSameChapterGlide(double p)
    {
        var spread = _activeGlideSpread ?? _newSpreadBitmap;
        if (spread is not null && !ReferenceEquals(_spreadImage.Source, spread))
        {
            _spreadImage.CacheMode = null;
            _spreadImage.Source = spread;
        }

        _flipCanvas.Visibility = Visibility.Collapsed;
        // Pure smooth physical pan across the same page or across columns, linearly adapting macro scale with zero zoom dip.
        double moveT = EaseInOutCubic(Range(p, 0.0, 0.86));
        var activeRect = new Rect(
            Lerp(_previousGlideRect.X, _targetVerseRect.X, moveT),
            Lerp(_previousGlideRect.Y, _targetVerseRect.Y, moveT),
            Lerp(_previousGlideRect.Width, _targetVerseRect.Width, moveT),
            Lerp(_previousGlideRect.Height, _targetVerseRect.Height, moveT));

        double smoothScale = Lerp(_previousMacroScale, _targetMacroScale, moveT);
        ApplyCamera(smoothScale, -1.45, activeRect.X + activeRect.Width * 0.5, activeRect.Y + activeRect.Height * 0.5);
        SetSpreadBlur(5.4);

        UpdateHighlightVisual(activeRect, 1.0, 1.0, 0.55);

        _themeScrim.Opacity = ScrimMaxOpacity();
        _vignetteLayer.Opacity = 1.0;

        if (_previousSnapshot is not null && p < 0.30)
        {
            EnsureHeroText(showPrevious: true);
            double fadeOut = 1.0 - EaseOutCubic(Range(p, 0.00, 0.28));
            _heroHost.Opacity = fadeOut;
            _heroTranslate.Y = Lerp(0, -14, 1.0 - fadeOut);
            _heroScale.ScaleX = _heroScale.ScaleY = 1.0;
        }
        else
        {
            EnsureHeroText(showPrevious: false);
            double heroT = EaseOutCubic(Range(p, 0.30, 0.94));
            _heroHost.Opacity = heroT;
            _heroTranslate.Y = Lerp(18, 0, heroT);
            _heroScale.ScaleX = _heroScale.ScaleY = 1.0;
        }
    }

    private void EnsureHeroText(bool showPrevious)
    {
        if (showPrevious && _previousSnapshot is not null)
        {
            if (!_showingPreviousHero)
            {
                _showingPreviousHero = true;
                ApplyHeroStyleAndText(_previousSnapshot.Cue, _previousSnapshot.Style);
            }
        }
        else if (_showingPreviousHero && _cue is not null)
        {
            _showingPreviousHero = false;
            ApplyHeroStyleAndText(_cue, _style);
        }
    }

    private double ScrimMaxOpacity() => _style.OpenBibleTheme switch { "Ivory" => 0.56, "Parchment" => 0.60, _ => 0.68 };

    private void ApplyCamera(double scale, double angleDegrees, double focusX, double focusY)
    {
        // Mathematically ensure the rotated photo ALWAYS covers the entire 1600x900 viewport with zero black edges.
        double absRad = Math.Abs(angleDegrees) * Math.PI / 180.0;
        double absCos = Math.Cos(absRad);
        double absSin = Math.Sin(absRad);
        double minSafeScale = Math.Max(
            (StageWidth * absCos + StageHeight * absSin) / StageWidth,
            (StageWidth * absSin + StageHeight * absCos) / StageHeight) + 0.02;
        if (scale < minSafeScale) scale = minSafeScale;

        double neededHalfW = (StageWidth * 0.5 * absCos + StageHeight * 0.5 * absSin) / scale;
        double neededHalfH = (StageWidth * 0.5 * absSin + StageHeight * 0.5 * absCos) / scale;
        double minX = neededHalfW, maxX = StageWidth - neededHalfW;
        double minY = neededHalfH, maxY = StageHeight - neededHalfH;
        focusX = minX <= maxX ? Math.Clamp(focusX, minX, maxX) : StageWidth * 0.5;
        focusY = minY <= maxY ? Math.Clamp(focusY, minY, maxY) : StageHeight * 0.5;

        _cameraScale.ScaleX = scale;
        _cameraScale.ScaleY = scale;
        _cameraRotate.Angle = angleDegrees;

        double rad = angleDegrees * Math.PI / 180.0;
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);
        double sx = focusX * scale;
        double sy = focusY * scale;
        double rx = sx * cos - sy * sin;
        double ry = sx * sin + sy * cos;

        _cameraTranslate.X = StageWidth * 0.5 - rx;
        _cameraTranslate.Y = StageHeight * 0.5 - ry;
    }

    private void UpdatePageFlipVisual(double flipT, bool visible, bool singleTurn)
    {
        if (!visible)
        {
            _flipCanvas.Visibility = Visibility.Collapsed;
            _flipCanvas.Opacity = 1.0;
            return;
        }

        _flipCanvas.Visibility = Visibility.Visible;
        int totalLeaves = singleTurn ? 1 : Math.Max(1, _flipCount);
        double paced = singleTurn
            ? EaseInOutCubic(flipT)
            : EaseOutCubic(flipT) * totalLeaves;
        int leafIdx = Math.Clamp((int)Math.Floor(paced), 0, totalLeaves - 1);
        double local = paced - Math.Floor(paced);
        if (local <= 0.0001 && paced >= totalLeaves - 0.001) local = 0.999;

        // Smooth fade-in on the first lift and smooth settle fade-out on the final landing leaf
        // so the turning page never pops into or out of existence abruptly.
        double entryFade = EaseOutCubic(Range(flipT, 0.00, 0.09));
        double settleFade = leafIdx == totalLeaves - 1
            ? 1.0 - EaseInOutCubic(Range(local, 0.68, 1.00))
            : 1.0;
        _flipCanvas.Opacity = Math.Clamp(entryFade * settleFade, 0.0, 1.0);

        double theta = _flipDirection >= 0 ? local * Math.PI : (1.0 - local) * Math.PI;
        double cos = Math.Cos(theta);
        double sin = Math.Sin(theta);

        // Counter-flip the printed overlay on the back face so book headers are never mirrored,
        // and soften ink slightly while passing over the left page so it blends cleanly into the spread.
        _flipPrintCounterFlip.ScaleX = cos >= 0 ? 1.0 : -1.0;
        _flipPrintOverlay.Opacity = cos >= 0 ? 0.66 : 0.42;

        // Swap the real canonical intermediate book header printed on the turning leaf
        if (_renderedFlipLeafIndex != leafIdx && _flipLeafHeaders.Length > 0)
        {
            _renderedFlipLeafIndex = leafIdx;
            int headerIdx = Math.Min(leafIdx, _flipLeafHeaders.Length - 1);
            string bookHeader = _flipLeafHeaders[headerIdx];
            int pageNum = _flipLeafPages.Length > headerIdx ? _flipLeafPages[headerIdx] : 500;
            string cacheKey = $"{bookHeader}|{pageNum}";
            if (!_flipLeafBrushCache.TryGetValue(cacheKey, out var leafBrush))
            {
                if (_flipLeafBrushCache.Count > 24) _flipLeafBrushCache.Clear();
                leafBrush = CreateFlipPagePrintBrush(bookHeader, pageNum);
                _flipLeafBrushCache[cacheKey] = leafBrush;
            }
            _flipPrintOverlay.Background = leafBrush;
        }

        Canvas.SetLeft(_flipSheet, SpineX);
        Canvas.SetTop(_flipSheet, RightPageRect.Top);
        _flipScale.ScaleX = Math.Abs(cos) < 0.015 ? (cos >= 0 ? 0.015 : -0.015) : cos;
        _flipScale.ScaleY = 1.0 + 0.032 * sin;

        byte baseR = _style.OpenBibleTheme == "Ivory" ? (byte)248 : (byte)242;
        byte baseG = _style.OpenBibleTheme == "Ivory" ? (byte)243 : (byte)231;
        byte baseB = _style.OpenBibleTheme == "Ivory" ? (byte)230 : (byte)208;
        byte shadeR = (byte)Math.Clamp(baseR - 58 * sin, 145, 255);
        byte shadeG = (byte)Math.Clamp(baseG - 62 * sin, 130, 255);
        byte shadeB = (byte)Math.Clamp(baseB - 66 * sin, 110, 255);
        byte hiR = (byte)Math.Clamp(baseR + 10 * sin, 0, 255);
        byte hiG = (byte)Math.Clamp(baseG + 10 * sin, 0, 255);
        byte hiB = (byte)Math.Clamp(baseB + 12 * sin, 0, 255);

        if (_flipSheetBrush is null)
        {
            _flipSheetStop1 = new GradientStop(Color.FromRgb(shadeR, shadeG, shadeB), 0.14);
            _flipSheetStop2 = new GradientStop(Color.FromRgb(hiR, hiG, hiB), 0.45);
            _flipSheetStop3 = new GradientStop(Color.FromRgb(baseR, baseG, baseB), 0.86);
            _flipSheetBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(165, 140, 108), 0.00),
                    _flipSheetStop1,
                    _flipSheetStop2,
                    _flipSheetStop3,
                    new GradientStop(Color.FromRgb(208, 189, 152), 1.00)
                }
            };
            _flipSheet.Background = _flipSheetBrush;
        }
        else
        {
            _flipSheetStop1!.Color = Color.FromRgb(shadeR, shadeG, shadeB);
            _flipSheetStop2!.Color = Color.FromRgb(hiR, hiG, hiB);
            _flipSheetStop3!.Color = Color.FromRgb(baseR, baseG, baseB);
            if (!ReferenceEquals(_flipSheet.Background, _flipSheetBrush))
                _flipSheet.Background = _flipSheetBrush;
        }
        _flipEdgeGilt.Opacity = 0.85;

        double shadowWidth = Math.Max(18, RightPageRect.Width * (0.18 + 0.42 * sin));
        _flipCastShadow.Width = shadowWidth;
        Canvas.SetTop(_flipCastShadow, RightPageRect.Top);
        var shadowAlpha = (byte)(125 * sin);
        if (cos >= 0)
        {
            Canvas.SetLeft(_flipCastShadow, SpineX);
            if (_flipShadowRightBrush is null)
            {
                _flipShadowRightStop = new GradientStop(Color.FromArgb(shadowAlpha, 18, 10, 4), 0.0);
                _flipShadowRightBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops = new GradientStopCollection { _flipShadowRightStop, new GradientStop(Color.FromArgb(0, 18, 10, 4), 1.0) }
                };
            }
            else _flipShadowRightStop!.Color = Color.FromArgb(shadowAlpha, 18, 10, 4);
            if (!ReferenceEquals(_flipCastShadow.Background, _flipShadowRightBrush))
                _flipCastShadow.Background = _flipShadowRightBrush;
        }
        else
        {
            Canvas.SetLeft(_flipCastShadow, SpineX - shadowWidth);
            if (_flipShadowLeftBrush is null)
            {
                _flipShadowLeftStop = new GradientStop(Color.FromArgb(shadowAlpha, 18, 10, 4), 1.0);
                _flipShadowLeftBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops = new GradientStopCollection { new GradientStop(Color.FromArgb(0, 18, 10, 4), 0.0), _flipShadowLeftStop }
                };
            }
            else _flipShadowLeftStop!.Color = Color.FromArgb(shadowAlpha, 18, 10, 4);
            if (!ReferenceEquals(_flipCastShadow.Background, _flipShadowLeftBrush))
                _flipCastShadow.Background = _flipShadowLeftBrush;
        }
    }

    private LinearGradientBrush? _flipSheetBrush, _flipShadowRightBrush, _flipShadowLeftBrush;
    private GradientStop? _flipSheetStop1, _flipSheetStop2, _flipSheetStop3, _flipShadowRightStop, _flipShadowLeftStop;

    private void UpdateHighlightVisual(Rect rect, double sweep, double fadeIn, double soften)
    {
        if (fadeIn <= 0.001 || sweep <= 0.001)
        {
            _highlightFill.Opacity = _highlightGlow.Opacity = _highlightAccent.Opacity = 0;
            return;
        }

        double padX = 10, padY = 6;
        double w = Math.Max(8, (rect.Width + padX * 2) * sweep);
        double h = Math.Max(22, rect.Height + padY * 2);
        double x = rect.X - padX;
        double y = rect.Y - padY;

        Canvas.SetLeft(_highlightGlow, x - 6);
        Canvas.SetTop(_highlightGlow, y - 4);
        _highlightGlow.Width = w + 12;
        _highlightGlow.Height = h + 8;
        _highlightGlow.Opacity = fadeIn * Lerp(0.55, 0.34, soften);

        Canvas.SetLeft(_highlightFill, x);
        Canvas.SetTop(_highlightFill, y);
        _highlightFill.Width = w;
        _highlightFill.Height = h;
        _highlightFill.Opacity = fadeIn * Lerp(0.36, 0.22, soften);

        Canvas.SetLeft(_highlightAccent, x - 3);
        Canvas.SetTop(_highlightAccent, y + 3);
        _highlightAccent.Height = Math.Max(14, h - 6);
        _highlightAccent.Opacity = fadeIn * Lerp(0.95, 0.45, soften);
    }

    private void ApplyThemeBrushes()
    {
        switch (_style.OpenBibleTheme)
        {
            case "Parchment":
                _themeScrim.Background = new SolidColorBrush(Color.FromRgb(26, 17, 10));
                _highlightGlow.Background = new SolidColorBrush(Color.FromRgb(245, 198, 86));
                _highlightFill.Background = new SolidColorBrush(Color.FromRgb(240, 190, 74));
                _highlightAccent.Background = new SolidColorBrush(Color.FromRgb(220, 152, 42));
                _vignetteLayer.Background = CreateVignetteBrush(0.68, Color.FromRgb(24, 14, 7));
                break;
            case "Ivory":
                _themeScrim.Background = new SolidColorBrush(Color.FromRgb(20, 18, 16));
                _highlightGlow.Background = new SolidColorBrush(Color.FromRgb(234, 188, 78));
                _highlightFill.Background = new SolidColorBrush(Color.FromRgb(232, 182, 68));
                _highlightAccent.Background = new SolidColorBrush(Color.FromRgb(186, 128, 34));
                _vignetteLayer.Background = CreateVignetteBrush(0.58, Color.FromRgb(16, 14, 12));
                break;
            default:
                _themeScrim.Background = new SolidColorBrush(Color.FromRgb(10, 9, 13));
                _highlightGlow.Background = new SolidColorBrush(Color.FromRgb(248, 200, 84));
                _highlightFill.Background = new SolidColorBrush(Color.FromRgb(238, 186, 70));
                _highlightAccent.Background = new SolidColorBrush(Color.FromRgb(236, 172, 54));
                _vignetteLayer.Background = CreateVignetteBrush(0.76, Color.FromRgb(8, 7, 11));
                break;
        }
    }

    private static Brush CreateFlipPagePrintBrush(string bookHeader, int pageNumber)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            var serif = new FontFamily("Georgia");
            var italicTypeface = new Typeface(serif, FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);
            var headerBrush = new SolidColorBrush(Color.FromArgb(195, 92, 68, 46));
            var rulePen = new Pen(new SolidColorBrush(Color.FromArgb(115, 118, 92, 66)), 1.0);
            var colPen = new Pen(new SolidColorBrush(Color.FromArgb(55, 118, 92, 66)), 0.8);
            var lineBrush = new SolidColorBrush(Color.FromArgb(110, 56, 40, 26));
            var accentBrush = new SolidColorBrush(Color.FromArgb(165, 134, 54, 34));

            var titleFt = MakeText(bookHeader, italicTypeface, 12.5, headerBrush);
            var numFt = MakeText(pageNumber.ToString(CultureInfo.InvariantCulture), italicTypeface, 11.5, headerBrush);
            dc.DrawText(titleFt, new Point((468 - titleFt.Width) * 0.5, 0));
            dc.DrawText(numFt, new Point(468 - numFt.Width, 1));
            dc.DrawLine(rulePen, new Point(0, 20), new Point(468, 20));
            dc.DrawLine(colPen, new Point(234, 30), new Point(234, 622));

            int seed = Math.Abs(bookHeader.GetHashCode()) % 11;
            double[] lengths = [0.96, 0.91, 0.98, 0.84, 0.95, 0.88, 0.62, 0.94, 0.97, 0.86, 0.92, 0.78, 0.96, 0.90, 0.97, 0.72, 0.95, 0.89, 0.93, 0.82, 0.96, 0.68, 0.94, 0.91, 0.87, 0.95, 0.79, 0.92, 0.85, 0.74, 0.96, 0.89, 0.93, 0.64];
            for (int col = 0; col < 2; col++)
            {
                double x = col == 0 ? 0 : 246;
                double colW = 222;
                for (int row = 0; row < lengths.Length; row++)
                {
                    double y = 34 + row * 17;
                    double w = colW * lengths[(row + col * 7 + seed) % lengths.Length];
                    if ((row + seed) % 5 == 0)
                    {
                        dc.DrawRectangle(accentBrush, null, new Rect(x, y, 10, 4.0));
                        dc.DrawRectangle(lineBrush, null, new Rect(x + 14, y, Math.Max(20, w - 14), 4.0));
                    }
                    else
                    {
                        dc.DrawRectangle(lineBrush, null, new Rect(x, y, w, 4.0));
                    }
                }
            }
        }
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    private static Brush CreateVignetteBrush(double edgeAlpha, Color? tint = null)
    {
        var c = tint ?? Color.FromRgb(8, 7, 11);
        byte aMid = (byte)Math.Clamp(edgeAlpha * 0.22 * 255, 0, 255);
        byte aEdge = (byte)Math.Clamp(edgeAlpha * 255, 0, 255);
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.72,
            RadiusY = 0.74,
            GradientStops = new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.35),
                new GradientStop(Color.FromArgb(aMid, c.R, c.G, c.B), 0.68),
                new GradientStop(Color.FromArgb(aEdge, c.R, c.G, c.B), 1.00)
            }
        };
        brush.Freeze();
        return brush;
    }

    private void ApplyHeroStyleAndText(Cue cue, BibleVisualStyle style)
    {
        FontFamily font;
        try { font = new FontFamily(style.FontFamily); }
        catch (ArgumentException) { font = new FontFamily("Segoe UI"); }

        var foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(style.TextColor));
        var alignment = style.Alignment switch { "Left" => TextAlignment.Left, "Right" => TextAlignment.Right, _ => TextAlignment.Center };

        foreach (var block in new[] { _heroBody, _heroReference, _heroVersion })
        {
            block.FontFamily = font;
            block.FontWeight = style.Bold ? FontWeights.Bold : FontWeights.Normal;
            block.FontStyle = style.Italic ? FontStyles.Italic : FontStyles.Normal;
            block.Foreground = foreground;
            block.TextAlignment = alignment;
            block.Effect = style.TextEffect switch
            {
                "Glow" => new DropShadowEffect { Color = foreground.Color, BlurRadius = 20, ShadowDepth = 0, Opacity = 0.88 },
                _ => new DropShadowEffect { Color = Colors.Black, BlurRadius = 14, ShadowDepth = 3, Opacity = 0.88 }
            };
        }

        if (style.ReferenceFontFamily is { } referenceFont)
        {
            try { _heroReference.FontFamily = new FontFamily(referenceFont); }
            catch (ArgumentException) { _heroReference.FontFamily = font; }
        }
        if (style.ReferenceColor is { } referenceColor)
        {
            var refBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(referenceColor));
            _heroReference.Foreground = refBrush;
            if (_heroReference.Effect is DropShadowEffect glow && style.TextEffect == "Glow") glow.Color = refBrush.Color;
        }
        else if (foreground.Color == Colors.White)
        {
            _heroReference.Foreground = new SolidColorBrush(Color.FromRgb(245, 224, 168));
        }

        _heroVersion.Opacity = 0.82;
        _heroBody.Text = string.IsNullOrWhiteSpace(cue.Body) ? cue.Title : cue.Body;
        _heroReference.Text = cue.Reference;
        _heroVersion.Text = cue.Version;
        _heroReference.Visibility = string.IsNullOrWhiteSpace(cue.Reference) ? Visibility.Collapsed : Visibility.Visible;
        _heroVersion.Visibility = string.IsNullOrWhiteSpace(cue.Version) || !style.ShowVersion ? Visibility.Collapsed : Visibility.Visible;

        double maxSize = style.FontSize;
        void SetSizes(double size)
        {
            _heroBody.FontSize = size;
            _heroReference.FontSize = Math.Clamp(size * 0.56, 22, 48);
            _heroVersion.FontSize = Math.Clamp(size * 0.38, 18, 30);
            _heroWords.InvalidateMeasure();
            _heroWords.Measure(new Size(1360, double.PositiveInfinity));
        }
        SetSizes(maxSize);
        if (_heroWords.DesiredSize.Height > 740)
        {
            double small = 18, large = maxSize;
            for (int i = 0; i < 12; i++)
            {
                double mid = (small + large) * 0.5;
                SetSizes(mid);
                if (_heroWords.DesiredSize.Height > 740) large = mid; else small = mid;
            }
            SetSizes(small);
        }
    }

    private void EnsureIntroSpreadRendered()
    {
        if (_introSpreadBitmap is not null && _introSpreadTheme == _style.OpenBibleTheme) return;
        _introSpreadTheme = _style.OpenBibleTheme;

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var artwork = LoadBaseArtwork();
            if (artwork is not null)
                dc.DrawImage(artwork, new Rect(0, 0, StageWidth, StageHeight));
            else
                DrawFallbackBookBackground(dc);

            if (_style.OpenBibleTheme == "Ivory")
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(26, 255, 253, 245)), null, new Rect(0, 0, StageWidth, StageHeight));
            else if (_style.OpenBibleTheme == "Parchment")
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(28, 184, 128, 52)), null, new Rect(0, 0, StageWidth, StageHeight));

            dc.DrawRectangle(CreateFlipPagePrintBrush("SAGRADAS ESCRITURAS", 1), null, LeftPrintRect);
            dc.DrawRectangle(CreateFlipPagePrintBrush("SAGRADAS ESCRITURAS", 2), null, RightPrintRect);

            var leftGutterShadow = new LinearGradientBrush(
                Color.FromArgb(0, 32, 20, 10),
                Color.FromArgb(44, 26, 15, 7),
                new Point(0, 0.5), new Point(1, 0.5));
            dc.DrawRoundedRectangle(leftGutterShadow, null, new Rect(LeftPageRect.Right - 44, LeftPageRect.Top + 14, 44, LeftPageRect.Height - 28), 6, 6);

            var rightGutterShadow = new LinearGradientBrush(
                Color.FromArgb(48, 26, 15, 7),
                Color.FromArgb(0, 32, 20, 10),
                new Point(0, 0.5), new Point(1, 0.5));
            dc.DrawRoundedRectangle(rightGutterShadow, null, new Rect(RightPageRect.Left, RightPageRect.Top + 14, 48, RightPageRect.Height - 28), 6, 6);
        }

        var rtb = new RenderTargetBitmap((int)StageWidth, (int)StageHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        _introSpreadBitmap = rtb;
    }

    private void EnsureSpreadRendered()
    {
        if (_context is null || _cue is null) return;
        var key = $"{_context.Book}|{_context.Chapter}|{_context.VerseStart}|{_context.VerseEnd}|{_cue.Body.GetHashCode()}|{_style.OpenBibleTheme}";
        if (key == _spreadCacheKey && _newSpreadBitmap is not null) return;
        _spreadCacheKey = key;

        var verses = BuildDisplayVerses(_context, _cue);
        int targetIdx = verses.FindIndex(v => v.Verse <= _context.VerseStart && v.EndVerse >= _context.VerseStart);
        if (targetIdx < 0) targetIdx = verses.FindIndex(v => v.Verse >= _context.VerseStart);
        if (targetIdx < 0) targetIdx = 0;
        int rightStartIdx = (targetIdx / VersesPerPageBlock) * VersesPerPageBlock;

        var blockKey = _context.ChapterVerses.Count > 0
            ? $"{_context.Book}|{_context.Chapter}|{rightStartIdx}|{_style.OpenBibleTheme}|{_cue.Version}|{verses.Count}"
            : null;
        if (blockKey is not null && _sharedSpreadCache is { } cached && cached.Key == blockKey
            && TryGetUnionRect(cached.VerseRects, _context.VerseStart, _context.VerseEnd, out var cachedRect))
        {
            _newSpreadBitmap = cached.Bitmap;
            _pageBlockStart = cached.PageBlockStart;
            _verseRects = new Dictionary<int, Rect>(cached.VerseRects);
            _targetVerseRect = cachedRect;
            return;
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var artwork = LoadBaseArtwork();
            if (artwork is not null)
                dc.DrawImage(artwork, new Rect(0, 0, StageWidth, StageHeight));
            else
                DrawFallbackBookBackground(dc);

            if (_style.OpenBibleTheme == "Ivory")
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(26, 255, 253, 245)), null, new Rect(0, 0, StageWidth, StageHeight));
            else if (_style.OpenBibleTheme == "Parchment")
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(28, 184, 128, 52)), null, new Rect(0, 0, StageWidth, StageHeight));

            _targetVerseRect = DrawPrintedPages(dc, _context, verses, rightStartIdx, out _pageBlockStart, out _verseRects);

            var leftGutterShadow = new LinearGradientBrush(
                Color.FromArgb(0, 32, 20, 10),
                Color.FromArgb(44, 26, 15, 7),
                new Point(0, 0.5), new Point(1, 0.5));
            dc.DrawRoundedRectangle(leftGutterShadow, null, new Rect(LeftPageRect.Right - 44, LeftPageRect.Top + 14, 44, LeftPageRect.Height - 28), 6, 6);

            var rightGutterShadow = new LinearGradientBrush(
                Color.FromArgb(48, 26, 15, 7),
                Color.FromArgb(0, 32, 20, 10),
                new Point(0, 0.5), new Point(1, 0.5));
            dc.DrawRoundedRectangle(rightGutterShadow, null, new Rect(RightPageRect.Left, RightPageRect.Top + 14, 48, RightPageRect.Height - 28), 6, 6);
        }

        var rtb = new RenderTargetBitmap((int)StageWidth, (int)StageHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        _newSpreadBitmap = rtb;
        if (blockKey is not null)
            _sharedSpreadCache = (blockKey, rtb, _pageBlockStart, new Dictionary<int, Rect>(_verseRects));
    }

    private static bool TryGetUnionRect(IReadOnlyDictionary<int, Rect> verseRects, int start, int end, out Rect union)
    {
        union = Rect.Empty;
        for (int v = start; v <= end; v++)
        {
            if (!verseRects.TryGetValue(v, out var rect)) return false;
            union = union.IsEmpty ? rect : Rect.Union(union, rect);
        }
        return !union.IsEmpty && union.Width >= 10;
    }

    private static Rect DrawPrintedPages(DrawingContext dc, BiblePageContext ctx, List<BiblePageVerse> verses, int rightStartIdx, out int pageBlockStart, out Dictionary<int, Rect> verseRects)
    {
        verseRects = [];
        var serif = new FontFamily("Georgia");
        var normalTypeface = new Typeface(serif, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var boldTypeface = new Typeface(serif, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var italicTypeface = new Typeface(serif, FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);

        var inkNormal = new SolidColorBrush(Color.FromArgb(215, 44, 32, 22));
        var inkTarget = new SolidColorBrush(Color.FromArgb(245, 24, 15, 8));
        var inkHeader = new SolidColorBrush(Color.FromArgb(185, 104, 80, 56));
        var inkNumber = new SolidColorBrush(Color.FromArgb(215, 132, 54, 34));
        var rulePen = new Pen(new SolidColorBrush(Color.FromArgb(95, 128, 104, 76)), 0.9);
        var colDividerPen = new Pen(new SolidColorBrush(Color.FromArgb(50, 128, 104, 76)), 0.7);

        int basePage = Math.Max(1, (ctx.BookIndex >= 0 ? ctx.BookIndex * 18 : 220) + ctx.Chapter * 2);
        string bookUpper = ctx.Book.ToUpperInvariant();
        string chapterLabel = $"CAPÍTULO {ctx.Chapter}";

        DrawHeader(dc, LeftPrintRect, basePage.ToString(CultureInfo.InvariantCulture), bookUpper, leftAlignedNumber: true, italicTypeface, inkHeader, rulePen);
        DrawHeader(dc, RightPrintRect, (basePage + 1).ToString(CultureInfo.InvariantCulture), chapterLabel, leftAlignedNumber: false, italicTypeface, inkHeader, rulePen);

        const double colGap = 24;
        double leftColW = (LeftPrintRect.Width - colGap) * 0.5;
        double rightColW = (RightPrintRect.Width - colGap) * 0.5;
        double bodyTop = LeftPrintRect.Top + 34;
        double bodyBottom = LeftPrintRect.Bottom - 6;

        dc.DrawLine(colDividerPen, new Point(LeftPrintRect.Left + leftColW + colGap * 0.5, bodyTop + 4), new Point(LeftPrintRect.Left + leftColW + colGap * 0.5, bodyBottom));
        dc.DrawLine(colDividerPen, new Point(RightPrintRect.Left + rightColW + colGap * 0.5, bodyTop + 4), new Point(RightPrintRect.Left + rightColW + colGap * 0.5, bodyBottom));

        var columns = new[]
        {
            new Rect(LeftPrintRect.Left, bodyTop, leftColW, bodyBottom - bodyTop),
            new Rect(LeftPrintRect.Left + leftColW + colGap, bodyTop, leftColW, bodyBottom - bodyTop),
            new Rect(RightPrintRect.Left, bodyTop, rightColW, bodyBottom - bodyTop),
            new Rect(RightPrintRect.Left + rightColW + colGap, bodyTop, rightColW, bodyBottom - bodyTop)
        };

        const double fontSize = 11.4;
        const double lineHeight = 15.8;

        // Anchor each page on stable 14-verse blocks spanning both right columns so consecutive verses stay at exact printed coordinates.
        pageBlockStart = rightStartIdx;
        int leftStartIdx = Math.Max(0, rightStartIdx - VersesPerPageBlock);

        if (rightStartIdx > 0)
            DrawVerseStream(dc, columns, 0, 2, verses, leftStartIdx, rightStartIdx, ctx, normalTypeface, boldTypeface, inkNormal, inkTarget, inkNumber, fontSize, lineHeight, drawChapterHeader: leftStartIdx == 0 && ctx.Chapter > 0, verseRects);
        else
            DrawBookOpeningPage(dc, columns[0], columns[1], ctx, normalTypeface, boldTypeface, italicTypeface, inkHeader, inkNormal, inkNumber, rulePen);

        var targetRect = DrawVerseStream(dc, columns, 2, 4, verses, rightStartIdx, verses.Count, ctx, normalTypeface, boldTypeface, inkNormal, inkTarget, inkNumber, fontSize, lineHeight, drawChapterHeader: rightStartIdx == 0 && ctx.Chapter > 0, verseRects);

        if (targetRect.IsEmpty || targetRect.Width < 10)
            targetRect = new Rect(columns[2].Left, columns[2].Top + 120, columns[2].Width, 86);

        return targetRect;
    }

    private static void DrawHeader(DrawingContext dc, Rect page, string pageNum, string label, bool leftAlignedNumber, Typeface typeface, Brush brush, Pen rulePen)
    {
        var labelFt = MakeText(label, typeface, 10.5, brush);
        var numFt = MakeText(pageNum, typeface, 10.5, brush);
        double y = page.Top;
        dc.DrawText(labelFt, new Point(page.Left + (page.Width - labelFt.Width) * 0.5, y));
        dc.DrawText(numFt, new Point(leftAlignedNumber ? page.Left : page.Right - numFt.Width, y));
        dc.DrawLine(rulePen, new Point(page.Left, y + 20), new Point(page.Right, y + 20));
    }

    private static void DrawBookOpeningPage(DrawingContext dc, Rect col0, Rect col1, BiblePageContext ctx,
        Typeface normal, Typeface bold, Typeface italic, Brush inkHeader, Brush inkNormal, Brush inkNumber, Pen rulePen)
    {
        double left = col0.Left;
        double width = col1.Right - col0.Left;
        double centerY = col0.Top + col0.Height * 0.34;

        var ornament = MakeText("✦  ❦  ✦", normal, 13, inkNumber);
        dc.DrawText(ornament, new Point(left + (width - ornament.Width) * 0.5, centerY - 56));

        var title = MakeText(ctx.Book.ToUpperInvariant(), bold, 21, inkNormal);
        dc.DrawText(title, new Point(left + (width - title.Width) * 0.5, centerY - 22));

        dc.DrawLine(rulePen, new Point(left + 70, centerY + 18), new Point(left + width - 70, centerY + 18));

        var subtitle = MakeText($"Sagradas Escrituras · Capítulo {ctx.Chapter}", italic, 12, inkHeader);
        dc.DrawText(subtitle, new Point(left + (width - subtitle.Width) * 0.5, centerY + 32));
    }

    private static Rect DrawVerseStream(DrawingContext dc, Rect[] columns, int startCol, int endCol,
        List<BiblePageVerse> verses, int fromIdx, int toIdxExclusive, BiblePageContext ctx,
        Typeface normal, Typeface bold, Brush inkNormal, Brush inkTarget, Brush inkNumber,
        double fontSize, double lineHeight, bool drawChapterHeader, Dictionary<int, Rect> verseRects)
    {
        int col = startCol;
        double y = columns[col].Top;
        Rect targetUnion = Rect.Empty;

        if (drawChapterHeader)
        {
            var heading = MakeText($"CAPÍTULO {ctx.Chapter}", bold, 13.5, inkNumber);
            dc.DrawText(heading, new Point(columns[col].Left + (columns[col].Width - heading.Width) * 0.5, y + 2));
            y += heading.Height + 12;
        }

        for (int i = fromIdx; i < toIdxExclusive && col < endCol; i++)
        {
            var verse = verses[i];
            bool isTarget = verse.Verse <= ctx.VerseEnd && verse.EndVerse >= ctx.VerseStart;

            string fullText = $"{verse.Number}  {verse.Text.Trim()}";
            var ft = new FormattedText(
                fullText,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                isTarget ? bold : normal,
                fontSize,
                isTarget ? inkTarget : inkNormal,
                1.0)
            {
                MaxTextWidth = columns[col].Width,
                LineHeight = lineHeight,
                TextAlignment = TextAlignment.Left
            };

            int numLen = verse.Number.Length;
            ft.SetForegroundBrush(inkNumber, 0, numLen);
            ft.SetFontWeight(FontWeights.Bold, 0, numLen);
            ft.SetFontSize(fontSize * 0.80, 0, numLen);

            if (y + ft.Height > columns[col].Bottom)
            {
                col++;
                if (col >= endCol) break;
                y = columns[col].Top;
            }

            var verseRect = new Rect(columns[col].Left, y, columns[col].Width, ft.Height);
            dc.DrawText(ft, new Point(verseRect.Left, verseRect.Top));

            for (int vNum = verse.Verse; vNum <= verse.EndVerse; vNum++)
                verseRects[vNum] = verseRect;

            if (isTarget)
                targetUnion = targetUnion.IsEmpty ? verseRect : Rect.Union(targetUnion, verseRect);

            y += ft.Height + 6.5;
        }

        return targetUnion;
    }

    private static List<BiblePageVerse> BuildDisplayVerses(BiblePageContext ctx, Cue cue)
    {
        if (ctx.ChapterVerses.Count > 0)
            return ctx.ChapterVerses.ToList();

        var body = string.IsNullOrWhiteSpace(cue.Body) ? cue.Title : cue.Body.Trim();
        var list = new List<BiblePageVerse>();
        if (ctx.VerseStart > 1)
        {
            list.Add(new BiblePageVerse(Math.Max(1, ctx.VerseStart - 2), Math.Max(1, ctx.VerseStart - 2),
                "Lámpara es a mis pies tu palabra, y lumbrera a mi camino."));
            list.Add(new BiblePageVerse(Math.Max(1, ctx.VerseStart - 1), Math.Max(1, ctx.VerseStart - 1),
                "En mi corazón he guardado tus dichos, para no pecar contra ti."));
        }
        list.Add(new BiblePageVerse(ctx.VerseStart, ctx.VerseEnd, body));
        list.Add(new BiblePageVerse(ctx.VerseEnd + 1, ctx.VerseEnd + 1,
            "La suma de tu palabra es verdad, y eterno es todo juicio de tu justicia."));
        list.Add(new BiblePageVerse(ctx.VerseEnd + 2, ctx.VerseEnd + 2,
            "Tu palabra permanece para siempre en los cielos; de generación en generación es tu fidelidad."));
        return list;
    }

    private Rect EstimateVerseRect(BiblePageContext previous, BiblePageContext current)
    {
        int delta = Math.Clamp(current.VerseStart - previous.VerseStart, -4, 4);
        double prevY = Math.Clamp(_targetVerseRect.Y - delta * 62.0, RightPrintRect.Top + 40, RightPrintRect.Bottom - 90);
        return new Rect(_targetVerseRect.X, prevY, _targetVerseRect.Width, _targetVerseRect.Height);
    }

    private static BiblePageContext ResolveContext(Cue cue)
    {
        if (cue.BiblePage is { } page) return page;
        var reference = string.IsNullOrWhiteSpace(cue.Reference) ? cue.Title : cue.Reference;
        var match = Regex.Match(reference ?? "", @"^(?<book>.+?)\s+(?<chapter>\d+)\s*[:.,]\s*(?<start>\d+)(?:\s*[-–—]\s*(?<end>\d+))?", RegexOptions.CultureInvariant);
        if (match.Success
            && int.TryParse(match.Groups["chapter"].Value, out var chapter)
            && int.TryParse(match.Groups["start"].Value, out var start))
        {
            var book = match.Groups["book"].Value.Trim();
            var end = match.Groups["end"].Success && int.TryParse(match.Groups["end"].Value, out var parsedEnd) && parsedEnd >= start ? parsedEnd : start;
            return new BiblePageContext(book, BibleCatalog.GetBookIndex(book), chapter, start, end, []);
        }
        return new BiblePageContext("Sagradas Escrituras", 18, 1, 1, 1, []);
    }

    private static FormattedText MakeText(string text, Typeface typeface, double size, Brush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);

    private static void DrawFallbackBookBackground(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(22, 16, 12)), null, new Rect(0, 0, StageWidth, StageHeight));
        var cover = new SolidColorBrush(Color.FromRgb(56, 33, 21));
        dc.DrawRoundedRectangle(cover, null, new Rect(190, 56, 1220, 788), 16, 16);
        var paper = new SolidColorBrush(Color.FromRgb(242, 232, 210));
        dc.DrawRoundedRectangle(paper, null, LeftPageRect, 4, 4);
        dc.DrawRoundedRectangle(paper, null, RightPageRect, 4, 4);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(126, 28, 34)), null, new Rect(SpineX - 8, 72, 16, 760));
    }

    private static BitmapSource? LoadBaseArtwork()
    {
        if (_artworkAttempted) return _baseArtwork;
        _artworkAttempted = true;
        try
        {
            var uri = new Uri("pack://application:,,,/CultoStudio;component/Assets/Transitions/bible-open-base.jpg", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo?.Stream is not null)
            {
                using var stream = streamInfo.Stream;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                bmp.EndInit();
                bmp.Freeze();
                _baseArtwork = bmp;
                return _baseArtwork;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            Debug.WriteLine("OpenBibleView pack resource fallback: " + ex.Message);
        }

        try
        {
            var diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Transitions", "bible-open-base.jpg");
            if (File.Exists(diskPath))
            {
                using var stream = File.OpenRead(diskPath);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                bmp.EndInit();
                bmp.Freeze();
                _baseArtwork = bmp;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Debug.WriteLine("OpenBibleView disk fallback: " + ex.Message);
        }
        return _baseArtwork;
    }

    private static double Range(double value, double start, double end) =>
        end <= start ? (value >= end ? 1 : 0) : Math.Clamp((value - start) / (end - start), 0, 1);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);
    private static double EaseInOutSine(double t) => -(Math.Cos(Math.PI * t) - 1) * 0.5;
    private static double EaseInOutCubic(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    private static double EaseInOutQuart(double t) => t < 0.5 ? 8 * t * t * t * t : 1 - Math.Pow(-2 * t + 2, 4) / 2;
}
