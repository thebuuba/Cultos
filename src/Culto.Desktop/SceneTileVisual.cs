using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Culto.Desktop.Services;

namespace Culto.Desktop;

public static class SceneTileVisual
{
    public static Brush Background(string color) => new SolidColorBrush(ParseColor(color));
    public static Brush Ink(string color)
    {
        var value = ParseColor(color);
        double Linear(byte channel) { var c = channel / 255d; return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        return .2126 * Linear(value.R) + .7152 * Linear(value.G) + .0722 * Linear(value.B) > .179
            ? new SolidColorBrush(Color.FromRgb(24, 35, 47)) : Brushes.White;
    }
    private static Color ParseColor(string color)
    {
        try { return (Color)ColorConverter.ConvertFromString(color); }
        catch { return Color.FromRgb(35, 42, 52); }
    }
    public static FrameworkElement Content(SceneTile scene)
    {
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition());
        var kind = scene.Cue?.Kind.ToString().ToLowerInvariant() ?? scene.Action;
        var customArtwork = SceneArtwork.Decode(scene.ImageData);
        var image = new Image { Source = customArtwork ?? (ImageSource)Artwork(kind),
            MaxWidth = customArtwork is not null ? 64 : 42, MaxHeight = customArtwork is not null ? 64 : 42,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(image);
        if (!string.IsNullOrWhiteSpace(scene.Label))
        {
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = scene.Label, FontSize = 11, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
                MaxHeight = 28, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            Grid.SetRow(label, 1); panel.Children.Add(label);
        }
        return panel;
    }

    private static DrawingImage Artwork(string kind)
    {
        var group = new DrawingGroup();
        using (var drawing = group.Open())
        {
            Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            void Shape(string data, string? fill, string? stroke = null, double width = 2) =>
                drawing.DrawGeometry(fill is null ? null : Brush(fill), stroke is null ? null : new Pen(Brush(stroke), width)
                    { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(data));
            void Box(double x, double y, double w, double h, string color, double radius = 0) =>
                drawing.DrawRoundedRectangle(Brush(color), null, new Rect(x, y, w, h), radius, radius);
            void Circle(double x, double y, double radius, string color) => drawing.DrawEllipse(Brush(color), null, new Point(x, y), radius, radius);
            drawing.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 64, 64));
            switch (kind)
            {
                case "blackout":
                    Box(8, 12, 48, 34, "#171B22", 6);
                    drawing.DrawRoundedRectangle(null, new Pen(Brush("#64748B"), 2.6), new Rect(8, 12, 48, 34), 6, 6);
                    Shape("M22 54 L42 54 M32 46 L32 54 M16 18 L48 40", null, "#94A3B8", 2.8);
                    break;
                case "logo":
                    Shape("M3 55 Q17 47 30 53 L30 61 Q16 55 3 61 Z M34 53 Q47 47 61 55 L61 61 Q47 55 34 61 Z", "#24B27E");
                    Shape("M31 49 C16 41 28 30 36 20 C43 12 43 7 42 2 C53 17 38 28 31 36 C24 44 29 47 31 49 Z", "#F6AC00");
                    Shape("M35 46 C26 40 38 32 43 26 C49 20 51 16 51 12 C57 27 42 32 38 40 C36 44 38 47 40 49 Z", "#F6AC00");
                    Shape("M29 43 C17 36 26 27 30 23 C34 18 35 15 35 11 C43 23 27 29 26 36 C25 39 27 41 29 43 Z", "#FFC226");
                    Shape("M32 50 L32 62", null, "#FFFFFF", 2); break;
                case "logos-variados":
                    drawing.DrawEllipse(Brush("#FAF6EC"), null, new Point(32, 32), 27, 19);
                    Shape("M32,15 A24,16 0 0 0 32,49 Z", "#3CB4E5");
                    Shape("M32,15 A24,16 0 0 1 32,49 Z", "#FFCD00");
                    Shape("M32,15 L32,49 M24,23 L40,23", null, "#1D1D1B", 3.2);
                    drawing.DrawEllipse(null, new Pen(Brush("#1D1D1B"), 2.2), new Point(32, 32), 24, 16);
                    break;
                case "video":
                    Box(6, 12, 52, 40, "#F59E0B", 10);
                    Shape("M26 22 L44 32 L26 42 Z", "#171B22"); break;
                case "youtube": case "windowcapture":
                    Box(4, 12, 56, 40, "#E11D48", 11);
                    Shape("M26 21 L44 32 L26 43 Z", "#FFFFFF"); break;
                case "bible":
                    Box(12, 4, 43, 55, "#B4653F", 4); Box(9, 4, 5, 55, "#CE845C", 2);
                    Box(16, 5, 2, 51, "#F4D6AC"); Box(19, 57, 34, 3, "#FFF1D5", 1);
                    Shape("M22 57 L22 64 L26 61 L30 64 L30 57 Z", "#38D399");
                    Shape("M35 14 L35 34 M28 21 L42 21", null, "#FCE8C8", 3); break;
                case "image":
                    Box(6, 10, 52, 44, "#2B4C73", 8);
                    drawing.DrawRoundedRectangle(null, new Pen(Brush("#60A5FA"), 2.4), new Rect(6, 10, 52, 44), 8, 8);
                    Circle(21, 24, 4.5, "#FCD34D");
                    Shape("M10 48 L26 32 L36 42 L44 34 L54 48 Z", "#60A5FA"); break;
                case "powerpoint":
                    Circle(38, 30, 24, "#F97316"); Shape("M38 6 A24 24 0 0 1 62 30 L38 30 Z", "#FDBA74");
                    Shape("M38 30 L62 30 A24 24 0 0 1 38 54 Z", "#EA580C");
                    Box(4, 17, 33, 35, "#C2410C", 5);
                    Shape("M14 43 L14 26 L22 26 Q28 26 28 32 Q28 37 22 37 L15 37", null, "#FFFFFF", 3.6); break;
                case "browser": case "browsersource":
                    Circle(32, 32, 27, "#2563EB");
                    drawing.DrawEllipse(null, new Pen(Brush("#FFFFFF"), 2.4), new Point(32, 32), 23, 23);
                    Shape("M9 32 L55 32 M13 20 L51 20 M13 44 L51 44 M32 9 C16 20 16 44 32 55 C48 44 48 20 32 9 Z", null, "#FFFFFF", 2); break;
                case "audio":
                    Circle(32, 32, 27, "#24B27E");
                    Shape("M26 44 L26 17 L48 12 L48 38 M26 25 L48 20", null, "#FFFFFF", 4);
                    drawing.DrawEllipse(Brushes.White, null, new Point(20, 45), 6.5, 4.8);
                    drawing.DrawEllipse(Brushes.White, null, new Point(42, 39), 6.5, 4.8); break;
                case "scene":
                    Box(6, 8, 36, 36, "#3B82F6", 6); Box(22, 22, 36, 34, "#F59E0B", 6);
                    Box(12, 14, 21, 4, "#FFFFFF", 2); Box(28, 29, 21, 4, "#FFFFFF", 2); break;
                default:
                    Box(12, 5, 40, 54, "#303947", 6); Box(12, 5, 6, 54, "#3B82F6", 2);
                    Shape("M25 20 L44 20 M25 29 L44 29 M25 38 L44 38 M25 47 L37 47", null, "#CBD5E1", 3); break;
            }
        }
        group.Freeze(); var result = new DrawingImage(group); result.Freeze(); return result;
    }
}
