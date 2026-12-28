using System.Globalization;
using System.Windows.Data;

namespace DamageMeter.App;

/// <summary>Colors the hit text without affecting the independently scaled DPS bar.</summary>
public sealed class HitColorConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[1] is not bool active || !active) return MeterPalette.Neutral;
        if (values[2] is true) return MeterPalette.Miss;
        if (values[3] is true || values[0] is not double level) return MeterPalette.Neutral;
        return MeterPalette.Gradient(level);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
