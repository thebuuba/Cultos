using System.Windows.Controls;
using System.Windows.Input;
using Culto.Core;

namespace Culto.Desktop;

public partial class MainWindow
{
    private void InitializeBibleReferenceInput()
    {
        BibleQuery.PreviewKeyDown += BibleReferenceKeyDown;
        BibleBookPicker.PreviewKeyDown += BibleReferenceKeyDown;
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
        var tab = e.Key == Key.Tab;
        if (e.Handled || (!tab && e.Key is not (Key.Left or Key.Right))
            || (tab ? Keyboard.Modifiers & ~ModifierKeys.Shift : Keyboard.Modifiers) != ModifierKeys.None) return;
        var bookPicker = ReferenceEquals(sender, BibleBookPicker);
        if (bookPicker && tab) return;
        var editor = bookPicker
            ? BibleBookPicker.Template.FindName("PART_EditableTextBox", BibleBookPicker) as TextBox
            : BibleQuery;
        if (editor is null || !BibleReferenceInput.TryParse(editor.Text, out var reference)) return;
        var current = reference.SegmentAt(editor.SelectionStart);
        // Arrows keep ordinary character editing unless a complete field is
        // selected or Right is accepting a book/completing the last field.
        var selectedField = editor.SelectionStart == current.Start && editor.SelectionLength == current.Length;
        var atEnd = editor.SelectionStart + editor.SelectionLength == editor.Text.Length;
        var acceptingBook = bookPicker && reference.Segments.Count == 1 && atEnd;
        if (!tab && !selectedField && !(e.Key == Key.Right && atEnd && (editor.SelectionLength == 0 || acceptingBook))) return;
        var index = reference.Segments.ToList().FindIndex(segment => segment.Part == current.Part);
        var next = index + (e.Key == Key.Left || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
        if (e.Key == Key.Right && next == reference.Segments.Count && current.Part != BibleReferencePart.Verses)
        {
            if (editor.Text.Length == current.End) editor.AppendText(current.Part == BibleReferencePart.Book ? " " : ":");
            if (bookPicker) BibleBookPicker.IsDropDownOpen = false;
            editor.Select(editor.Text.Length, 0);
            e.Handled = true;
            return;
        }
        // At either end, allow WPF's normal Tab traversal to leave the editor.
        if (next < 0 || next >= reference.Segments.Count) return;
        var segment = reference.Segments[next];
        editor.Select(segment.Start, segment.Length);
        e.Handled = true;
    }
}
