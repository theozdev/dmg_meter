using System.Collections.Frozen;

namespace DamageMeter.Core;

public sealed record SourceDamageSummary(decimal Damage, int Hits, bool IsIncluded);

public sealed record DamageSummary(
    decimal IncludedDamage,
    int IncludedHits,
    IReadOnlyDictionary<DamageSourceKind, SourceDamageSummary> BySource);

// A filter contains excluded categories rather than one flag per source.
// It takes a snapshot so subsequent UI changes cannot mutate an existing filter.
public sealed class DamageFilter
{
    private readonly FrozenSet<DamageSourceKind> _excluded;

    public DamageFilter(IEnumerable<DamageSourceKind> excluded)
    {
        ArgumentNullException.ThrowIfNull(excluded);
        _excluded = excluded.ToFrozenSet();
        if (_excluded.Any(kind => !Enum.IsDefined(kind)))
            throw new ArgumentException("Unknown source category value.", nameof(excluded));
    }

    public bool Includes(DamageSourceKind kind) => !_excluded.Contains(kind);
}

public static class DamageAnalysis
{
    public static DamageSummary Summarize(
        IEnumerable<DamageEvent> hits,
        DamageSourceCatalog catalog,
        DamageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(hits);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(filter);

        decimal includedDamage = 0;
        int includedHits = 0;
        var totals = new Dictionary<DamageSourceKind, (decimal Damage, int Hits)>();

        foreach (var hit in hits)
        {
            var kind = catalog.ClassifyEvent(hit);
            var total = totals.GetValueOrDefault(kind);
            totals[kind] = (total.Damage + hit.Amount, total.Hits + 1);

            if (filter.Includes(kind))
            {
                includedDamage += hit.Amount;
                includedHits++;
            }
        }

        var breakdown = totals.ToFrozenDictionary(
            entry => entry.Key,
            entry => new SourceDamageSummary(entry.Value.Damage, entry.Value.Hits, filter.Includes(entry.Key)));

        return new DamageSummary(includedDamage, includedHits, breakdown);
    }

    public static bool IsIncluded(CombatEvent combatEvent, DamageSourceCatalog catalog, DamageFilter filter)
        => filter.Includes(catalog.ClassifyEvent(combatEvent));
}
