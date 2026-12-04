using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Culto.Core;

namespace Culto.Desktop.Services;

/// <summary>Captures a USB slide presenter's keyboard events globally without changing focus or conflicting with RegisterHotKey.</summary>
public sealed class PresenterHotkeys : IDisposable
{
    private const int NextId = 0x4351;
    private const int PreviousId = 0x4352;
    private const int WmHotkey = 0x0312;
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
    private readonly HashSet<uint> _pressedKeys = [];
    private nint _hook;
    private Action<uint>? _probeCallback;
    private bool _disposed;

    public bool IsEnabled { get; private set; }
    public bool IsProbing => _probeCallback is not null;
    public PresenterKeyMode Mode { get; private set; } = PresenterKeyMode.Auto;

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
    }

    public bool TryEnable(bool useArrows, out string? error) =>
        TryEnable(useArrows ? PresenterKeyMode.HorizontalArrows : PresenterKeyMode.PageKeys, out error);

    public bool TryEnable(PresenterKeyMode mode, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        error = null;
        Mode = mode;
        _pressedKeys.Clear();
        if (!EnsureHookInstalled(out error))
        {
            IsEnabled = false;
            return false;
        }
        IsEnabled = true;
        return true;
    }

    public void Disable()
    {
        IsEnabled = false;
        _pressedKeys.Clear();
        ReleaseHookIfUnused();
    }

    public bool TryStartProbe(Action<uint> onKeyDetected, out string? error)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        error = null;
        _probeCallback = onKeyDetected;
        _pressedKeys.Clear();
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
        _pressedKeys.Clear();
        ReleaseHookIfUnused();
    }

    public bool ProcessVirtualKey(uint virtualKey, bool isKeyUp, bool hasModifier, bool asyncDispatch = false)
    {
        if (isKeyUp)
        {
            _pressedKeys.Remove(virtualKey);
            return false;
        }
        if (_probeCallback is { } probe)
        {
            if (!_pressedKeys.Add(virtualKey)) return true;
            if (asyncDispatch) _dispatcher.BeginInvoke(DispatcherPriority.Send, () => probe(virtualKey));
            else probe(virtualKey);
            return true;
        }
        if (!IsEnabled || hasModifier) return false;
        if (_shouldPassThrough?.Invoke() == true || _shouldPassThroughKey?.Invoke(virtualKey) == true) return false;
        var allowBlackout = _blackout is not null && _allowBlackoutKeys?.Invoke() == true;
        var action = PresenterKeyMapping.Resolve(virtualKey, Mode, allowBlackout);
        if (action == PresenterAction.None) return false;
        if (!_pressedKeys.Add(virtualKey)) return true;
        void Execute()
        {
            if (_disposed || !IsEnabled) return;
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

    private bool EnsureHookInstalled(out string? error)
    {
        error = null;
        if (_hook != 0) return true;
        using var process = Process.GetCurrentProcess();
        var module = GetModuleHandle(process.MainModule?.ModuleName);
        _hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, module, 0);
        if (_hook != 0) return true;
        error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
        return false;
    }

    private void ReleaseHookIfUnused()
    {
        if (IsEnabled || _probeCallback is not null || _hook == 0) return;
        UnhookWindowsHookEx(_hook);
        _hook = 0;
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code >= 0 && (IsEnabled || _probeCallback is not null))
        {
            int message = (int)wParam;
            bool isDown = message is WmKeyDown or WmSysKeyDown;
            bool isUp = message is WmKeyUp or WmSysKeyUp;
            if (isDown || isUp)
            {
                var info = Marshal.PtrToStructure<KeyboardHookStruct>(lParam);
                bool hasModifier = isDown && IsModifierPressed();
                if (ProcessVirtualKey(info.VkCode, isUp, hasModifier, asyncDispatch: true))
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
        if (!IsEnabled || message != WmHotkey) return 0;
        var key = (uint)((long)lParam >> 16) & 0xffff;
        var action = PresenterKeyMapping.Resolve(key, Mode, allowBlackoutKeys: false);
        var direction = (int)wParam == NextId && action == PresenterAction.Next ? 1
            : (int)wParam == PreviousId && action == PresenterAction.Previous ? -1 : 0;
        if (direction == 0) return 0;
        handled = true;
        _advance(direction);
        return 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        IsEnabled = false;
        _probeCallback = null;
        _pressedKeys.Clear();
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
        _source.RemoveHook(HandleMessage);
        _disposed = true;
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int code, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandle(string? moduleName);
}
