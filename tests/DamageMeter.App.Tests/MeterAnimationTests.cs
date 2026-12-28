using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using DamageMeter.App;
using Xunit;

namespace DamageMeter.App.Tests;

public class MeterAnimationTests
{
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0.35, 0.35)]
    [InlineData(2, 1)]
    public void ValueAndTrailUseTheSameClampedTargetButTheTrailTakesLonger(double value, double expected)
    {
        var leading = MeterAnimation.Level(value);
        var trail = MeterAnimation.Trail(value);
        Assert.Equal(expected, leading.To);
        Assert.Equal(expected, trail.To);
        Assert.True(leading.Duration.TimeSpan > TimeSpan.Zero);
        Assert.True(trail.Duration.TimeSpan > leading.Duration.TimeSpan);
    }

    [Fact]
    public void EventPulseFadesBackToRest()
    {
        var pulse = MeterAnimation.Pulse();
        Assert.Equal(1d, pulse.From);
        Assert.Equal(0d, pulse.To);
        Assert.True(pulse.Duration.TimeSpan > TimeSpan.Zero);
    }

    [Fact]
    public void MeterCanPrepareItsSavedPositionBeforeItIsShown()
    {
        RunOnSta(() =>
        {
            var meter = new MeterWindow
            {
                Left = SystemParameters.WorkArea.Left + 40,
                Top = SystemParameters.WorkArea.Top + 40
            };
            try
            {
                new WindowInteropHelper(meter).EnsureHandle();
                Assert.False(meter.IsVisible);
                Assert.True(meter.HasVisibleMonitorArea());
                meter.Left = -10000;
                meter.Top = -10000;
                Assert.False(meter.HasVisibleMonitorArea());
                meter.Show();
                Assert.True(meter.IsVisible);
                meter.Hide();
                Assert.False(meter.IsVisible);
                meter.Show();
                Assert.True(meter.IsVisible);
            }
            finally { meter.Close(); }
        });
    }

    [Fact]
    public void MetersWithEqualInputsRenderTheSameAndClearTheirPreviousValue()
    {
        RunOnSta(() =>
        {
            var first = new SegmentedMeter { Width = 46, Height = 136, HasValue = true };
            var second = new SegmentedMeter { Width = 46, Height = 136, HasValue = true };
            static Window CreateWindow(SegmentedMeter meter, double left) => new()
            {
                Width = 46, Height = 136, Left = left, Top = -10000,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Content = meter
            };
            var firstWindow = CreateWindow(first, -10000);
            var secondWindow = CreateWindow(second, -9900);
            try
            {
                firstWindow.Show();
                secondWindow.Show();
                first.Level = second.Level = 1;
                Pump(TimeSpan.FromMilliseconds(900));
                byte firstHigh = SegmentRed(first, 12);
                byte secondHigh = SegmentRed(second, 12);
                Assert.True(firstHigh > 100);
                Assert.InRange(Math.Abs(firstHigh - secondHigh), 0, 2);

                first.Level = second.Level = 0.25;
                Pump(TimeSpan.FromMilliseconds(900));
                byte firstLow = SegmentRed(first, 12);
                byte secondLow = SegmentRed(second, 12);
                Assert.True(firstLow < firstHigh);
                Assert.InRange(Math.Abs(firstLow - secondLow), 0, 2);

                first.Level = second.Level = 1;
                Pump(TimeSpan.FromMilliseconds(100));
                first.HasValue = second.HasValue = false;
                Pump(TimeSpan.FromMilliseconds(50));
                Assert.Equal(firstLow, SegmentRed(first, 12));
                Assert.Equal(secondLow, SegmentRed(second, 12));
            }
            finally { firstWindow.Close(); secondWindow.Close(); }
        });
    }

    private static byte SegmentRed(SegmentedMeter meter, int segment)
    {
        int width = (int)Math.Ceiling(meter.ActualWidth), height = (int)Math.Ceiling(meter.ActualHeight);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(meter);
        var pixel = new byte[4];
        double segmentHeight = (meter.ActualHeight - 6 - 1.5 * 19) / 20;
        int x = (int)(meter.ActualWidth / 2);
        int y = (int)(meter.ActualHeight - 3 - segmentHeight / 2 - segment * (segmentHeight + 1.5));
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[2];
    }

    private static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "WPF animation test timed out.");
        failure?.Throw();
    }
}
