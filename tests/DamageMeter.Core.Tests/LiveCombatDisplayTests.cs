using DamageMeter.App;
using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class LiveCombatDisplayTests
{
    private static readonly DateTimeOffset EventTime = DateTimeOffset.UnixEpoch;
    private static readonly TimeSpan Zero = TimeSpan.Zero;
    private static DamageEvent Hit(decimal amount = 100, CombatDirection direction = CombatDirection.Outgoing) =>
        new(EventTime, "raw", direction, amount, "pilot", "weapon", "Hits");
    private static NeutralizationEvent Neut(CombatDirection direction, decimal amount = 100) =>
        new(EventTime, "raw", direction, amount, "details");

    [Fact]
    public void ClearsAllDisplayedBarsAfterThirtySecondsWithoutActivity()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit(), Neut(CombatDirection.Outgoing), Neut(CombatDirection.Incoming)], Zero);
        Assert.True(display.Advance(Zero));
        display.Advance(TimeSpan.FromMilliseconds(29999));
        Assert.NotNull(display.OutgoingHits.Current);
        Assert.NotNull(display.OutgoingNeuts.Current);
        Assert.NotNull(display.IncomingNeuts.Current);

        Assert.True(display.Advance(TimeSpan.FromSeconds(30)));
        Assert.Null(display.OutgoingHits.Current);
        Assert.Null(display.OutgoingNeuts.Current);
        Assert.Null(display.IncomingNeuts.Current);
        Assert.False(display.Advance(TimeSpan.FromSeconds(31)));
    }

    [Fact]
    public void AnyParsedCombatEventExtendsTheSameDeadline()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit()], Zero);
        display.Advance(Zero);
        // Incoming damage is not a displayed lane, but it is still combat activity.
        display.Add([Hit(direction: CombatDirection.Incoming)], TimeSpan.FromSeconds(29));
        display.Advance(TimeSpan.FromSeconds(30));
        Assert.NotNull(display.OutgoingHits.Current);
        Assert.True(display.Advance(TimeSpan.FromSeconds(59)));
        Assert.Null(display.OutgoingHits.Current);
    }

    [Fact]
    public void EmptyBatchesDoNotExtendTheDeadlineAndZeroGjStillCounts()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit()], Zero);
        display.Advance(Zero);
        display.Add([Neut(CombatDirection.Incoming, 0)], TimeSpan.FromSeconds(15));
        display.Advance(TimeSpan.FromSeconds(15));
        display.Add([], TimeSpan.FromSeconds(44));
        display.Advance(TimeSpan.FromSeconds(44));
        Assert.True(display.Advance(TimeSpan.FromSeconds(45)));
        Assert.Null(display.IncomingNeuts.Current);
    }

    [Fact]
    public void BacklogFinishesAndTheLastEventIsPresentedBeforeClearing()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit(1), Hit(2), Hit(3)], Zero);
        display.Advance(Zero);
        Assert.Equal(2, display.PendingCount);

        Assert.True(display.Advance(TimeSpan.FromSeconds(30)));
        Assert.Equal(2m, Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Amount);
        Assert.True(display.Advance(TimeSpan.FromMilliseconds(30100)));
        Assert.Equal(3m, Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Amount);
        Assert.Equal(0, display.PendingCount);
        display.Advance(TimeSpan.FromMilliseconds(30101));
        Assert.NotNull(display.OutgoingHits.Current);
        Assert.True(display.Advance(TimeSpan.FromMilliseconds(30200)));
        Assert.Null(display.OutgoingHits.Current);
    }

    [Fact]
    public void IdleResetKeepsHitCalibrationButSessionResetClearsIt()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit(10), Hit(20), Hit(30), Hit(40), Hit(50)], Zero);
        for (int i = 0; i < 5; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.True(display.OutgoingHits.Current!.IsCalibrated);
        display.Advance(TimeSpan.FromSeconds(30));
        Assert.Null(display.OutgoingHits.Current);

        display.Add([Hit(60)], TimeSpan.FromSeconds(31));
        display.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(6, display.OutgoingHits.Current!.SampleCount);

        display.ResetSession();
        display.Add([Hit(70)], TimeSpan.FromSeconds(32));
        display.Advance(TimeSpan.FromSeconds(32));
        Assert.Equal(1, display.OutgoingHits.Current!.SampleCount);
        Assert.False(display.Advance(TimeSpan.FromSeconds(33)));
    }

    [Fact]
    public void NeutDirectionsCalibrateIndependentlyAndQueuedEventsKeepTheirOwnScale()
    {
        var display = new LiveCombatDisplay(EventTime);
        CombatEvent[] events = [Neut(CombatDirection.Incoming, 10), Neut(CombatDirection.Outgoing, 1000),
            Neut(CombatDirection.Incoming, 20), Neut(CombatDirection.Outgoing, 1000),
            Neut(CombatDirection.Incoming, 30), Neut(CombatDirection.Outgoing, 1000),
            Neut(CombatDirection.Incoming, 40), Neut(CombatDirection.Outgoing, 1000),
            Neut(CombatDirection.Incoming, 50), Neut(CombatDirection.Outgoing, 1000),
            Neut(CombatDirection.Incoming, 100), Neut(CombatDirection.Outgoing, 500)];
        display.Add(events, Zero);
        display.Advance(Zero);
        Assert.False(display.IncomingNeuts.Current!.Scale.IsCalibrated);
        Assert.Equal(10m, display.IncomingNeuts.Current.Scale.Median);
        Assert.Equal(1000m, display.OutgoingNeuts.Current!.Scale.Median);

        for (int i = 1; i <= 4; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.True(display.IncomingNeuts.Current!.Scale.IsCalibrated);
        Assert.True(display.OutgoingNeuts.Current!.Scale.IsCalibrated);
        Assert.Equal(30m, display.IncomingNeuts.Current.Scale.Median);
        Assert.Equal(1d, display.IncomingNeuts.Current.Scale.Level);
        Assert.Equal(1d, display.OutgoingNeuts.Current.Scale.Level);

        display.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(100m, display.IncomingNeuts.Current!.Event.EnergyGJ);
        Assert.Equal(1d, display.IncomingNeuts.Current.Scale.Level);
        Assert.Equal(500m, display.OutgoingNeuts.Current!.Event.EnergyGJ);
        Assert.Equal(0.5d, display.OutgoingNeuts.Current.Scale.Level);
    }

    [Fact]
    public void RepeatedRealWorldNeutValuesReachFullInBothDirections()
    {
        const string outgoing = "[ 2026.12.27 23:48:02 ] (combat) <color=0xff7fffff><b>68 GJ</b><color=0x77ffffff><font size=10> energy neutralized </font><b>Target</b> - Corpii A-Type Small Energy Neutralizer";
        const string incoming = "[ 2026.12.27 23:48:02 ] (combat) <color=0xffe57f7f><b>68 GJ</b><color=0x77ffffff><font size=10> energy neutralized </font><b>Target</b> - Corpii A-Type Small Energy Neutralizer";
        var events = Enumerable.Range(0, 5).SelectMany(_ => new[]
        {
            CombatEventParser.Parse(outgoing)!, CombatEventParser.Parse(incoming)!
        }).ToArray();
        var display = new LiveCombatDisplay(EventTime);
        display.Add(events, Zero);
        for (int i = 0; i < 5; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.True(display.OutgoingNeuts.Current!.Scale.IsCalibrated);
        Assert.True(display.IncomingNeuts.Current!.Scale.IsCalibrated);
        Assert.Equal(1d, display.OutgoingNeuts.Current.Scale.Level);
        Assert.Equal(1d, display.IncomingNeuts.Current.Scale.Level);

        display.Add([Neut(CombatDirection.Outgoing, 34), Neut(CombatDirection.Incoming, 0)], TimeSpan.FromSeconds(1));
        display.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(0.5d, display.OutgoingNeuts.Current!.Scale.Level);
        Assert.Equal(0d, display.IncomingNeuts.Current!.Scale.Level);
    }

    [Fact]
    public void ZeroGjCountsForCalibrationAndProducesAnEmptyBar()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add(Enumerable.Range(0, 5).Select(_ => Neut(CombatDirection.Outgoing, 0)).ToArray(), Zero);
        for (int i = 0; i < 5; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.True(display.OutgoingNeuts.Current!.Scale.IsCalibrated);
        Assert.Equal(0m, display.OutgoingNeuts.Current.Event.EnergyGJ);
        Assert.Equal(0d, display.OutgoingNeuts.Current.Scale.Level);

        display.Add([Neut(CombatDirection.Outgoing, 50)], TimeSpan.FromSeconds(1));
        display.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1d, display.OutgoingNeuts.Current!.Scale.Level);
    }

    [Fact]
    public void NeutCalibrationSurvivesInactivityButResetsForANewSession()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add(Enumerable.Range(1, 5).Select(i => Neut(CombatDirection.Incoming, i * 10)).ToArray(), Zero);
        for (int i = 0; i < 5; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.True(display.IncomingNeuts.Current!.Scale.IsCalibrated);
        display.Advance(TimeSpan.FromSeconds(30));
        Assert.Null(display.IncomingNeuts.Current);
        display.Add([Neut(CombatDirection.Incoming, 60)], TimeSpan.FromSeconds(31));
        display.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(6, display.IncomingNeuts.Current!.Scale.SampleCount);

        display.ResetSession();
        display.Add([Neut(CombatDirection.Incoming, 70)], TimeSpan.FromSeconds(32));
        display.Advance(TimeSpan.FromSeconds(32));
        Assert.Equal(1, display.IncomingNeuts.Current!.Scale.SampleCount);
        Assert.False(display.IncomingNeuts.Current.Scale.IsCalibrated);
    }

    [Fact]
    public void HitQualityAndOutgoingDpsRemainIndependentThroughMissesAndIncomingDamage()
    {
        var display = new LiveCombatDisplay(EventTime);
        display.Add([Hit(100), Hit(200), Hit(300), Hit(400), Hit(500)], Zero);
        for (int i = 0; i < 5; i++) display.Advance(TimeSpan.FromMilliseconds(i * 100));
        Assert.Equal(150, display.OutgoingDps, 8);
        Assert.Equal(1, display.OutgoingDpsLevel, 8);
        Assert.Equal(1, display.OutgoingHits.Current!.Level, 8);

        var weak = Hit(50) with { Timestamp = EventTime.AddSeconds(1) };
        display.Add([weak], TimeSpan.FromSeconds(1));
        display.Advance(TimeSpan.FromSeconds(1));
        Assert.True(display.OutgoingHits.Current!.Level < 0.5);
        Assert.Equal(1, display.OutgoingDpsLevel, 8);
        var dps = display.OutgoingDps;

        var miss = new MissEvent(EventTime.AddSeconds(2), "raw", CombatDirection.Outgoing, "target", "weapon");
        var incoming = Hit(10000, CombatDirection.Incoming) with { Timestamp = EventTime.AddSeconds(2) };
        display.Add([miss, incoming], TimeSpan.FromSeconds(2));
        display.Advance(TimeSpan.FromSeconds(2));
        Assert.IsType<MissEvent>(display.OutgoingHits.Current!.Event);
        Assert.Equal(dps, display.OutgoingDps, 8);
        Assert.Equal(1, display.OutgoingDpsLevel, 8);
    }
}
