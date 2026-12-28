using DamageMeter.App;
using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class DroneFilteringTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 23, 19, 17, TimeSpan.Zero);
    private static DamageEvent Hit(string weapon, CombatDirection direction = CombatDirection.Outgoing) =>
        new(Start, "raw", direction, 30, "target", weapon, "Hits");

    [Theory]
    [InlineData("Inshore EC-300-I")]
    [InlineData("Nertic EC-600-I")]
    [InlineData("Humboldt EC-900-I")]
    [InlineData("Orbweaver SW-300-I")]
    [InlineData("Huntsman SW-600-I")]
    [InlineData("Arabellata SW-900-I")]
    [InlineData("Tick EV-300-I")]
    [InlineData("Mosquito EV-600-I")]
    [InlineData("Tabanida EV-900-I")]
    [InlineData("Skimmer TP-300-I")]
    [InlineData("Darter TP-600-I")]
    [InlineData("Meganeura TP-900-I")]
    [InlineData("Stigmella SD-300-I")]
    [InlineData("Luna SD-600-I")]
    [InlineData("Atlas SD-900-I")]
    [InlineData("Stellate TD-300-I")]
    [InlineData("Immaculate TD-600-I")]
    [InlineData("Torafugu TD-900-I")]
    [InlineData("Acolyte II")]
    [InlineData("Hobgoblin II")]
    [InlineData("Warrior II")]
    [InlineData("Infiltrator II")]
    [InlineData("'Augmented' Hobgoblin")]
    public void BuiltInCatalogRecognizesConventionalAndNewHybridDrones(string name)
    {
        Assert.Equal(DamageSourceKind.Drone, DamageSourceCatalog.BuiltIn.ClassifyEvent(Hit(name)));
    }

    [Fact]
    public void OutgoingOnlyAliasesDoNotClassifyAmbiguousIncomingNpcSources()
    {
        var catalog = DamageSourceCatalog.BuiltIn;
        Assert.Equal(DamageSourceKind.Unknown, catalog.Classify("Infiltrator II"));
        Assert.Equal(DamageSourceKind.Drone, catalog.ClassifyEvent(Hit("Infiltrator II")));
        Assert.Equal(DamageSourceKind.Unknown, catalog.ClassifyEvent(Hit("Infiltrator II", CombatDirection.Incoming)));
        Assert.Equal(DamageSourceKind.Fighter, catalog.Classify("Ametat I"));
        Assert.Equal(DamageSourceKind.Unknown, catalog.Classify("Uncatalogued source"));
    }

    [Fact]
    public void MeterExcludesDroneHitsAndMissesBeforeHitScalingAndDps()
    {
        string[] lines =
        [
            "[ 2026.12.27 23:19:17 ] (combat) <b>222</b> to <b>Target</b> - Zorya's Light Entropic Disintegrator - Grazes",
            "[ 2026.12.27 23:19:21 ] (combat) <b>29</b> to <b>Target</b> - Inshore EC-300-I - Smashes",
            "[ 2026.12.27 23:19:21 ] (combat) <b>19</b> to <b>Target</b> - Inshore EC-300-I - Hits",
            "[ 2026.12.27 23:19:22 ] (combat) <b>424</b> to <b>Target</b> - Zorya's Light Entropic Disintegrator - Glances Off",
            "[ 2026.12.27 23:19:23 ] (combat) Your Inshore EC-300-I misses Target completely",
            "[ 2026.12.27 23:19:24 ] (combat) Your Zorya's Light Entropic Disintegrator misses Target completely"
        ];
        var events = CombatLogReplay.Read(lines).Events;
        Assert.Equal(lines.Length, events.Count);
        var display = LiveCombatDisplay.CreateForMeter(Start);
        display.Add(events, TimeSpan.FromSeconds(7));
        Assert.Equal(3, display.PendingCount);
        display.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal(222m, Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Amount);
        Assert.Equal(64.6, display.OutgoingDps, 8);
        display.Advance(TimeSpan.FromMilliseconds(7100));
        Assert.Equal(424m, Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Amount);
        Assert.Equal(2, display.OutgoingHits.Current.SampleCount);
        display.Advance(TimeSpan.FromMilliseconds(7200));
        Assert.Equal("Zorya's Light Entropic Disintegrator", Assert.IsType<MissEvent>(display.OutgoingHits.Current!.Event).Weapon);
        Assert.Equal(0, display.PendingCount);
    }

    [Fact]
    public void UnknownWeaponsRemainVisibleAndFightersRemainASeparateCategory()
    {
        var display = LiveCombatDisplay.CreateForMeter(Start);
        display.Add([Hit("Uncatalogued source"), Hit("Ametat I")], TimeSpan.Zero);
        display.Advance(TimeSpan.Zero);
        Assert.Equal("Uncatalogued source", Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Weapon);
        display.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal("Ametat I", Assert.IsType<DamageEvent>(display.OutgoingHits.Current!.Event).Weapon);
        Assert.Equal(6d, display.OutgoingDps, 8);
    }

    [Fact]
    public void DroneOnlyActivityDoesNotKeepAnOldHitVisibleIndefinitely()
    {
        var display = LiveCombatDisplay.CreateForMeter(Start);
        display.Add([Hit("turret")], TimeSpan.Zero);
        display.Advance(TimeSpan.Zero);
        display.Add([Hit("Inshore EC-300-I") with { Timestamp = Start.AddSeconds(20) }], TimeSpan.FromSeconds(20));
        display.Advance(TimeSpan.FromSeconds(20));
        display.Advance(TimeSpan.FromSeconds(30));
        Assert.Null(display.OutgoingHits.Current);
        Assert.Equal(0, display.OutgoingDps);
    }

    [Fact]
    public void InjectedFilterCanIncludeDronesWithoutChangingParsedEvents()
    {
        var drone = Hit("Inshore EC-300-I");
        var display = new LiveCombatDisplay(Start, DamageSourceCatalog.BuiltIn, new DamageFilter([]));
        display.Add([drone], TimeSpan.Zero);
        display.Advance(TimeSpan.Zero);
        Assert.Same(drone, display.OutgoingHits.Current!.Event);
        Assert.Equal(3d, display.OutgoingDps, 8);
    }

    [Fact]
    public void DroneExclusionDoesNotDiscardNeutralizationEvents()
    {
        var display = LiveCombatDisplay.CreateForMeter(Start);
        var neut = new NeutralizationEvent(Start, "raw", CombatDirection.Incoming, 75, "details");
        display.Add([Hit("Inshore EC-300-I"), neut], TimeSpan.Zero);
        display.Advance(TimeSpan.Zero);
        Assert.Null(display.OutgoingHits.Current);
        Assert.Equal(0, display.OutgoingDps);
        Assert.Same(neut, display.IncomingNeuts.Current!.Event);
    }

    [Fact]
    public void BuiltInCatalogExcludesDronesFromTheFullReplay()
    {
        var path = TestLog.Require("ReplayLogs", "20261219_155532_1715128115.txt");
        var hits = CombatLogReplay.Read(File.ReadLines(path)).Events.OfType<DamageEvent>()
            .Where(item => item.Direction == CombatDirection.Outgoing);
        var summary = DamageAnalysis.Summarize(hits, DamageSourceCatalog.BuiltIn, new DamageFilter([DamageSourceKind.Drone]));
        Assert.Equal(56905m, summary.IncludedDamage);
        Assert.Equal(250, summary.IncludedHits);
        Assert.Equal(new SourceDamageSummary(16671m, 733, false), summary.BySource[DamageSourceKind.Drone]);
    }

    [Fact]
    public void BuiltInCatalogClassifiesDroneAfterMarkedOverviewWithSeparators()
    {
        var path = TestLog.Require("ReplayLogs", "20260428_115930_1715128115.txt");
        var hit = CombatLogReplay.Read(File.ReadLines(path)).Events.OfType<DamageEvent>()
            .First(item => item.RawLine.Contains("UALX-3 » IL-YTR - No C-Food for me"));
        Assert.Null(hit.Weapon);
        Assert.Equal(DamageSourceKind.Drone, DamageSourceCatalog.BuiltIn.ClassifyEvent(hit));
    }
}
