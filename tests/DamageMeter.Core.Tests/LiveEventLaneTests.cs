using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class LiveEventLaneTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
    private static NeutralizationEvent Neut(decimal amount, CombatDirection direction = CombatDirection.Incoming, int second = 0)
        => new(Start.AddSeconds(second), "raw", direction, amount, "details");

    [Fact]
    public void DisplaysEachQueuedEventInOrderWithoutCombiningEqualTimestamps()
    {
        var lane = new LiveEventLane<NeutralizationEvent>();
        var first = Neut(100);
        var second = Neut(200);
        var third = Neut(300);
        lane.Add([first, second, third]);

        lane.Advance(Start);
        Assert.Equal(first, lane.Current);
        Assert.Equal(2, lane.PendingCount);
        lane.Advance(Start.AddMilliseconds(100));
        Assert.Equal(second, lane.Current);
        lane.Advance(Start.AddMilliseconds(200));
        Assert.Equal(third, lane.Current);
        Assert.Equal(0, lane.PendingCount);
        lane.Advance(Start.AddSeconds(3).AddMilliseconds(200));
        Assert.Equal(third, lane.Current);
    }

    [Fact]
    public void RetainsLastEventThroughIdleAndReplacesItWhenANewOneArrives()
    {
        var lane = new LiveEventLane<NeutralizationEvent>();
        var first = Neut(100);
        var next = Neut(200);
        lane.Add([first]);
        lane.Advance(Start);
        var revision = lane.Revision;

        lane.Advance(Start.AddHours(1));
        Assert.Same(first, lane.Current);
        Assert.Equal(revision, lane.Revision);

        lane.Add([next]);
        lane.Advance(Start.AddHours(1));
        Assert.Same(next, lane.Current);
        Assert.Equal(revision + 1, lane.Revision);
    }

    [Fact]
    public void ClearsCurrentAndQueuedEventsWhenTheSessionChanges()
    {
        var lane = new LiveEventLane<NeutralizationEvent>();
        lane.Add([Neut(100, second: -11), Neut(200)]);
        lane.Advance(Start);
        Assert.Equal(100m, lane.Current?.EnergyGJ);
        Assert.Equal(1, lane.PendingCount);
        lane.Reset();
        Assert.Null(lane.Current);
        Assert.Equal(0, lane.PendingCount);
    }

    [Fact]
    public void IncomingAndOutgoingLanesAdvanceIndependently()
    {
        var incoming = new LiveEventLane<NeutralizationEvent>();
        var outgoing = new LiveEventLane<NeutralizationEvent>();
        incoming.Add([Neut(600)]);
        outgoing.Add([Neut(360, CombatDirection.Outgoing)]);
        incoming.Advance(Start);
        outgoing.Advance(Start);
        Assert.Equal(600m, incoming.Current?.EnergyGJ);
        Assert.Equal(360m, outgoing.Current?.EnergyGJ);
    }

    [Fact]
    public void RepeatedIdenticalEventsArePresentedIndividually()
    {
        var lane = new LiveEventLane<NeutralizationEvent>();
        var first = Neut(600);
        var second = Neut(600);
        lane.Add([first, second]);
        lane.Advance(Start);
        var revision = lane.Revision;
        Assert.Same(first, lane.Current);
        lane.Advance(Start.AddMilliseconds(100));
        Assert.Same(second, lane.Current);
        Assert.Equal(revision + 1, lane.Revision);
    }
}
