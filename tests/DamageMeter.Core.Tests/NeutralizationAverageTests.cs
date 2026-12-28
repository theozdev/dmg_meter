using System.Text.Json;
using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class NeutralizationAverageTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 27, 14, 40, 13, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(12);
    private const string SmallModule = "Corpii A-Type Small Energy Neutralizer";
    private static NeutralizerCycleCatalog Cycles() => new([(SmallModule, 6m)]);
    private static NeutralizationEvent Event(DateTimeOffset at, string details, decimal amount = 100,
        CombatDirection direction = CombatDirection.Incoming) => new(at, "raw", direction, amount, details);

    private static NeutralizationEvent[] Fixture(string name) => CombatLogReplay.Read(File.ReadLines(
        TestLog.Require("Neutralization", name))).Events.OfType<NeutralizationEvent>().ToArray();

    [Theory]
    [InlineData("20261227_123703_1715128115.txt", 6, 3.0)]
    [InlineData("20261227_123703_1715128115.txt", 12, 2.5)]
    [InlineData("20261227_123703_1715128115.txt", 18, 2.0)]
    public void EstimatesObservedIncomingNeutsAsOneModuleIsTurnedOff(string file, int seconds, double expected)
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add(Fixture(file));
        var snapshot = estimator.Snapshot(Start.AddSeconds(seconds));
        var small = snapshot.BySize[NeutralizerSize.Small];

        Assert.Equal((decimal)expected, small.KnownEstimatedCount);
        Assert.Equal(0, small.UnknownCycleActivations);
        var source = Assert.Single(snapshot.Groups);
        Assert.Equal("Sentinel - Skithblatnir", source.SourceLabel);
        Assert.Equal(SmallModule, source.ModuleName);
    }

    [Fact]
    public void CountsStaggeredAndZeroEnergyActivationsInTheRealLog()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add(Fixture("20261227_123703_1715128115.txt"));
        var snapshot = estimator.Snapshot(new DateTimeOffset(2026, 12, 27, 13, 56, 16, TimeSpan.Zero));
        var small = snapshot.BySize[NeutralizerSize.Small];
        Assert.Equal(6, small.ActivationCount);
        Assert.Equal(3m, small.KnownEstimatedCount);
    }

    [Fact]
    public void OppositePerspectiveCountsOnlyTheSelectedCharactersIncomingEvents()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add(Fixture("20261227_135128_93577184.txt"));
        var snapshot = estimator.Snapshot(Start.AddSeconds(3));
        Assert.Equal(3, snapshot.BySize[NeutralizerSize.Small].ActivationCount);
        Assert.Equal("Sentinel - scubather", Assert.Single(snapshot.Groups).SourceLabel);
    }

    [Fact]
    public void KeepsUnknownCycleActivationsSeparateFromKnownEstimates()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add([
            Event(Start, $"Ship - Pilot - {SmallModule}"),
            Event(Start, "Ship - Pilot - Medium Energy Neutralizer II"),
            Event(Start, "Ship - Pilot - Mysterious Energy Neutralizer"),
            Event(Start, $"Ship - Pilot - {SmallModule}", direction: CombatDirection.Outgoing)
        ]);
        var snapshot = estimator.Snapshot(Start);

        Assert.Equal(0.5m, snapshot.BySize[NeutralizerSize.Small].KnownEstimatedCount);
        Assert.Equal(0m, snapshot.BySize[NeutralizerSize.Medium].KnownEstimatedCount);
        Assert.Equal(1, snapshot.BySize[NeutralizerSize.Medium].UnknownCycleActivations);
        Assert.Equal(1, snapshot.BySize[NeutralizerSize.Unknown].UnknownCycleActivations);
        Assert.Null(Assert.Single(snapshot.Groups, g => g.Size == NeutralizerSize.Medium).EstimatedCount);
    }

    [Fact]
    public void AddsContributionsFromDifferentSourcesAndModuleCycleTimes()
    {
        var cycles = new NeutralizerCycleCatalog([(SmallModule, 6m), ("Medium Energy Neutralizer II", 12m)]);
        var estimator = new NeutralizationRollingAverage(Window, cycles);
        estimator.Add([
            Event(Start, $"Sentinel - Pilot A - {SmallModule}"),
            Event(Start, $"Sentinel - Pilot B - {SmallModule}"),
            Event(Start, "Sentinel - Pilot B - Medium Energy Neutralizer II")
        ]);
        var snapshot = estimator.Snapshot(Start);
        Assert.Equal(1m, snapshot.BySize[NeutralizerSize.Small].KnownEstimatedCount);
        Assert.Equal(1m, snapshot.BySize[NeutralizerSize.Medium].KnownEstimatedCount);
        Assert.Equal(3, snapshot.Groups.Count);
        Assert.Contains(snapshot.Groups, group => group.SourceLabel == "Sentinel - Pilot A");
        Assert.Contains(snapshot.Groups, group => group.SourceLabel == "Sentinel - Pilot B");
    }

    [Fact]
    public void MissingModuleLabelDoesNotGuessACycleOrSize()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add([Event(Start, "An overview label without a module")]);
        var snapshot = estimator.Snapshot(Start);
        Assert.Equal(1, snapshot.BySize[NeutralizerSize.Unknown].UnknownCycleActivations);
        Assert.Null(Assert.Single(snapshot.Groups).ModuleName);
    }

    [Fact]
    public void UsesLogTimeForBoundariesAndExpiresEvenWithoutNewEvents()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add([
            Event(Start.AddSeconds(1), $"A - {SmallModule}"),
            Event(Start, $"A - {SmallModule}", 0),
            Event(Start, $"A - {SmallModule}", 0),
            Event(Start.AddSeconds(-12), $"A - {SmallModule}")
        ]);
        Assert.Equal(2, estimator.Snapshot(Start).BySize[NeutralizerSize.Small].ActivationCount);
        Assert.Equal(3, estimator.Snapshot(Start.AddSeconds(1)).BySize[NeutralizerSize.Small].ActivationCount);
        Assert.Equal(1, estimator.Snapshot(Start.AddSeconds(12)).BySize[NeutralizerSize.Small].ActivationCount);
        Assert.Equal(0, estimator.Snapshot(Start.AddSeconds(13)).BySize[NeutralizerSize.Small].ActivationCount);
    }

    [Fact]
    public void ResetClearsRecentEventsAndAllowsANewSessionClock()
    {
        var estimator = new NeutralizationRollingAverage(Window, Cycles());
        estimator.Add([Event(Start, $"A - {SmallModule}")]);
        Assert.Equal(0.5m, estimator.Snapshot(Start).BySize[NeutralizerSize.Small].KnownEstimatedCount);
        estimator.Reset();
        Assert.Equal(0m, estimator.Snapshot(Start.AddSeconds(-1)).BySize[NeutralizerSize.Small].KnownEstimatedCount);
    }

    [Fact]
    public void CycleCatalogUsesExplicitCaseInsensitiveLabelsAndValidatesConfiguration()
    {
        var catalog = NeutralizerCycleCatalog.ParseJson("{\"Medium Energy Neutralizer II\": 12.5}");
        Assert.Equal(12.5m, catalog.FindSeconds("medium energy neutralizer ii"));
        Assert.Null(catalog.FindSeconds("Heavy Energy Neutralizer II"));
        Assert.Throws<ArgumentException>(() => NeutralizerCycleCatalog.ParseJson("{\"A\":0}"));
        Assert.Throws<ArgumentException>(() => NeutralizerCycleCatalog.ParseJson("{\"A\":6,\"a\":7}"));
        Assert.Throws<JsonException>(() => NeutralizerCycleCatalog.ParseJson("[]"));
    }
}
