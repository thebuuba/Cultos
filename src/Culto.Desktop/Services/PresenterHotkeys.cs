using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;
using Culto.Core;
using Microsoft.Win32;

namespace Culto.Desktop.Services;

/// <summary>Captures a USB slide presenter's keyboard events globally on a dedicated Win32 hook thread so UI/COM work never causes Windows to drop the hook.</summary>
public sealed class PresenterHotkeys : IDisposable
{
    private const int NextId = 0x4351;
    private const int PreviousId = 0x4352;
    private const int WmHotkey = 0x0312;
    private const int WmQuit = 0x0012;
    private const uint WmReinstallHook = 0x8001;
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;

    private readonly HwndSource _source;
    private readonly Dispatcher _dispatcher;
    private readonly Action<int> _advance;
    private readonly Action? _blackout;
    private readonly Func<bool>? _shouldPassThrough;
    private readonly Func<uint, bool>? _shouldPassThroughKey;
    private readonly Func<bool>? _allowBlackoutKeys;
    private readonly LowLevelKeyboardProc _hookProc;
    private readonly object _keysLock = new();
    private readonly object _hookLifecycleLock = new();
    private readonly HashSet<uint> _pressedKeys = [];
    private Thread? _hookThread;
    private uint _hookThreadId;
    private nint _hook;
    private volatile bool _isEnabled;
    private volatile int _mode = (int)PresenterKeyMode.Auto;
    private volatile Action<uint>? _probeCallback;
    private volatile bool _disposed;
    private bool _systemEventsRegistered;

    public bool IsEnabled => _isEnabled;
    public bool IsProbing => _probeCallback is not null;
    public PresenterKeyMode Mode => (PresenterKeyMode)_mode;

    public PresenterHotkeys(
        nint handle,
        Action<int> advance,
        Action? blackout = null,
        Func<bool>? shouldPassThrough = null,
        Func<bool>? allowBlackoutKeys = null,
        Func<uint, bool>? shouldPassThroughKey = null)
    {
        _source = HwndSource.FromHwnd(handle) ?? throw new ArgumentException("La ventana del presentador no está disponible.", nameof(handle));
        _dispatcher = _source.Dispatcher;
        _advance = advance;
        _blackout = blackout;
        _shouldPassThrough = shouldPassThrough;
        _allowBlackoutKeys = allowBlackoutKeys;
        _shouldPassThroughKey = shouldPassThroughKey;
        _hookProc = HookCallback;
        _source.AddHook(HandleMessage);
        RegisterSystemEvents();
    }

    public bool TryEnable(bool useArrows, out string? error) =>
        TryEnable(useArrows ? PresenterKeyMode.HorizontalArrows : PresenterKeyMode.PageKeys, out error);

    public bool TryEnable(PresenterKeyMode mode, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        error = null;
        _mode = (int)mode;
        ClearPressedKeys();
        if (!EnsureHookInstalled(out error))
        {
            _isEnabled = false;
            return false;
        }
        _isEnabled = true;
        return true;
    }

    public void Disable()
    {
        _isEnabled = false;
        ClearPressedKeys();
        ReleaseHookIfUnused();
    }

    public bool TryStartProbe(Action<uint> onKeyDetected, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        error = null;
        _probeCallback = onKeyDetected;
        ClearPressedKeys();
        if (!EnsureHookInstalled(out error))
        {
            _probeCallback = null;
            return false;
        }
        return true;
    }

    public void StopProbe()
    {
        _probeCallback = null;
        ClearPressedKeys();
        ReleaseHookIfUnused();
    }

    /// <summary>Clears any stale key state and asks the dedicated hook thread to refresh its WH_KEYBOARD_LL handle.</summary>
    public void RefreshHook()
    {
        if (_disposed || (!_isEnabled && _probeCallback is null)) return;
        ClearPressedKeys();
        lock (_hookLifecycleLock)
        {
            if (_hookThread is { IsAlive: true } && _hookThreadId != 0)
            {
                PostThreadMessage(_hookThreadId, WmReinstallHook, 0, 0);
                return;
            }
        }
        EnsureHookInstalled(out _);
    }

