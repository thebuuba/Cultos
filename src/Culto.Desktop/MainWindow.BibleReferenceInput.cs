using System.Windows.Input;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private void InitializeBibleReferenceInput()
    {
        BibleQuery.PreviewKeyDown += BibleReferenceKeyDown;
    }

    // After projecting with Enter, allow replacing the book using the keyboard.
    // Mouse selection and Ctrl+F retain normal full-query editing.
    private bool SelectBibleQueryBook()
    {
        if (!BibleReferenceInput.TryParse(BibleQuery.Text, out var reference)) return false;
        var book = reference.Segments[0];
        BibleQuery.Select(book.Start, book.Length);
        return true;
    }

    private void BibleReferenceKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Tab || (Keyboard.Modifiers & ~ModifierKeys.Shift) != ModifierKeys.None
            || !BibleReferenceInput.TryParse(BibleQuery.Text, out var reference)) return;
        var current = reference.SegmentAt(BibleQuery.SelectionStart);
        var index = reference.Segments.ToList().FindIndex(segment => segment.Part == current.Part);
        var next = index + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
        // At either end, allow WPF's normal Tab traversal to leave the editor.
        if (next < 0 || next >= reference.Segments.Count) return;
        var segment = reference.Segments[next];
        BibleQuery.Select(segment.Start, segment.Length);
        e.Handled = true;
    }
}
