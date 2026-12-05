using System.Runtime.InteropServices;
using System.Windows.Interop;
using Culto.Core;
using Culto.Desktop;
using Culto.Desktop.Services;

internal static partial class Program
{
    private static void RunPresenterHotkeysTests(MainWindow window)
    {
        Call(window, "DisposePresenterHotkeys");
        var handle = new WindowInteropHelper(window).Handle;
        const int nextId = 0x4351;
        const int previousId = 0x4352;
        var directions = new List<int>();
        var blackouts = 0;
        var passThrough = false;
        var allowBlackout = false;
        using var presenter = new PresenterHotkeys(handle, directions.Add, () => blackouts++, () => passThrough, () => allowBlackout);
        try
        {
            Test("Presenter auto mode handles Page, horizontal/vertical arrows, blackout, repeats and modifiers without stealing focus", () =>
            {
                Check(presenter.TryEnable(PresenterKeyMode.Auto, out var error), error ?? "Could not enable auto presenter");
                var foreground = PresenterGetForegroundWindow();
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, false, false), "Auto mode ignored PageDown");
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, false, false), "Auto mode did not swallow key repeat");
                Check(directions.Count == 1, "Key repeat advanced twice");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageUp, false, false), "Auto mode ignored PageUp");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageUp, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkRight, false, false), "Auto mode ignored Right arrow");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkRight, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkLeft, false, false), "Auto mode ignored Left arrow");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkLeft, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkDown, false, false), "Auto mode ignored Down arrow");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkDown, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkUp, false, false), "Auto mode ignored Up arrow");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkUp, true, false);
                Check(directions.SequenceEqual(new[] { 1, -1, 1, -1, 1, -1 }), "Auto mode direction mapping is incorrect");
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkRight, false, hasModifier: true), "Modifier chord was hijacked");
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkB, false, false), "Blackout key was captured outside PowerPoint context");
                allowBlackout = true;
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkB, false, false), "Blackout key B was ignored");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkB, true, false);
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkPeriod, false, false), "Blackout key Period was ignored");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkPeriod, true, false);
                Check(blackouts == 2, "Blackout callback count mismatch");
                passThrough = true;
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkRight, false, false), "Typing pass-through still hijacked arrow key");
                passThrough = false;
                allowBlackout = false;
                Check(PresenterGetForegroundWindow() == foreground, "Presenter changed the foreground window");
                presenter.Disable();
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, false, false), "Disabled presenter handled a key");
            });

            Test("Presenter single-pair modes filter unrelated keys and preserve WM_HOTKEY compatibility", () =>
            {
                directions.Clear();
                Check(presenter.TryEnable(true, out var error), error ?? "Could not enable arrow presenter");
                PresenterSendMessage(handle, 0x0312, nextId, 0x22 << 16);
                PresenterSendMessage(handle, 0x0312, nextId, 0x27 << 16);
                PresenterSendMessage(handle, 0x0312, previousId, 0x25 << 16);
                Check(directions.SequenceEqual(new[] { 1, -1 }), "Arrow mode accepted a stale PageDown message or lost arrow navigation");
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkDown, false, false), "Horizontal arrow mode accepted Down arrow");
                Check(presenter.TryEnable(PresenterKeyMode.VerticalArrows, out error), error ?? "Could not enable vertical arrows");
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkDown, false, false), "Vertical mode ignored Down arrow");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkDown, true, false);
                Check(!presenter.ProcessVirtualKey(PresenterKeyMapping.VkRight, false, false), "Vertical mode accepted Right arrow");
                presenter.Disable();
            });

            Test("Presenter probe mode reports detected USB keys without advancing slides", () =>
            {
                directions.Clear();
                var detected = new List<uint>();
                Check(presenter.TryStartProbe(detected.Add, out var error), error ?? "Could not start presenter probe");
                Check(presenter.IsProbing, "Probe flag not active");
                Check(presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, false, false), "Probe did not capture key");
                presenter.ProcessVirtualKey(PresenterKeyMapping.VkPageDown, true, false);
                Check(detected.SequenceEqual(new[] { PresenterKeyMapping.VkPageDown }), "Probe did not report detected key");
                Check(directions.Count == 0, "Probe mode unexpectedly advanced slides");
                presenter.StopProbe();
                Check(!presenter.IsProbing, "Probe did not stop");
            });

            Test("Active console arrow keys pass through to Bible list instead of advancing live output", () =>
            {
                window.Activate();
                PumpFor(50);
                var bibleList = (System.Windows.Controls.ListBox)window.FindName("BibleResults");
                bibleList.Focus();
                PumpFor(30);
                Check((bool)Call(window, "ShouldPassThroughPresenterKey", PresenterKeyMapping.VkDown)!,
                    "Down arrow was hijacked instead of passing through to Bible list");
                Check((bool)Call(window, "ShouldPassThroughPresenterKey", PresenterKeyMapping.VkUp)!,
                    "Up arrow was hijacked instead of passing through to Bible list");
            });

            Test("Background arrow and page keys pass through to other apps when PowerPoint is not live", () =>
            {
                Check(!(bool)Call(window, "IsPowerPointControllable")!, "PowerPoint should not be live during idle check");
                foreach (var vk in new[] { PresenterKeyMapping.VkLeft, PresenterKeyMapping.VkRight, PresenterKeyMapping.VkUp, PresenterKeyMapping.VkDown })
                    Check((bool)Call(window, "ShouldPassThroughPresenterKey", vk)!, $"Arrow key 0x{vk:X} was blocked when PowerPoint is not live");
            });
        }
        finally
        {
            presenter.Dispose();
            Call(window, "SetupPresenterHotkeys");
        }
    }

    [DllImport("user32.dll", EntryPoint = "RegisterHotKey", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PresenterRegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll", EntryPoint = "UnregisterHotKey")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PresenterUnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint PresenterSendMessage(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern nint PresenterGetForegroundWindow();
}
