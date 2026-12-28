using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class CombatLogReplayTests
{
    [Fact]
    public void SeparatesHitsKnownEventsAndUnknownCombatLines()
    {
        const string hit = "[ 2026.12.19 18:07:42 ] (combat) <b>2362</b> to WarmVodka - Mega Pulse Laser II - Hits";
        const string incoming = "[ 2026.12.19 18:08:59 ] (combat) <b>41</b> from WarmVodka - Acolyte II - Hits";
        const string miss = "[ 2026.12.19 18:08:39 ] (combat) Your group of Mega Pulse Laser II misses ELF 85Level completely - Mega Pulse Laser II";
        const string unknown = "[ 2026.12.19 18:08:40 ] (combat) Unknown new combat event";
        const string notification = "[ 2026.12.19 18:08:37 ] (notify) Ship stopping";

        var result = CombatLogReplay.Read([notification, hit, incoming, miss, unknown]);

        Assert.Collection(result.Events,
            item => Assert.Equal(hit, Assert.IsType<DamageEvent>(item).RawLine),
            item => Assert.Equal(incoming, Assert.IsType<DamageEvent>(item).RawLine),
            item => Assert.Equal(miss, Assert.IsType<MissEvent>(item).RawLine));
        Assert.Empty(result.KnownCombatLines);
        var unrecognized = Assert.Single(result.UnrecognizedCombatLines);
        Assert.Equal(5, unrecognized.LineNumber);
        Assert.Equal(unknown, unrecognized.Text);
    }

    [Theory]
    [InlineData("[ 2026.12.19 16:04:37 ] (combat) <b>Warp scramble attempt</b> from Elder Blood Follower to Orthrus", CombatEventKind.WarpScrambleAttempt)]
    [InlineData("[ 2026.12.19 18:08:35 ] (combat) <b>Warp disruption attempt</b> from Omen Navy Issue to Vexor", CombatEventKind.WarpDisruptionAttempt)]
    public void ClassifiesKnownEventsFromExamples(string line, CombatEventKind expected)
    {
        var result = CombatLogReplay.Read([line]);
        Assert.Equal(expected, Assert.Single(result.KnownCombatLines).Kind);
        Assert.Empty(result.Events);
        Assert.Empty(result.UnrecognizedCombatLines);
    }

    [Theory]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) 55 to target - gun - Unknown impact")]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) 55 from target - gun - Unknown impact")]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) Your group misses completely")]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) Warp scramble attempt")]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) Strange energy neutralized event")]
    public void LeavesUnknownOrIncompleteMessagesUnrecognized(string line)
    {
        var result = CombatLogReplay.Read([line]);
        Assert.Empty(result.Events);
        Assert.Empty(result.KnownCombatLines);
        Assert.Equal(line, Assert.Single(result.UnrecognizedCombatLines).Text);
    }

    [Theory]
    [InlineData("20261219_155532_1715128115.txt", 983, 73576, 156, 19094, 65, 68, 5, 14, 0, 0)]
    [InlineData("20261219_174837_1715128115.txt", 14, 19090, 28, 3261, 28, 6, 3, 5, 3, 0)]
    [InlineData("20260418_194843_1715128115.txt", 621, 155519, 212, 27416, 57, 48, 25, 72, 20, 38)]
    [InlineData("20260428_115930_1715128115.txt", 2198, 386263, 1243, 82077, 227, 45, 72, 25, 96, 127)]
    public void ClassifiesKnownCombatEntriesInRealLogs(
        string file, int hits, int outgoingDamage, int incoming, int incomingDamage, int incomingMiss, int outgoingMiss,
        int scramble, int disruption, int neutralization, int unrecognized)
    {
        string path = TestLog.Require("ReplayLogs", file);
        var result = CombatLogReplay.Read(File.ReadLines(path));

        Assert.Equal(hits, result.Events.OfType<DamageEvent>().Count(x => x.Direction == CombatDirection.Outgoing));
        Assert.Equal(incoming, result.Events.OfType<DamageEvent>().Count(x => x.Direction == CombatDirection.Incoming));
        Assert.Equal(outgoingDamage, result.Events.OfType<DamageEvent>().Where(x => x.Direction == CombatDirection.Outgoing).Sum(x => x.Amount));
        Assert.Equal(incomingDamage, result.Events.OfType<DamageEvent>().Where(x => x.Direction == CombatDirection.Incoming).Sum(x => x.Amount));
        Assert.Equal(incomingMiss, result.Events.OfType<MissEvent>().Count(x => x.Direction == CombatDirection.Incoming));
        Assert.Equal(outgoingMiss, result.Events.OfType<MissEvent>().Count(x => x.Direction == CombatDirection.Outgoing));
        Assert.Equal(scramble, result.KnownCombatLines.Count(x => x.Kind == CombatEventKind.WarpScrambleAttempt));
        Assert.Equal(disruption, result.KnownCombatLines.Count(x => x.Kind == CombatEventKind.WarpDisruptionAttempt));
        Assert.Equal(neutralization, result.Events.OfType<NeutralizationEvent>().Count());
        Assert.Equal(unrecognized, result.UnrecognizedCombatLines.Count);
    }

    [Fact]
    public void MarkupCanClassifyAnAmbiguousTargetWithoutChangingTheParsedEvent()
    {
        var path = TestLog.Require("ReplayLogs", "20260428_115930_1715128115.txt");
        var result = CombatLogReplay.Read(File.ReadLines(path));
        var hit = result.Events.OfType<DamageEvent>().First(x => x.RawLine.Contains("UALX-3 » IL-YTR - No C-Food for me"));

        Assert.Equal(15m, hit.Amount);
        Assert.Null(hit.Counterparty);
        Assert.Null(hit.Weapon);
        Assert.Contains("No C-Food for me", hit.UnresolvedDetails);
        Assert.EndsWith(" - Warrior II", hit.UnresolvedDetails);

        var summary = DamageAnalysis.Summarize([hit], new DamageSourceCatalog([("Warrior II", DamageSourceKind.Drone)]),
            new DamageFilter([DamageSourceKind.Drone]));
        Assert.Equal(0m, summary.IncludedDamage);
        Assert.Equal(new SourceDamageSummary(15m, 1, false), summary.BySource[DamageSourceKind.Drone]);
    }

    [Fact]
    public void UnmarkedAmbiguousTargetDoesNotGuessItsWeaponSource()
    {
        const string line = "[ 2026.04.28 21:07:24 ] (combat) <b>15</b> to Target - extra label - Warrior II - Hits";
        var hit = Assert.IsType<DamageEvent>(CombatEventParser.Parse(line));
        Assert.Null(hit.Weapon);
        var catalog = new DamageSourceCatalog([("Warrior II", DamageSourceKind.Drone)]);
        Assert.Equal(DamageSourceKind.Unknown, catalog.ClassifyEvent(hit));
    }

    [Theory]
    [InlineData("20260418_194843_1715128115.txt", 37, 0, 1)]
    [InlineData("20260428_115930_1715128115.txt", 67, 60, 0)]
    public void UnsupportedEventTypesRemainVisibleInNewFixtures(string file, int shieldRepairs, int capacitorTransfers, int jams)
    {
        var path = TestLog.Require("ReplayLogs", file);
        var unrecognized = CombatLogReplay.Read(File.ReadLines(path)).UnrecognizedCombatLines;

        Assert.Equal(shieldRepairs, unrecognized.Count(x => x.Text.Contains("remote shield boosted")));
        Assert.Equal(capacitorTransfers, unrecognized.Count(x => x.Text.Contains("remote capacitor transmitted")));
        Assert.Equal(jams, unrecognized.Count(x => x.Text.Contains("jammed")));
        Assert.Equal(shieldRepairs + capacitorTransfers + jams, unrecognized.Count);
    }

    [Theory]
    [InlineData("20260418_194843_1715128115.txt", "2026-04-18T20:56:00Z", 127187, 22255, 46.2, 194.3)]
    [InlineData("20260428_115930_1715128115.txt", "2026-04-28T21:07:24Z", 199296, 82000, 6.0, 0.0)]
    public void CalculatesRollingStatisticsInNewReplayFixtures(
        string file, string timestamp, int outgoing, int incoming, double outgoingDps, double incomingDps)
    {
        var path = TestLog.Require("ReplayLogs", file);
        var events = CombatLogReplay.Read(File.ReadLines(path)).Events;
        var at = DateTimeOffset.Parse(timestamp, System.Globalization.CultureInfo.InvariantCulture);
        var snapshot = CombatStatistics.Calculate(events, at, TimeSpan.FromSeconds(10), new DamageSourceCatalog([]), new DamageFilter([]));

        Assert.Equal(outgoing, snapshot.Outgoing.TotalDamage);
        Assert.Equal(incoming, snapshot.Incoming.TotalDamage);
        Assert.Equal((decimal)outgoingDps, snapshot.Outgoing.RollingDps);
        Assert.Equal((decimal)incomingDps, snapshot.Incoming.RollingDps);
    }

    [Fact]
    public void CalculatesRollingStatisticsAtATimestampInARealReplay()
    {
        var path = TestLog.Require("ReplayLogs", "20261219_174837_1715128115.txt");
        var events = CombatLogReplay.Read(File.ReadLines(path)).Events;
        var at = new DateTimeOffset(2026, 12, 19, 18, 9, 10, TimeSpan.Zero);
        var snapshot = CombatStatistics.Calculate(events, at, TimeSpan.FromSeconds(10), new DamageSourceCatalog([]), new DamageFilter([]));

        Assert.Equal(6670m, snapshot.Outgoing.TotalDamage);
        Assert.Equal(0m, snapshot.Outgoing.RollingDps);
        Assert.Equal(6, snapshot.Outgoing.MissCount);
        Assert.Equal(888m, snapshot.Incoming.TotalDamage);
        Assert.Equal(84.7m, snapshot.Incoming.RollingDps);
        Assert.Equal(10, snapshot.Incoming.MissCount);
    }

    [Theory]
    [InlineData("20260418_194843_1715128115.txt", 18, 7814, 2, 1200)]
    [InlineData("20260428_115930_1715128115.txt", 95, 17039, 1, 600)]
    public void ParsesNeutralizationDirectionsAndEnergyInRealLogs(
        string file, int outgoingCount, int outgoingEnergy, int incomingCount, int incomingEnergy)
    {
        var path = TestLog.Require("ReplayLogs", file);
        var events = CombatLogReplay.Read(File.ReadLines(path)).Events.OfType<NeutralizationEvent>().ToArray();
        var outgoing = events.Where(item => item.Direction == CombatDirection.Outgoing).ToArray();
        var incoming = events.Where(item => item.Direction == CombatDirection.Incoming).ToArray();
        Assert.Equal(outgoingCount, outgoing.Length);
        Assert.Equal(outgoingEnergy, outgoing.Sum(item => item.EnergyGJ));
        Assert.Equal(incomingCount, incoming.Length);
        Assert.Equal(incomingEnergy, incoming.Sum(item => item.EnergyGJ));
        Assert.All(incoming, item => Assert.Equal(NeutralizerSize.Heavy, item.Size));
    }
}
