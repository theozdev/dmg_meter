using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public sealed class LiveLogMonitorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DamageMeterMonitorTests", Guid.NewGuid().ToString("N"));

    public LiveLogMonitorTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void DefersTheFirstLogScanUntilACharacterIsSelected()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var monitor = new LiveLogMonitor(_directory);
        var beforeSelection = monitor.Poll(null);
        Assert.Equal(LiveMonitorStatus.SelectCharacter, beforeSelection.Status);
        Assert.Empty(beforeSelection.Characters);

        var selected = monitor.Poll("Pilot A", refreshCatalog: false);
        Assert.Equal(LiveMonitorStatus.Watching, selected.Status);
        Assert.Equal(path, selected.ActivePath);
        Assert.Empty(selected.Events);
    }

    [Fact]
    public void ClearingAndReselectingACharacterStartsAtTheEndOfItsLog()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        monitor.Poll(null);
        File.AppendAllText(path, Hit(2, 200));
        var reselected = monitor.Poll("Pilot A", refreshCatalog: false);
        Assert.True(reselected.Reset);
        Assert.Empty(reselected.Events);
        File.AppendAllText(path, Hit(3, 300));
        Assert.Equal(300m, Assert.IsType<DamageEvent>(Assert.Single(monitor.Poll("Pilot A", refreshCatalog: false).Events)).Amount);
    }

    [Fact]
    public void ReselectingTheSameCharacterBetweenPollsStartsAtTheEndOfItsLog()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A", selectionRevision: 1);
        File.AppendAllText(path, Hit(2, 200));
        // Revision changes even if the intermediate deselection was never polled.
        var reselected = monitor.Poll("Pilot A", refreshCatalog: false, selectionRevision: 3);
        Assert.True(reselected.Reset);
        Assert.Empty(reselected.Events);
        File.AppendAllText(path, Hit(3, 300));
        Assert.Equal(300m, Assert.IsType<DamageEvent>(Assert.Single(monitor.Poll("Pilot A", false, 3).Events)).Amount);
    }

    [Fact]
    public void FollowsOnlySelectedCharactersNewestSessionAndNeverReplaysTheInitialHistory()
    {
        var a = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var b = Write("b.txt", "Pilot B", "2026.01.01 10:01:00", Hit(1, 900));
        var monitor = new LiveLogMonitor(_directory);

        var attached = monitor.Poll("Pilot A");
        Assert.Equal(LiveMonitorStatus.Watching, attached.Status);
        Assert.True(attached.Reset);
        Assert.Empty(attached.Events);
        File.AppendAllText(a, Hit(2, 200));
        File.AppendAllText(b, Hit(2, 999));
        var appended = monitor.Poll("Pilot A");
        Assert.False(appended.Reset);
        Assert.Equal(200m, Assert.IsType<DamageEvent>(Assert.Single(appended.Events)).Amount);
        Assert.Empty(monitor.Poll("Pilot A").Events);

        Write("b2.txt", "Pilot B", "2026.01.01 10:02:00", Hit(3, 500));
        Assert.Equal(a, monitor.Poll("Pilot A").ActivePath);
        var a2 = Write("a2.txt", "Pilot A", "2026.01.01 10:03:00", Hit(4, 300));
        var rotated = monitor.Poll("Pilot A");
        Assert.Equal(a2, rotated.ActivePath);
        Assert.True(rotated.Reset);
        Assert.Equal(300m, Assert.IsType<DamageEvent>(Assert.Single(rotated.Events)).Amount);
        Assert.Empty(monitor.Poll("Pilot A").Events);
    }

    [Fact]
    public void ChangingCharacterStartsAtTheEndOfThatCharactersLog()
    {
        Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var b = Write("b.txt", "Pilot B", "2026.01.01 10:01:00", Hit(1, 900));
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        var switched = monitor.Poll("Pilot B");
        Assert.True(switched.Reset);
        Assert.Empty(switched.Events);
        File.AppendAllText(b, Hit(2, 400));
        Assert.Equal(400m, Assert.IsType<DamageEvent>(Assert.Single(monitor.Poll("Pilot B").Events)).Amount);
    }

    [Fact]
    public void ReportsWaitingWhenSelectedCharacterLogDisappears()
    {
        var file = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        File.Delete(file);
        var missing = monitor.Poll("Pilot A");
        Assert.Equal(LiveMonitorStatus.Waiting, missing.Status);
        Assert.Empty(missing.Events);
    }

    [Fact]
    public void DoesNotFallBackToAnOlderSessionWhenTheNewestLogDisappears()
    {
        Write("old.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var newest = Write("new.txt", "Pilot A", "2026.01.01 11:00:00", Hit(2, 200));
        var monitor = new LiveLogMonitor(_directory);
        Assert.Equal(newest, monitor.Poll("Pilot A").ActivePath);

        File.Delete(newest);
        var result = monitor.Poll("Pilot A");
        Assert.Equal(LiveMonitorStatus.Waiting, result.Status);
        Assert.Empty(result.Events);
    }

    [Fact]
    public void CanPollTheOpenFileWithoutRescanningTheDirectory()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        File.AppendAllText(path, Hit(1, 100));
        var result = monitor.Poll("Pilot A", refreshCatalog: false);
        Assert.Equal(100m, Assert.IsType<DamageEvent>(Assert.Single(result.Events)).Amount);
    }

    [Fact]
    public void DiscoversANewSessionFromRecentLogsWithoutAFullRescan()
    {
        Write("a.txt", "Pilot A", "2026.01.01 10:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        var newer = Write("new.txt", "Pilot A", "2026.01.01 11:00:00", Hit(1, 200));

        var result = monitor.Poll("Pilot A", refreshCatalog: true);

        Assert.Equal(newer, result.ActivePath);
        Assert.True(result.Reset);
        Assert.Equal(200m, Assert.IsType<DamageEvent>(Assert.Single(result.Events)).Amount);
    }

    [Fact]
    public void ANewFileForAWaitingSelectedCharacterIsReadFromTheBeginning()
    {
        var monitor = new LiveLogMonitor(_directory);
        Assert.Equal(LiveMonitorStatus.Waiting, monitor.Poll("Pilot A").Status);
        Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var started = monitor.Poll("Pilot A");
        Assert.Equal(LiveMonitorStatus.Watching, started.Status);
        Assert.Equal(100m, Assert.IsType<DamageEvent>(Assert.Single(started.Events)).Amount);
    }

    [Fact]
    public void ReplacedFileCannotLeakAnotherCharactersEventsThroughAStaleCatalogEntry()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", Hit(1, 100));
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        var timestamp = File.GetLastWriteTimeUtc(path);
        var replacement = Write("replacement.tmp", "Pilot B", "2026.01.01 10:00:00", Hit(1, 900));
        File.SetLastWriteTimeUtc(replacement, timestamp);
        File.Move(replacement, path, overwrite: true);

        var result = monitor.Poll("Pilot A");
        Assert.Equal(LiveMonitorStatus.Waiting, result.Status);
        Assert.Empty(result.Events);
        Assert.Empty(monitor.Poll("Pilot A").Events);
    }

    [Fact]
    public void LiveReaderProducesTheSameEventsAsReplayingTheAppendedRealLines()
    {
        var source = TestLog.Require("ReplayLogs", "20260418_194843_1715128115.txt");
        var lines = File.ReadLines(source).Where(line => CombatEventParser.Parse(line) is not null).Take(25).ToArray();
        Assert.Equal(25, lines.Length);
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        File.AppendAllText(path, string.Join("\n", lines) + "\n");

        var live = monitor.Poll("Pilot A").Events;
        var replay = CombatLogReplay.Read(lines).Events;
        Assert.Equal(replay, live);
        Assert.Empty(monitor.Poll("Pilot A").Events);
    }

    [Fact]
    public void LiveReaderEmitsIncomingAndOutgoingNeutralizationWithoutCombiningThem()
    {
        var path = Write("a.txt", "Pilot A", "2026.01.01 10:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        monitor.Poll("Pilot A");
        File.AppendAllText(path,
            "[ 2026.01.01 10:00:01 ] (combat) <color=0xffe57f7f><b>600 GJ</b> energy neutralized Target - Heavy Energy Neutralizer II\n" +
            "[ 2026.01.01 10:00:01 ] (combat) <color=0xff7fffff><b>360 GJ</b> energy neutralized Target - Medium Energy Neutralizer II\n");

        var events = monitor.Poll("Pilot A", refreshCatalog: false).Events;
        Assert.Collection(events,
            item => { var value = Assert.IsType<NeutralizationEvent>(item); Assert.Equal(CombatDirection.Incoming, value.Direction); Assert.Equal(600m, value.EnergyGJ); },
            item => { var value = Assert.IsType<NeutralizationEvent>(item); Assert.Equal(CombatDirection.Outgoing, value.Direction); Assert.Equal(360m, value.EnergyGJ); });
    }

    [Theory]
    [InlineData("reported_20261227_123703_1715128115.txt", 1.5, 0)]
    [InlineData("reported_20261227_135128_93577184.txt", 3, 1.5)]
    public void LiveReaderFeedsReportedCombatLinesIntoTheIncomingEstimate(string file, double first, double later)
    {
        var source = TestLog.Require("Neutralization", file);
        var lines = File.ReadAllLines(source);
        Assert.NotEmpty(lines);
        var path = Write("a.txt", "Pilot A", "2026.12.27 16:00:00", "");
        var monitor = new LiveLogMonitor(_directory);
        Assert.Equal(LiveMonitorStatus.Watching, monitor.Poll("Pilot A").Status);
        File.AppendAllLines(path, lines);
        var update = monitor.Poll("Pilot A", refreshCatalog: false);

        var cycles = new NeutralizerCycleCatalog([("Corpii A-Type Small Energy Neutralizer", 6m)]);
        var estimator = new NeutralizationRollingAverage(TimeSpan.FromSeconds(12), cycles);
        estimator.Add(update.Events.OfType<NeutralizationEvent>());
        var at = new DateTimeOffset(2026, 12, 27, 16, 28, 42, TimeSpan.Zero);
        Assert.Equal((decimal)first, estimator.Snapshot(at).BySize[NeutralizerSize.Small].KnownEstimatedCount);
        Assert.Equal((decimal)later, estimator.Snapshot(at.AddSeconds(18)).BySize[NeutralizerSize.Small].KnownEstimatedCount);
    }

    private string Write(string file, string character, string session, string events)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, $"Gamelog\nListener: {character}\nSession Started: {session}\n---\n" + events);
        return path;
    }

    private static string Hit(int second, int amount) =>
        $"[ 2026.01.01 10:00:{second:00} ] (combat) {amount} to target - gun - Hits\n";

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
