using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class AdaptiveDpsMeterTests
{
    private static readonly DateTimeOffset Origin = DateTimeOffset.UnixEpoch;
    private static DamageEvent Hit(int second, decimal amount, CombatDirection direction = CombatDirection.Outgoing) =>
        new(Origin.AddSeconds(second), "raw", direction, amount, "pilot", "weapon", "Hits");

    [Fact]
    public void UsesLogTimestampsWithinBatchedArrivalsAndExpiresAtWindowBoundary()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        var now = TimeSpan.FromSeconds(10);
        meter.Add(Hit(9, 150), now);
        meter.Add(Hit(1, 100), now); // Deliberately out of order.
        meter.Add(Hit(5, 200), now);
        meter.Advance(now);
        Assert.Equal(45, meter.CurrentDps, 8);

        meter.Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(35, meter.CurrentDps, 8);
        meter.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(15, meter.CurrentDps, 8);
        meter.Advance(TimeSpan.FromSeconds(25));
        Assert.Equal(0, meter.CurrentDps);
    }

    [Fact]
    public void IgnoresStaleEventsAndNeverPlacesFutureEventsAfterTheirArrival()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        var now = TimeSpan.FromSeconds(20);
        meter.Add(Hit(1, 1000), now);
        meter.Add(Hit(19, 150), now);
        meter.Add(Hit(18, 150), now);
        meter.Add(Hit(999, 300), now);
        meter.Advance(now);
        Assert.Equal(60, meter.CurrentDps, 8);
        meter.Advance(TimeSpan.FromSeconds(28));
        Assert.Equal(45, meter.CurrentDps, 8);
        meter.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(0, meter.CurrentDps);
    }

    [Fact]
    public void SmoothsAnIsolatedSpikeAndGraduallyAdaptsToSustainedLowerDps()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        for (int t = 0; t <= 90; t++)
        {
            meter.Add(Hit(t, 100), TimeSpan.FromSeconds(t));
            meter.Advance(TimeSpan.FromSeconds(t));
        }
        Assert.Equal(100, meter.CurrentDps, 8);
        Assert.InRange(meter.SmoothedDps, 99.9, 100.1);

        meter.Add(Hit(91, 200), TimeSpan.FromSeconds(91));
        meter.Advance(TimeSpan.FromSeconds(91));
        Assert.InRange(meter.SmoothedDps, 100, 103);

        double lowPoint = 1;
        for (int t = 92; t <= 212; t++)
        {
            meter.Add(Hit(t, 25), TimeSpan.FromSeconds(t));
            meter.Advance(TimeSpan.FromSeconds(t));
            lowPoint = Math.Min(lowPoint, meter.Level);
        }
        Assert.True(lowPoint < 0.8, $"The bar should reflect the drop; lowest level was {lowPoint}.");
        Assert.InRange(meter.SmoothedDps, 24.9, 25.1);
        Assert.True(meter.Level > 0.85, $"The bar should adapt to the new normal; level was {meter.Level}.");
        Assert.True(meter.Level <= 1);
    }

    [Fact]
    public void LowerDpsDropsTheBarAfterAHighPeriodThenTheReferenceFadesGradually()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        double high = 0, afterFiveSeconds = 0, afterFifteenSeconds = 0, recovered = 0;
        for (int t = 0; t <= 150; t++)
        {
            decimal amount = t is >= 91 and <= 105 ? 200 : 100;
            meter.Add(Hit(t, amount), TimeSpan.FromSeconds(t));
            meter.Advance(TimeSpan.FromSeconds(t));
            if (t == 105) high = meter.Level;
            if (t == 110) afterFiveSeconds = meter.Level;
            if (t == 120) afterFifteenSeconds = meter.Level;
            if (t == 150) recovered = meter.Level;
        }
        Assert.Equal(1, high, 8);
        Assert.True(afterFiveSeconds < 0.95, $"The bar should respond soon after the drop: {afterFiveSeconds}.");
        Assert.True(afterFifteenSeconds < 0.7, $"The lower DPS should be visible: {afterFifteenSeconds}.");
        Assert.True(recovered > 0.95, $"The bar should adapt to sustained lower DPS: {recovered}.");
    }

    [Fact]
    public void PeakIsHeldBeforeItFadesAndLongTimeGapsDoNotSkipTheHold()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        meter.Add(Hit(0, 1000), TimeSpan.Zero);
        meter.Advance(TimeSpan.Zero);
        double peak = meter.ReferenceDps;
        meter.Advance(TimeSpan.FromSeconds(21));
        // The peak was held for 20 seconds, so only one second of decay applies.
        Assert.Equal(peak * Math.Exp(-1d / 30), meter.ReferenceDps, 8);
    }

    [Fact]
    public void DoesNotTreatMissesOrIncomingDamageAsOutgoingDps()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        Assert.Throws<ArgumentException>(() => meter.Add(Hit(0, 100, CombatDirection.Incoming), TimeSpan.Zero));
        meter.Advance(TimeSpan.Zero);
        Assert.Equal(0, meter.CurrentDps);
        Assert.Equal(0, meter.Level);
    }

    [Fact]
    public void ResetClearsWindowAndReferenceForTheNextFight()
    {
        var meter = new AdaptiveDpsMeter(Origin);
        meter.Add(Hit(0, 100), TimeSpan.Zero);
        meter.Advance(TimeSpan.Zero);
        Assert.True(meter.Level > 0);
        meter.Reset();
        Assert.Equal(0, meter.CurrentDps);
        Assert.Equal(0, meter.ReferenceDps);
        Assert.Equal(0, meter.Level);
    }

    [Theory]
    [InlineData("20261219_155532_1715128115.txt")]
    [InlineData("20261219_174837_1715128115.txt")]
    public void ReplayWindowMatchesTheDamageRecordedByTheLog(string file)
    {
        string path = TestLog.Require("ReplayLogs", file);
        var hits = File.ReadLines(path).Select(CombatEventParser.Parse).OfType<DamageEvent>()
            .Where(item => item.Direction == CombatDirection.Outgoing).OrderBy(item => item.Timestamp).ToArray();
        Assert.NotEmpty(hits);
        var start = hits[0].Timestamp;
        var meter = new AdaptiveDpsMeter(start);
        foreach (var group in hits.GroupBy(item => item.Timestamp))
        {
            var now = group.Key - start;
            foreach (var hit in group) meter.Add(hit, now);
            meter.Advance(now);
            decimal expectedDamage = hits.Where(item => item.Timestamp <= group.Key &&
                item.Timestamp > group.Key - AdaptiveDpsMeter.DamageWindow).Sum(item => item.Amount);
            Assert.Equal((double)(expectedDamage / (decimal)AdaptiveDpsMeter.DamageWindow.TotalSeconds), meter.CurrentDps, 8);
            Assert.InRange(meter.Level, 0, 1);
        }
    }
}
