namespace DamageMeter.Core;

public sealed record DirectionStatistics(
    decimal TotalDamage,
    int HitCount,
    decimal RollingDps,
    int MissCount,
    DamageEvent? LastHit,
    MissEvent? LastMiss);

public sealed record CombatSnapshot(DirectionStatistics Incoming, DirectionStatistics Outgoing);

public static class CombatStatistics
{
    public static TimeSpan DefaultWindow { get; } = TimeSpan.FromSeconds(10);

    public static CombatSnapshot Calculate(
        IEnumerable<CombatEvent> events,
        DateTimeOffset at,
        TimeSpan window,
        DamageSourceCatalog catalog,
        DamageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(filter);
        if (window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(window));

        var windowStart = at - window;
        var windowSeconds = (decimal)window.Ticks / TimeSpan.TicksPerSecond;
        var incoming = new DirectionAccumulator();
        var outgoing = new DirectionAccumulator();

        // Calculate a snapshot in one pass. Input order need not match timestamp
        // order; for ties the later item in the supplied sequence is the last hit.
        foreach (var combatEvent in events)
        {
            if (combatEvent.Timestamp > at) continue;
            switch (combatEvent)
            {
                case DamageEvent hit when DamageAnalysis.IsIncluded(hit, catalog, filter):
                    if (hit.Direction == CombatDirection.Incoming) incoming.Add(hit, hit.Timestamp > windowStart);
                    else if (hit.Direction == CombatDirection.Outgoing) outgoing.Add(hit, hit.Timestamp > windowStart);
                    break;
                // Damage-source filters affect damage; miss counts remain independent.
                case MissEvent miss:
                    if (miss.Direction == CombatDirection.Incoming) incoming.Add(miss);
                    else if (miss.Direction == CombatDirection.Outgoing) outgoing.Add(miss);
                    break;
            }
        }

        return new CombatSnapshot(incoming.Snapshot(windowSeconds), outgoing.Snapshot(windowSeconds));
    }

    private sealed class DirectionAccumulator
    {
        private decimal _totalDamage;
        private decimal _recentDamage;
        private int _hitCount;
        private int _missCount;
        private DamageEvent? _lastHit;
        private MissEvent? _lastMiss;

        public void Add(DamageEvent hit, bool isRecent)
        {
            _totalDamage += hit.Amount;
            if (isRecent) _recentDamage += hit.Amount;
            _hitCount++;
            if (_lastHit is null || hit.Timestamp >= _lastHit.Timestamp) _lastHit = hit;
        }

        public void Add(MissEvent miss)
        {
            _missCount++;
            if (_lastMiss is null || miss.Timestamp >= _lastMiss.Timestamp) _lastMiss = miss;
        }

        public DirectionStatistics Snapshot(decimal windowSeconds) => new(
            _totalDamage, _hitCount, _recentDamage / windowSeconds, _missCount, _lastHit, _lastMiss);
    }
}