    public bool ProcessVirtualKey(uint virtualKey, bool isKeyUp, bool hasModifier, bool asyncDispatch = false) =>
        ProcessVirtualKeyCore(virtualKey, isKeyUp, hasModifier, asyncDispatch, checkStaleKeyState: false);

    private bool ProcessVirtualKeyCore(uint virtualKey, bool isKeyUp, bool hasModifier, bool asyncDispatch, bool checkStaleKeyState)
    {
        if (isKeyUp)
        {
            lock (_keysLock) _pressedKeys.Remove(virtualKey);
            return false;
        }
        if (_probeCallback is { } probe)
        {
            if (!TryMarkKeyPressed(virtualKey, checkStaleKeyState)) return true;
            if (asyncDispatch) _dispatcher.BeginInvoke(DispatcherPriority.Send, () => probe(virtualKey));
            else probe(virtualKey);
            return true;
        }
        if (!_isEnabled || hasModifier) return false;
        if (_shouldPassThrough?.Invoke() == true || _shouldPassThroughKey?.Invoke(virtualKey) == true) return false;
        var allowBlackout = _blackout is not null && _allowBlackoutKeys?.Invoke() == true;
        var action = PresenterKeyMapping.Resolve(virtualKey, Mode, allowBlackout);
        if (action == PresenterAction.None) return false;
        if (!TryMarkKeyPressed(virtualKey, checkStaleKeyState)) return true;
        void Execute()
        {
            if (_disposed || !_isEnabled) return;
            switch (action)
            {
                case PresenterAction.Next: _advance(1); break;
                case PresenterAction.Previous: _advance(-1); break;
                case PresenterAction.Blackout: _blackout?.Invoke(); break;
            }
        }
        if (asyncDispatch) _dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(Execute));
        else Execute();
        return true;
    }

    private bool TryMarkKeyPressed(uint virtualKey, bool checkStaleKeyState)
    {
        lock (_keysLock)
        {
            if (_pressedKeys.Add(virtualKey)) return true;
            // In WH_KEYBOARD_LL, HookCallback runs before Windows updates GetAsyncKeyState for the
            // incoming KeyDown. If Windows reports the key was NOT already down, a previous KeyUp
            // was missed (e.g. elevated window or RF hiccup) — accept this press instead of eating it.
            if (checkStaleKeyState && (GetAsyncKeyState((int)virtualKey) & 0x8000) == 0)
                return true;
            return false;
        }
    }

    private void ClearPressedKeys()
    {
        lock (_keysLock) _pressedKeys.Clear();
    }

    private bool EnsureHookInstalled(out string? error)
    {
        error = null;
        lock (_hookLifecycleLock)
        {
            if (_hookThread is { IsAlive: true } && _hook != 0) return true;
            StopHookThreadLocked();

            using var ready = new ManualResetEventSlim(false);
            string? installError = null;
            bool installed = false;

            var thread = new Thread(() =>
            {
                // Force creation of this thread's Win32 message queue before signaling ready.
                PeekMessage(out _, 0, 0, 0, 0);
                _hookThreadId = GetCurrentThreadId();
                var module = GetModuleHandle(null);
                var handle = SetWindowsHookEx(WhKeyboardLl, _hookProc, module, 0);
                if (handle == 0)
                {
                    installError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    _hookThreadId = 0;
                    ready.Set();
                    return;
                }

                _hook = handle;
                installed = true;
                ready.Set();

                try
                {
                    while (GetMessage(out var msg, 0, 0, 0) > 0)
                    {
                        if (msg.Message == WmReinstallHook)
                        {
                            var previous = _hook;
                            if (previous != 0)
                            {
                                UnhookWindowsHookEx(previous);
                                _hook = 0;
                            }
                            var refreshed = SetWindowsHookEx(WhKeyboardLl, _hookProc, module, 0);
                            if (refreshed != 0) _hook = refreshed;
                            continue;
                        }
                        TranslateMessage(ref msg);
                        DispatchMessage(ref msg);
                    }
                }
                finally
                {
                    var current = _hook;
                    _hook = 0;
                    _hookThreadId = 0;
                    if (current != 0) UnhookWindowsHookEx(current);
                }
            })
            {
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
                Name = "Luxon USB Presenter Hook"
            };

            thread.Start();
            if (!ready.Wait(TimeSpan.FromSeconds(3)))
            {
                error = "Tiempo de espera agotado al iniciar el gancho del presentador USB.";
                return false;
            }
            if (!installed)
            {
                error = installError ?? "No se pudo instalar el gancho global de teclado.";
                return false;
            }
            _hookThread = thread;
            return true;
        }
    }

    private void ReleaseHookIfUnused()
    {
        if (_isEnabled || _probeCallback is not null) return;
        lock (_hookLifecycleLock)
        {
            if (_isEnabled || _probeCallback is not null) return;
            StopHookThreadLocked();
        }
    }

    private void StopHookThreadLocked()
    {
        var thread = _hookThread;
        var threadId = _hookThreadId;
        _hookThread = null;
        if (threadId != 0) PostThreadMessage(threadId, WmQuit, 0, 0);
        if (thread is { IsAlive: true } && thread != Thread.CurrentThread)
            thread.Join(500);
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (_isEnabled || _probeCallback is not null))
        {
            int message = (int)wParam;
            bool isDown = message is WmKeyDown or WmSysKeyDown;
            bool isUp = message is WmKeyUp or WmSysKeyUp;
            if (isDown || isUp)
            {
                var info = Marshal.PtrToStructure<KeyboardHookStruct>(lParam);
                bool hasModifier = isDown && IsModifierPressed();
                if (ProcessVirtualKeyCore(info.VkCode, isUp, hasModifier, asyncDispatch: true, checkStaleKeyState: true))
                    return 1;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private static bool IsModifierPressed() =>
        (GetAsyncKeyState(0x11) & 0x8000) != 0 // VK_CONTROL
        || (GetAsyncKeyState(0x12) & 0x8000) != 0 // VK_MENU (Alt)
        || (GetAsyncKeyState(0x5B) & 0x8000) != 0 // VK_LWIN
        || (GetAsyncKeyState(0x5C) & 0x8000) != 0; // VK_RWIN

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (!_isEnabled || message != WmHotkey) return 0;
        var key = (uint)((long)lParam >> 16) & 0xffff;
        var action = PresenterKeyMapping.Resolve(key, Mode, allowBlackoutKeys: false);
        var direction = (int)wParam == NextId && action == PresenterAction.Next ? 1
            : (int)wParam == PreviousId && action == PresenterAction.Previous ? -1 : 0;
        if (direction == 0) return 0;
        handled = true;
        _advance(direction);
        return 0;
    }

    private void RegisterSystemEvents()
    {
        if (_systemEventsRegistered) return;
        try
        {
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            _systemEventsRegistered = true;
        }
        catch { }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            RefreshHook();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            RefreshHook();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _isEnabled = false;
        _probeCallback = null;
        ClearPressedKeys();
        if (_systemEventsRegistered)
        {
            try
            {
                SystemEvents.SessionSwitch -= OnSessionSwitch;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            }
            catch { }
            _systemEventsRegistered = false;
        }
        lock (_hookLifecycleLock) StopHookThreadLocked();
        _source.RemoveHook(HandleMessage);
    }

    private delegate nint LowLevelKeyboardProc(int code, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Msg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int code, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Win32Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out Win32Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref Win32Msg lpMsg);

    [DllImport("user32.dll")]
    private static extern nint DispatchMessage(ref Win32Msg lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, nint wParam, nint lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandle(string? moduleName);
}
