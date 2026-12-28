using DamageMeter.App;
using Xunit;

namespace DamageMeter.Core.Tests;

public class RightHoldGestureTests
{
    [Fact]
    public void ReservesOnlyPressesThatBeginOverTheEnabledMeter()
    {
        var reservation = new RightButtonReservation();
        var bounds = new PixelRect(-100, 10, 0, 170);
        Assert.False(reservation.Press(false, bounds, new(-50, 50)));
        Assert.False(reservation.Release());
        Assert.False(reservation.Press(true, bounds, new(0, 50)));
        Assert.False(reservation.Release());
        Assert.True(reservation.Press(true, bounds, new(-50, 50)));
        Assert.True(reservation.Release());
        Assert.False(reservation.Release());
    }

    [Fact]
    public void ReservedPressStaysReservedUntilReleaseEvenIfMeterIsDisabledOrMoved()
    {
        var reservation = new RightButtonReservation();
        var bounds = new PixelRect(0, 0, 100, 100);
        Assert.True(reservation.Press(true, bounds, new(50, 50)));
        Assert.True(reservation.Press(false, default, new(500, 500)));
        Assert.True(reservation.Release());
        Assert.False(reservation.Press(false, bounds, new(50, 50)));
        Assert.False(reservation.Release());
    }

    [Fact]
    public void HoldOverMeterMovesOnlyAfterThresholdAndStopsOnRelease()
    {
        var gesture = new RightHoldGesture();
        Assert.False(gesture.Update(true, true, new(10, 20), TimeSpan.Zero, out _));
        Assert.False(gesture.Update(true, true, new(11, 20), TimeSpan.FromMilliseconds(299), out _));
        Assert.True(gesture.Update(true, true, new(11, 20), TimeSpan.FromMilliseconds(300), out var start));
        Assert.Equal(new PixelPoint(0, 0), start);
        Assert.True(gesture.Update(true, false, new(41, 5), TimeSpan.FromMilliseconds(700), out var moved));
        Assert.Equal(new PixelPoint(30, -15), moved);
        Assert.False(gesture.Update(false, false, new(41, 5), TimeSpan.FromMilliseconds(800), out _));
    }

    [Fact]
    public void ActiveDragProducesOffsetsForEveryMouseMoveWithoutTimerThrottling()
    {
        var gesture = new RightHoldGesture();
        gesture.Update(true, true, new(10, 20), TimeSpan.Zero, out _);
        Assert.True(gesture.Update(true, true, new(10, 20), TimeSpan.FromMilliseconds(300), out _));
        for (int i = 1; i <= 20; i++)
        {
            Assert.True(gesture.Update(true, true, new(10 + i, 20 + i), TimeSpan.FromMilliseconds(300 + i), out var delta));
            Assert.Equal(new PixelPoint(i, i), delta);
        }
    }

    [Fact]
    public void PressOutsideOrMovementBeforeHoldNeverStartsDrag()
    {
        var gesture = new RightHoldGesture();
        Assert.False(gesture.Update(true, false, new(0, 0), TimeSpan.Zero, out _));
        Assert.False(gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(1), out _));
        gesture.Update(false, true, new(0, 0), TimeSpan.FromSeconds(2), out _);
        Assert.False(gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(3), out _));
        Assert.False(gesture.Update(true, true, new(20, 0), TimeSpan.FromSeconds(4), out _));
        Assert.False(gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(5), out _));
    }

    [Fact]
    public void ResetRequiresReleaseBeforeNewPress()
    {
        var gesture = new RightHoldGesture();
        gesture.Reset();
        Assert.False(gesture.Update(true, true, new(0, 0), TimeSpan.Zero, out _));
        Assert.False(gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(1), out _));
        gesture.Update(false, true, new(0, 0), TimeSpan.FromSeconds(2), out _);
        gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(3), out _);
        Assert.True(gesture.Update(true, true, new(0, 0), TimeSpan.FromSeconds(4), out _));
    }
}
