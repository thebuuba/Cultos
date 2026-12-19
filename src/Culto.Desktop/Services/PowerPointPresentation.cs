using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace Culto.Desktop.Services;

// PowerPoint owns the rendering, builds, transitions and embedded media. Only our
// untitled read-only copy is closed; an existing user's presentation is never owned.
public sealed partial class PowerPointPresentation : IDisposable
{
    private dynamic? _application, _presentation, _show;
    private PowerPointToolbarSuppressor? _toolbarSuppressor;
    private readonly HashSet<int> _pausedMedia = [];
    private int _pausedMediaSlideId;
    private int _lastSlideIndex;
    private bool _isPaused;
    public IntPtr Handle { get; private set; }
    public int SlideCount { get; private set; }
    public int SlideIndex
    {
        get
        {
            if (_show is null) return 0;
            dynamic? view = null;
            try { view = _show.View; return ReadSlidePosition(view); }
            catch (COMException) { return _lastSlideIndex; }
            finally { Release(view); }
        }
    }
    public int ClickIndex
    {
        get
        {
            if (_show is null) return 0;
            dynamic? view = null;
            try { view = _show.View; return (int)view.GetClickIndex(); }
            catch (COMException) { return 0; }
            finally { Release(view); }
        }
    }
    public bool IsRunning => Handle != IntPtr.Zero && IsWindow(Handle);
    public static bool IsAvailable => Type.GetTypeFromProgID("PowerPoint.Application") is not null;

