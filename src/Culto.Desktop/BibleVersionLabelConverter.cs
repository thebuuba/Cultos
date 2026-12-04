using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Data;

namespace Culto.Desktop;

public sealed class BibleVersionLabelConverter : IValueConverter
{
    public static string ShortName(string? name)
    {
        var text = name ?? "";
        var abbreviation = Regex.Match(text, @"\(([^()]+)\)\s*$");
        if (abbreviation.Success) return abbreviation.Groups[1].Value;
        return text switch
        {
            "Biblica® Open Nueva Biblia Viva 2008" => "NBV",
            "Valera 1602 Purificada" => "RV1602P",
            _ => text
        };
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        ShortName(value as string);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
