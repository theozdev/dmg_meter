using System.Windows.Media.Animation;

namespace DamageMeter.App;

/// <summary>Creates the shared animation timelines for a normalized meter value.</summary>
internal static class MeterAnimation
{
    public static DoubleAnimation Level(double value) => Transition(value, TimeSpan.FromMilliseconds(220));
    public static DoubleAnimation Trail(double value) => Transition(value, TimeSpan.FromMilliseconds(650));
    public static DoubleAnimation Pulse() => new(1, 0, TimeSpan.FromMilliseconds(350));

    private static DoubleAnimation Transition(double value, TimeSpan duration) =>
        new(Math.Clamp(value, 0, 1), duration)
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
        };
}
