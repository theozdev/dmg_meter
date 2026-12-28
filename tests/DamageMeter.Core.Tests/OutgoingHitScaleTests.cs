using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class OutgoingHitScaleTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 27, 16, 0, 0, TimeSpan.Zero);
    private static DamageEvent Hit(decimal amount, CombatDirection direction = CombatDirection.Outgoing) =>
        new(At, "raw", direction, amount, "target", "weapon", "Hits");
    private static MissEvent Miss() => new(At, "raw", CombatDirection.Outgoing, "target", "weapon");

    [Fact]
    public void ScalesHitsAgainstTheRecentMedianAndHighestHit()
    {
        var scale = new OutgoingHitScale(3);
        var first = scale.Observe(Hit(50));
        Assert.Equal(0.5, first.Level);
        scale.Observe(Hit(100));
        var high = scale.Observe(Hit(200));
        Assert.Equal(100m, high.Median);
        Assert.Equal(200m, high.Maximum);
        Assert.Equal(1.0, high.Level);

        var low = scale.Observe(Hit(50)); // The first 50 has left the three-hit sample.
        Assert.Equal(100m, low.Median);
        Assert.Equal(0.25, low.Level);
        var middle = scale.Observe(Hit(100));
        Assert.Equal(100m, middle.Median);
        Assert.Equal(0.5, middle.Level);
        Assert.Equal(50m, first.Median); // Queued observations keep their original reference.
    }

    [Fact]
    public void MissesAreRedEndAndDoNotChangeTheHitReference()
    {
        var scale = new OutgoingHitScale(3);
        Assert.Equal(0.0, scale.Observe(Miss()).Level);
        scale.Observe(Hit(100));
        scale.Observe(Hit(200));
        var miss = scale.Observe(Miss());
        Assert.Equal(0.0, miss.Level);
        Assert.Equal(150m, miss.Median);
        Assert.Equal(2, miss.SampleCount);
        Assert.Equal(100m, scale.Observe(Hit(50)).Median);
    }

    [Fact]
    public void AllEqualAndZeroDamageSamplesHaveDefinedLevels()
    {
        var scale = new OutgoingHitScale(3);
        Assert.Equal(0.0, scale.Observe(Hit(0)).Level);
        Assert.Equal(0.0, scale.Observe(Hit(0)).Level);
        Assert.Equal(1.0, scale.Observe(Hit(100)).Level);
        scale.Reset();
        Assert.Equal(0.5, scale.Observe(Hit(100)).Level);
        Assert.Equal(0.5, scale.Observe(Hit(100)).Level);
    }

    [Fact]
    public void OnlyOutgoingHitsAndMissesCanEnterTheScale()
    {
        var scale = new OutgoingHitScale(3);
        Assert.Throws<ArgumentException>(() => scale.Observe(Hit(10, CombatDirection.Incoming)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OutgoingHitScale(0));
    }

    [Fact]
    public void SameSecondHitsKeepTheirOwnScaleWhileTheyWaitInTheDisplayQueue()
    {
        var scale = new OutgoingHitScale(3);
        var lane = new LiveEventLane<ScaledOutgoingHit>();
        lane.Add([scale.Observe(Hit(100)), scale.Observe(Hit(200)), scale.Observe(Hit(50))]);

        lane.Advance(At);
        Assert.Equal(0.5, lane.Current!.Level);
        Assert.Equal(100m, lane.Current.Median);
        lane.Advance(At.AddMilliseconds(100));
        Assert.Equal(1.0, lane.Current!.Level);
        Assert.Equal(150m, lane.Current.Median);
        lane.Advance(At.AddMilliseconds(200));
        Assert.Equal(0.25, lane.Current!.Level);
        Assert.Equal(100m, lane.Current.Median);
    }

    [Fact]
    public void CalibrationCountsHitsButNotMissesAndIsCapturedPerEvent()
    {
        var scale = new OutgoingHitScale();
        var first = scale.Observe(Hit(50));
        Assert.False(first.IsCalibrated);
        scale.Observe(Miss());
        for (var i = 0; i < 3; i++) Assert.False(scale.Observe(Hit(100 + i)).IsCalibrated);
        var fifth = scale.Observe(Hit(150));
        Assert.True(fifth.IsCalibrated);
        Assert.Equal(5, fifth.SampleCount);
        Assert.False(first.IsCalibrated);
        scale.Reset();
        Assert.False(scale.Observe(Hit(500)).IsCalibrated);
    }

    [Fact]
    public void CalibrationThresholdCannotExceedTheConfiguredSample()
    {
        var scale = new OutgoingHitScale(3);
        Assert.False(scale.Observe(Hit(1)).IsCalibrated);
        Assert.False(scale.Observe(Hit(2)).IsCalibrated);
        Assert.True(scale.Observe(Hit(3)).IsCalibrated);
    }

    [Fact]
    public void QueuedHitsKeepTheirOwnCalibrationState()
    {
        var scale = new OutgoingHitScale();
        var lane = new LiveEventLane<ScaledOutgoingHit>();
        lane.Add(Enumerable.Range(1, 5).Select(amount => scale.Observe(Hit(amount * 100))));
        lane.Advance(At);
        Assert.False(lane.Current!.IsCalibrated);
        Assert.Equal(1, lane.Current.SampleCount);
        for (var index = 1; index < 5; index++) lane.Advance(At.AddMilliseconds(index * 100));
        Assert.True(lane.Current!.IsCalibrated);
        Assert.Equal(5, lane.Current.SampleCount);
    }
}
