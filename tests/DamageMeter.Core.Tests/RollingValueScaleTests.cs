using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class RollingValueScaleTests
{
    [Fact]
    public void MaximumRelativeScaleMakesAStableMaximumFullAndZeroEmpty()
    {
        var scale = new RollingValueScale(method: ValueScaleMethod.ProportionOfMaximum);
        ValueScaleSnapshot? current = null;
        for (int i = 0; i < 5; i++) current = scale.Observe(68);
        Assert.True(current!.IsCalibrated);
        Assert.Equal(68m, current.Maximum);
        Assert.Equal(1d, current.Level);
        Assert.Equal(0.5d, scale.Observe(34).Level);
        Assert.Equal(0d, scale.Observe(0).Level);
        Assert.Equal(1d, current.Level); // A later observation cannot change a queued snapshot.
    }

    [Fact]
    public void MaximumRelativeScaleAdaptsWhenAnOldMaximumLeavesTheWindow()
    {
        var scale = new RollingValueScale(sampleSize: 5, method: ValueScaleMethod.ProportionOfMaximum);
        for (int i = 0; i < 5; i++) scale.Observe(68);
        Assert.Equal(0.5d, scale.Observe(34).Level);
        for (int i = 0; i < 3; i++) Assert.Equal(0.5d, scale.Observe(34).Level);
        var adapted = scale.Observe(34);
        Assert.Equal(34m, adapted.Maximum);
        Assert.Equal(1d, adapted.Level);
    }

    [Fact]
    public void MaximumRelativeScaleHandlesAllZeroesAndRejectsAnInvalidMethod()
    {
        var scale = new RollingValueScale(method: ValueScaleMethod.ProportionOfMaximum);
        Assert.Equal(0d, scale.Observe(0).Level);
        Assert.Equal(1d, scale.Observe(68).Level);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RollingValueScale(method: (ValueScaleMethod)123));
    }
}
