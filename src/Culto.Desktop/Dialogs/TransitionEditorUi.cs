using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Culto.Desktop.Dialogs;

internal static class TransitionEditorUi
{
    public static readonly Brush CanvasBg = Brush("#171B22"), SidebarBg = Brush("#1D232C"), PanelBg = Brush("#232A34"),
        InputBg = Brush("#1B222D"), RaisedBg = Brush("#303947"), HoverBg = Brush("#364254"), LineBorder = Brush("#3B4655"),
        Primary = Brush("#0D73E8"), PrimaryText = Brush("#75B7FF"), TextInk = Brush("#F5F7FC"),
        Jade = Brush("#24B27E"), JadeText = Brush("#38D399"), Violet = Brush("#A78BFA"), Cyan = Brush("#38BDF8"), Muted = Brush("#BBC5D3");
    public static SolidColorBrush Brush(string color) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush; }
    public static TextBlock Text(string text, double size = 13, Brush? color = null, bool bold = false) => new()
    { Text = text, FontSize = size, Foreground = color ?? TextInk, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static Border Card(UIElement child, double padding = 18) => new()
    { Child = child, Background = PanelBg, BorderBrush = LineBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(padding) };
    public static Button Button(string title, string name, Action action, bool primary = false)
    {
        var button = new Button { Content = title, Name = name };
        button.SetResourceReference(FrameworkElement.StyleProperty, "EditorButton");
        if (primary) { button.Background = Primary; button.BorderBrush = Primary; button.Foreground = Brushes.White; button.FontWeight = FontWeights.SemiBold; }
        button.Click += (_, _) => action(); return button;
    }
}
