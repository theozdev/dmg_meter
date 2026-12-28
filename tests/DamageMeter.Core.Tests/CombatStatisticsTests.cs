using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class CombatStatisticsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
    private static readonly DamageSourceCatalog Catalog = new([("Acolyte II", DamageSourceKind.Drone)]);
    private static readonly DamageFilter AllSources = new([]);

    private static DamageEvent Hit(int second, CombatDirection direction, decimal damage, string? weapon = "gun")
        => new(Start.AddSeconds(second), "raw", direction, damage, "target", weapon, "Hits");

    private static MissEvent Miss(int second, CombatDirection direction)
        => new(Start.AddSeconds(second), "raw", direction, "target", null);

    [Fact]
    public void RollingWindowIsOpenAtStartAndClosedAtEndAndKeepsDirectionsSeparate()
    {
        CombatEvent[] events = [Hit(0, CombatDirection.Outgoing, 100), Hit(1, CombatDirection.Outgoing, 40),
            Hit(10, CombatDirection.Incoming, 90), Hit(10, CombatDirection.Outgoing, 60),
            Hit(11, CombatDirection.Outgoing, 999), Miss(5, CombatDirection.Outgoing)];

        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(10), TimeSpan.FromSeconds(10), Catalog, AllSources);

        Assert.Equal(200m, snapshot.Outgoing.TotalDamage);
        Assert.Equal(3, snapshot.Outgoing.HitCount);
        Assert.Equal(10m, snapshot.Outgoing.RollingDps);
        Assert.Equal(90m, snapshot.Incoming.TotalDamage);
        Assert.Equal(9m, snapshot.Incoming.RollingDps);
        Assert.Equal(1, snapshot.Outgoing.MissCount);
        Assert.Equal(60m, snapshot.Outgoing.LastHit?.Amount);
        Assert.Equal(Start.AddSeconds(5), snapshot.Outgoing.LastMiss?.Timestamp);
    }

    [Fact]
    public void DpsDecaysToZeroAndTotalsRemainAfterIdleTime()
    {
        CombatEvent[] events = [Hit(0, CombatDirection.Outgoing, 100)];
        var justBeforeExpiry = CombatStatistics.Calculate(events, Start.AddSeconds(9), TimeSpan.FromSeconds(10), Catalog, AllSources);
        var expired = CombatStatistics.Calculate(events, Start.AddSeconds(10), TimeSpan.FromSeconds(10), Catalog, AllSources);
        Assert.Equal(10m, justBeforeExpiry.Outgoing.RollingDps);
        Assert.Equal(0m, expired.Outgoing.RollingDps);
        Assert.Equal(100m, expired.Outgoing.TotalDamage);
        Assert.Equal(100m, expired.Outgoing.LastHit?.Amount);
    }

    [Fact]
    public void FiltersAreAppliedToBothTotalAndRollingDamage()
    {
        CombatEvent[] events = [Hit(1, CombatDirection.Outgoing, 100, "Acolyte II"), Hit(2, CombatDirection.Outgoing, 50, null)];
        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(2), TimeSpan.FromSeconds(10), Catalog,
            new DamageFilter([DamageSourceKind.Drone]));
        Assert.Equal(50m, snapshot.Outgoing.TotalDamage);
        Assert.Equal(5m, snapshot.Outgoing.RollingDps);
        Assert.Equal(1, snapshot.Outgoing.HitCount);
        Assert.Equal(50m, snapshot.Outgoing.LastHit?.Amount);
    }

    [Fact]
    public void UnsortedEventsUseTimestampForTheLastEvent()
    {
        CombatEvent[] events = [Hit(9, CombatDirection.Incoming, 9), Hit(2, CombatDirection.Incoming, 2),
            Miss(8, CombatDirection.Incoming), Miss(1, CombatDirection.Incoming)];
        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(10), TimeSpan.FromSeconds(10), Catalog, AllSources);
        Assert.Equal(9m, snapshot.Incoming.LastHit?.Amount);
        Assert.Equal(Start.AddSeconds(8), snapshot.Incoming.LastMiss?.Timestamp);
    }

    [Fact]
    public void SameTimestampHitsAreCombinedAndLastHitUsesInputOrder()
    {
        CombatEvent[] events = [Hit(2, CombatDirection.Outgoing, 20), Hit(2, CombatDirection.Outgoing, 30)];
        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(2), TimeSpan.FromSeconds(10), Catalog, AllSources);
        Assert.Equal(5m, snapshot.Outgoing.RollingDps);
        Assert.Equal(30m, snapshot.Outgoing.LastHit?.Amount);
    }

    [Fact]
    public void FractionalWindowUsesItsActualLength()
    {
        CombatEvent[] events = [Hit(1, CombatDirection.Outgoing, 30)];
        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(1), TimeSpan.FromSeconds(2.5), Catalog, AllSources);
        Assert.Equal(12m, snapshot.Outgoing.RollingDps);
    }

    [Fact]
    public void DamageFilterDoesNotHideMisses()
    {
        CombatEvent[] events = [Hit(1, CombatDirection.Outgoing, 100, "Acolyte II"),
            new MissEvent(Start.AddSeconds(2), "raw", CombatDirection.Outgoing, "target", "Acolyte II")];
        var snapshot = CombatStatistics.Calculate(events, Start.AddSeconds(2), TimeSpan.FromSeconds(10), Catalog,
            new DamageFilter([DamageSourceKind.Drone]));
        Assert.Equal(0m, snapshot.Outgoing.TotalDamage);
        Assert.Null(snapshot.Outgoing.LastHit);
        Assert.Equal(1, snapshot.Outgoing.MissCount);
        Assert.NotNull(snapshot.Outgoing.LastMiss);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsNonPositiveWindows(int seconds)
        => Assert.Throws<ArgumentOutOfRangeException>(() => CombatStatistics.Calculate([], Start, TimeSpan.FromSeconds(seconds), Catalog, AllSources));
}
