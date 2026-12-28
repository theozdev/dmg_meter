using System.Windows.Media;

namespace DamageMeter.App;

internal static class MeterPalette
{
    public static readonly Brush Neutral = MakeBrush(Color.FromRgb(238, 243, 241));
    public static readonly Brush Miss = MakeBrush(Color.FromRgb(229, 140, 129));

    public static Brush Gradient(double level)
    {
        var low = Color.FromRgb(103, 189, 141);
        var middle = Color.FromRgb(213, 192, 105);
        var high = Color.FromRgb(207, 100, 91);
        var position = Math.Clamp(level, 0, 1);
        var from = position <= 0.5 ? low : middle;
        var to = position <= 0.5 ? middle : high;
        var amount = position <= 0.5 ? position * 2 : (position - 0.5) * 2;
        static byte Mix(byte start, byte end, double amount) => (byte)Math.Round(start + (end - start) * amount);
        return MakeBrush(Color.FromRgb(Mix(from.R, to.R, amount), Mix(from.G, to.G, amount), Mix(from.B, to.B, amount)));
    }

    private static Brush MakeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