    public void Open(string path)
    {
        if (_presentation is not null) throw new InvalidOperationException("La presentación ya está abierta.");
        var type = Type.GetTypeFromProgID("PowerPoint.Application")
            ?? throw new InvalidOperationException("Instala Microsoft PowerPoint para presentar con animaciones y videos.");
        var fullPath = Path.GetFullPath(path);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                _application = Activator.CreateInstance(type)!;
                int security = (int)_application.AutomationSecurity;
                try
                {
                    _application.AutomationSecurity = 3;
                    dynamic? presentations = null;
                    try
                    {
                        presentations = _application.Presentations;
                        _presentation = presentations.Open(fullPath, -1, -1, 0);
                    }
                    finally { Release(presentations); }
                }
                finally { _application.AutomationSecurity = security; }
                dynamic? slides = null;
                try
                {
                    slides = _presentation.Slides;
                    SlideCount = (int)slides.Count;
                }
                finally { Release(slides); }
                if (SlideCount == 0) throw new InvalidDataException("La presentación no contiene diapositivas.");
                CaptureAudioChannels(fullPath);
                return;
            }
            catch (COMException error) when (attempt < 4 && IsTransientOfficeStartupError(error.HResult))
            {
                // Office may still be tearing down a previous POWERPNT process after its last deck closed.
                Dispose();
                System.Threading.Thread.Sleep(250 * (attempt + 1));
            }
            catch { Dispose(); throw; }
        }
    }

    internal static bool IsTransientComError(int hresult) => IsTransientOfficeStartupError(hresult);

    private static bool IsTransientOfficeStartupError(int hresult) => hresult is
        unchecked((int)0x800706B5) // RPC_S_UNKNOWN_IF
        or unchecked((int)0x800706BA) // RPC_S_SERVER_UNAVAILABLE
        or unchecked((int)0x8001010A) // RPC_E_SERVERCALL_RETRYLATER
        or unchecked((int)0x80010001) // RPC_E_CALL_REJECTED
        or unchecked((int)0x80080005); // CO_E_SERVER_EXEC_FAILURE

    private static int _activeLiveShows;
    public static bool HasActiveLiveShow => Volatile.Read(ref _activeLiveShows) > 0;
    private bool _countedLiveShow;

    public void Start(DisplayInfo? display, bool keepOnScreen = true)
    {
        if (_presentation is null) throw new InvalidOperationException("No hay presentación preparada.");
        var previousFocus = CaptureForeground();
        var previousWindows = TopLevelWindows();
        try
        {
            dynamic settings = _presentation.SlideShowSettings;
            try
            {
                // ppShowTypeSpeaker (screenClass) preserves native GPU slide transitions (Fade, Push, Morph, 3D)
                // both top-level on HDMI and locally, while disabling Office's Presenter View.
                settings.ShowType = 1;
                settings.ShowWithAnimation = -1;
                try { settings.ShowWithNarration = -1; } catch (COMException) { }
                try { settings.ShowPresenterView = 0; } catch (COMException) { }
                try { settings.ShowMediaControls = 0; } catch (COMException) { }
                _show = settings.Run();
            }
            finally { Release(settings); }
            _lastSlideIndex = 1;
            // Some PowerPoint versions expose HWND in the type library but reject
            // IDispatch access. Office can reuse its empty application frame for
            // this show, so ownership includes an existing frame renamed by Run.
            Handle = FindOwnedShowWindow(previousWindows, (string)_presentation.Name);
            if (Handle == IntPtr.Zero) throw new InvalidOperationException("PowerPoint no entregó una ventana de presentación independiente.");
            _toolbarSuppressor = PowerPointToolbarSuppressor.Capture(Handle);
            var style = GetWindowLong(Handle, -16);
            SetWindowLong(Handle, -16, style & ~0x00FF0000); // No frame, caption, sizing border or scrollbars.
            var extended = GetWindowLong(Handle, -20);
            SetWindowLong(Handle, -20, (extended | 0x08000080) & ~0x00040000); // NOACTIVATE, TOOLWINDOW.
            Place(display, keepOnScreen: keepOnScreen);
            if (keepOnScreen) EnsureRunning();
        }
        finally { RestoreForeground(previousFocus, replayAsync: true); }
    }

    public void Place(DisplayInfo? display, bool keepOnScreen = false)
    {
        if (!IsRunning) return;
        bool onAir = display is not null || keepOnScreen;
        if (onAir && !_countedLiveShow)
        {
            _countedLiveShow = true;
            Interlocked.Increment(ref _activeLiveShows);
        }
        else if (!onAir && _countedLiveShow)
        {
            _countedLiveShow = false;
            Interlocked.Decrement(ref _activeLiveShows);
        }
        var screens = System.Windows.Forms.SystemInformation.VirtualScreen;
        var primary = System.Windows.Forms.Screen.PrimaryScreen?.Bounds;
        var width = display?.Width ?? Math.Max(1920, primary?.Width ?? 1920);
        var height = display?.Height ?? Math.Max(1080, primary?.Height ?? 1080);
        int left, top;
        IntPtr zOrder;
        if (display is not null)
        {
            left = display.Left;
            top = display.Top;
            zOrder = new IntPtr(-1); // HWND_TOPMOST on HDMI
        }
        else if (keepOnScreen)
        {
            // Keep 2px anchored to the primary monitor edge at HWND_BOTTOM so DXGI/DWM
            // retains the monitor's VSync for smooth 60 FPS GPU transitions (Morph, Push,
            // Fade, 3D) and animations without ever showing over desktop windows.
            var anchorLeft = primary?.Left ?? screens.Left;
            var anchorTop = primary?.Top ?? screens.Top;
            left = anchorLeft - width + 2;
            top = anchorTop;
            zOrder = new IntPtr(1); // HWND_BOTTOM
        }
        else
        {
            left = screens.Left - 4000;
            top = screens.Top;
            zOrder = new IntPtr(-2); // HWND_NOTOPMOST offscreen while parked/hidden
        }
        var extended = GetWindowLong(Handle, -20);
        var desiredExtended = display is null && keepOnScreen
            ? ((extended | 0x080000A0) & ~0x00040000) // NOACTIVATE, TOOLWINDOW, TRANSPARENT (click-through)
            : ((extended | 0x08000080) & ~0x00040020);
        var styleChanged = desiredExtended != extended;
        if (styleChanged) SetWindowLong(Handle, -20, desiredExtended);
        uint flags = display is null && !keepOnScreen
            ? (uint)(0x0010 | (styleChanged ? 0x0020 : 0)) // Offscreen park: avoid SWP_SHOWWINDOW redraw flash
            : (uint)(0x0010 | 0x0020 | 0x0040);
        if (!SetWindowPos(Handle, zOrder, left, top, width, height, flags))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        if (display is not null || keepOnScreen)
            Projection.NativePresentationWindow.FitContent(Handle);
    }

    public bool Advance(int direction)
    {
        if (!IsRunning || _show is null) return false;
        var previousFocus = CaptureForeground();
        dynamic view = _show.View;
        try
        {
            // PowerPoint's screenClass can auto-pause (ppSlideShowPaused) or drift out of running
            // state when hidden or reparented. Restore ppSlideShowRunning before advancing.
            if (!_isPaused && (int)view.State != 1) view.State = 1;
            int rawSlide = (int)view.CurrentShowPosition;
            int slide = ReadSlidePosition(view);
            int click = 0, count = 0;
            try { click = (int)view.GetClickIndex(); count = (int)view.GetClickCount(); }
            catch (COMException) { }
            if (direction > 0)
            {
                // Next executes the build and native slide transitions; during an in-flight
                // transition CurrentShowPosition can temporarily be 0 until the slide settles.
                if (rawSlide == 0 || click < count || slide < SlideCount) view.Next();
                else return false; // Keep the last slide on screen.
            }
            else
            {
                if (rawSlide == 0 || click > 0 || slide > 1) view.Previous();
                else return false;
            }
            return true;
        }
        finally { Release(view); RestoreForeground(previousFocus, replayAsync: false); }
    }

    public void EnsureRunning()
    {
        if (_show is null || !IsRunning || _isPaused) return;
        var previousFocus = CaptureForeground();
        dynamic? view = null;
        try
        {
            view = _show.View;
            if ((int)view.State == 2) view.State = 1;
        }
        catch (COMException) { }
        finally { Release(view); RestoreForeground(previousFocus); }
    }

    public void SetPaused(bool paused)
    {
        if (_show is null || !IsRunning) return;
        var previousFocus = CaptureForeground();
        dynamic view = _show.View;
        dynamic? slide = null, shapes = null;
        try
        {
            if (!paused && !_isPaused && (int)view.State != 2) return;
            slide = view.Slide;
            int slideId = (int)slide.SlideID;
            if (paused)
            {
                if (!_isPaused || _pausedMediaSlideId != slideId) _pausedMedia.Clear();
                _pausedMediaSlideId = slideId;
                _isPaused = true;
                shapes = slide.Shapes;
                for (int index = 1; index <= (int)shapes.Count; index++)
                {
                    dynamic shape = shapes[index];
                    dynamic? player = null;
                    try
                    {
                        if ((int)shape.Type != 16) continue; // msoMedia
                        int shapeId = (int)shape.Id;
                        player = view.Player(shapeId);
                        if ((int)player.State != 0) continue; // ppPlaying; leave stopped/not-ready media untouched.
                        player.Pause();
                        _pausedMedia.Add(shapeId);
                    }
                    finally { Release(player); Release(shape); }
                }
                view.State = 2; // ppSlideShowPaused does not reliably pause embedded media itself.
            }
            else
            {
                view.State = 1; // ppSlideShowRunning
                if (_isPaused && slideId == _pausedMediaSlideId)
                {
                    foreach (var shapeId in _pausedMedia)
                    {
                        dynamic player = view.Player(shapeId);
                        try
                        {
                            if ((int)player.State == 1) player.Play(); // Only media paused by this service.
                        }
                        finally { Release(player); }
                    }
                }
                _pausedMedia.Clear();
                _isPaused = false;
            }
        }
        finally
        {
            Release(shapes); Release(slide); Release(view);
            SuppressOwnedPauseToolbar();
            RestoreForeground(previousFocus);
        }
    }

    // Also called by the console's existing timer: Office may show the pause bar
    // later when a modal opens. Unattributed/global Office windows remain untouched.
    public void SuppressOwnedPauseToolbar()
    {
        if (_isPaused && IsRunning) _toolbarSuppressor?.HideAttributedToolbars();
    }

    public void Restart()
    {
        if (_show is null || !IsRunning) return;
        var previousFocus = CaptureForeground();
        dynamic view = _show.View;
        try
        {
            // Restart resets native builds and media; no paused player from the old slide may resume later.
            _pausedMedia.Clear();
            _isPaused = false;
            _lastSlideIndex = 1;
            view.GotoSlide(1, -1);
            view.State = 1;
        }
        finally { Release(view); RestoreForeground(previousFocus); }
    }
    public void GoToSlide(int index)
    {
        if (index < 1 || index > SlideCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (_show is null || !IsRunning) return;
        var previousFocus = CaptureForeground();
        dynamic view = _show.View;
        try
        {
            _pausedMedia.Clear(); _pausedMediaSlideId = 0;
            if (!_isPaused && (int)view.State == 2) view.State = 1;
            int current = ReadSlidePosition(view);
            int click = 0, count = 0;
            try { click = (int)view.GetClickIndex(); count = (int)view.GetClickCount(); }
            catch (COMException) { }
            // Advancing sequentially via Next preserves Morph and chained slide transitions.
            if (index == current + 1)
            {
                if (click < count)
                {
                    try { view.GotoClick(count); } catch (COMException) { }
                }
                view.Next();
            }
            else view.GotoSlide(index, -1);
            _lastSlideIndex = index;
            if (_isPaused) SetPaused(true);
        }
        finally { Release(view); RestoreForeground(previousFocus, replayAsync: false); }
    }
    public void ExportPreview(string path)
    {
        if (_presentation is null) return;
        dynamic? slides = null;
        dynamic? firstSlide = null;
        try
        {
            slides = _presentation.Slides;
            firstSlide = slides[1];
            firstSlide.Export(path, "PNG", 1280, 720);
        }
        finally
        {
            Release(firstSlide);
            Release(slides);
        }
    }

    private int ReadSlidePosition(dynamic view)
    {
        try
        {
            int position = (int)view.CurrentShowPosition;
            if (position > 0) { _lastSlideIndex = position; return position; }
            dynamic? slide = null;
            try
            {
                slide = view.Slide;
                int index = (int)slide.SlideIndex;
                if (index > 0) { _lastSlideIndex = index; return index; }
            }
            finally { Release(slide); }
        }
        catch (COMException) { }
        return _lastSlideIndex > 0 ? _lastSlideIndex : 1;
    }

    public void Dispose()
    {
        if (_countedLiveShow)
        {
            _countedLiveShow = false;
            Interlocked.Decrement(ref _activeLiveShows);
        }
        _toolbarSuppressor = null;
        _lastSlideIndex = 0;
        if (IsRunning) ShowWindow(Handle, 0);
        try
        {
            if (_show is not null)
            {
                dynamic? view = null;
                try { view = _show.View; view?.Exit(); }
                finally { Release(view); }
            }
        }
        catch (COMException) { }
        try { DisposeAudioChannels(); } catch (Exception error) when (error is COMException or AggregateException) { }
        try { if (_presentation is not null) { _presentation.Saved = -1; _presentation.Close(); } } catch (COMException) { }
        Release(_show); Release(_presentation); Release(_application);
        _show = _presentation = _application = null; Handle = IntPtr.Zero;
    }

    private static void Release(object? value) { if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
    private readonly record struct ForegroundSnapshot(IntPtr Window, uint InputTick);

    private static ForegroundSnapshot CaptureForeground()
    {
        var input = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref input) ? new ForegroundSnapshot(GetForegroundWindow(), input.Tick) : default;
    }

    private void RestoreForeground(ForegroundSnapshot snapshot, bool replayAsync = true)
    {
        var showHandle = Handle;
        if (showHandle == IntPtr.Zero || snapshot.Window == IntPtr.Zero) return;
        void RestoreIfOwned()
        {
            if (Handle != showHandle || !IsRunning || !IsWindow(snapshot.Window)) return;
            var input = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (!GetLastInputInfo(ref input) || input.Tick != snapshot.InputTick) return;
            var foreground = GetForegroundWindow();
            if (foreground == snapshot.Window) return;
            // PowerPoint may activate its native show or the Culto window hosting
            // it. Never override new physical input or another app's activation.
            if (foreground != showHandle && foreground != GetAncestor(showHandle, 2) && foreground != GetWindow(showHandle, 4)) return;
            SetForegroundWindow(snapshot.Window);
        }
        RestoreIfOwned();
        // Embedded media/start can activate asynchronously after the COM call returns;
        // skip the delayed replay during normal slide advances so in-flight GPU transitions
        // are not interrupted by redundant activation checks.
        if (replayAsync)
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RestoreIfOwned));
    }

    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { public uint Size, Tick; }
    private static Dictionary<IntPtr, string> TopLevelWindows()
    {
        var handles = new Dictionary<IntPtr, string>();
        EnumWindows((handle, _) =>
        {
            var title = new StringBuilder(1024); GetWindowText(handle, title, title.Capacity);
            handles.Add(handle, title.ToString());
            return true;
        }, IntPtr.Zero);
        return handles;
    }
    private static IntPtr FindOwnedShowWindow(Dictionary<IntPtr, string> before, string name)
    {
        var screens = new List<IntPtr>();
        var frames = new List<IntPtr>();
        EnumWindows((handle, _) =>
        {
            // Check lightweight window class name first before opening process handles for 100+ windows.
            var type = new StringBuilder(64);
            GetClassName(handle, type, type.Capacity);
            var className = type.ToString();
            var isScreen = className.Equals("screenClass", StringComparison.OrdinalIgnoreCase);
            var isFrame = !isScreen && className == "PPTFrameClass";
            if (!isScreen && !isFrame) return true;

            GetWindowThreadProcessId(handle, out var processId);
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)processId);
                if (!process.ProcessName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }

            var existed = before.TryGetValue(handle, out var previousTitle);
            if (isScreen && !existed)
            {
                screens.Add(handle);
            }
            else if (isFrame)
            {
                var title = new StringBuilder(1024); GetWindowText(handle, title, title.Capacity);
                if (title.ToString().Contains(name, StringComparison.OrdinalIgnoreCase)
                    && (!existed || !string.Equals(previousTitle, title.ToString(), StringComparison.Ordinal)))
                    frames.Add(handle);
            }
            return true;
        }, IntPtr.Zero);
        if (screens.Count == 1) return screens[0];
        return screens.Count == 0 && frames.Count == 1 ? frames[0] : IntPtr.Zero;
    }
    private delegate bool EnumWindowCallback(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr handle, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr handle, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int w, int h, uint flags);
}
