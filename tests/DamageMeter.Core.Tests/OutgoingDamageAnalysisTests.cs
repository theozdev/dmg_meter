using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class OutgoingDamageAnalysisTests
{
    private static readonly string[] Lines =
    [
        "[ 2026.12.19 16:06:14 ] (combat) <b>182</b> to Target - Acolyte II - Wrecks",
        "[ 2026.12.19 16:06:15 ] (combat) <b>87</b> to Target - 220mm Vulcan AutoCannon II - Grazes",
        "[ 2026.12.19 16:06:16 ] (combat) <b>50</b> to Target - Uncatalogued weapon - Hits",
        "[ 2026.12.19 16:06:17 ] (combat) <b>120</b> to Target - Mega Pulse Laser II - Hits"
    ];

    private static DamageSourceCatalog ExampleCatalog() => new(
    [
        ("Acolyte II", DamageSourceKind.Drone),
        ("220mm Vulcan AutoCannon II", DamageSourceKind.ProjectileTurret),
        ("Mega Pulse Laser II", DamageSourceKind.LaserTurret)
    ]);

    [Fact]
    public void CanChangeCategoriesWithoutModifyingHits()
    {
        var hits = Lines.Select(CombatEventParser.Parse).OfType<DamageEvent>().ToArray();
        var catalog = ExampleCatalog();

        var all = DamageAnalysis.Summarize(hits, catalog, new DamageFilter([]));
        var filtered = DamageAnalysis.Summarize(hits, catalog,
            new DamageFilter([DamageSourceKind.Drone, DamageSourceKind.LaserTurret]));
        var restored = DamageAnalysis.Summarize(hits, catalog, new DamageFilter([]));

        Assert.Equal(439m, all.IncludedDamage);
        Assert.Equal(4, all.IncludedHits);
        Assert.Equal(137m, filtered.IncludedDamage);
        Assert.Equal(2, filtered.IncludedHits);
        Assert.Equal(new SourceDamageSummary(182m, 1, false), filtered.BySource[DamageSourceKind.Drone]);
        Assert.Equal(new SourceDamageSummary(120m, 1, false), filtered.BySource[DamageSourceKind.LaserTurret]);
        Assert.Equal(new SourceDamageSummary(87m, 1, true), filtered.BySource[DamageSourceKind.ProjectileTurret]);
        Assert.Equal(new SourceDamageSummary(50m, 1, true), filtered.BySource[DamageSourceKind.Unknown]);
        Assert.Equal(all.IncludedDamage, restored.IncludedDamage);
        Assert.Equal(4, hits.Length);
    }

    [Fact]
    public void ClassificationRequiresAnExactKnownNameAndIsCaseInsensitive()
    {
        var catalog = new DamageSourceCatalog([("Acolyte II", DamageSourceKind.Drone)]);

        Assert.Equal(DamageSourceKind.Drone, catalog.Classify("acolyte ii"));
        Assert.Equal(DamageSourceKind.Unknown, catalog.Classify("Acolyte III"));
        Assert.Equal(DamageSourceKind.Unknown, catalog.Classify("Arbitrary Drone"));
    }

    [Fact]
    public void UnknownSourcesStayVisibleByDefaultWhenOtherCategoriesAreExcluded()
    {
        var hits = Lines.Select(CombatEventParser.Parse).OfType<DamageEvent>();
        var summary = DamageAnalysis.Summarize(hits, new DamageSourceCatalog([]),
            new DamageFilter([DamageSourceKind.Drone]));

        Assert.Equal(439m, summary.IncludedDamage);
        Assert.Equal(new SourceDamageSummary(439m, 4, true), summary.BySource[DamageSourceKind.Unknown]);
    }

    [Fact]
    public void FilterDoesNotChangeWhenItsInputCollectionChanges()
    {
        var disabled = new List<DamageSourceKind> { DamageSourceKind.Drone };
        var filter = new DamageFilter(disabled);
        disabled.Clear();

        var hits = Lines.Select(CombatEventParser.Parse).OfType<DamageEvent>();
        var summary = DamageAnalysis.Summarize(hits, ExampleCatalog(), filter);

        Assert.Equal(257m, summary.IncludedDamage);
        Assert.False(summary.BySource[DamageSourceKind.Drone].IsIncluded);
    }

    [Fact]
    public void CanExcludeKnownDroneHitsFromAFullReplay()
    {
        var path = TestLog.Require("ReplayLogs", "20261219_155532_1715128115.txt");
        var hits = CombatLogReplay.Read(File.ReadLines(path)).Events.OfType<DamageEvent>()
            .Where(hit => hit.Direction == CombatDirection.Outgoing);

        var filtered = DamageAnalysis.Summarize(hits, ExampleCatalog(),
            new DamageFilter([DamageSourceKind.Drone]));

        Assert.Equal(56905m, filtered.IncludedDamage);
        Assert.Equal(250, filtered.IncludedHits);
        Assert.Equal(new SourceDamageSummary(16671m, 733, false), filtered.BySource[DamageSourceKind.Drone]);
        Assert.False(filtered.BySource.ContainsKey(DamageSourceKind.Unknown));
    }
}
