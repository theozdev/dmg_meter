using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class ReplayPlaybackTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
    private static readonly DamageSourceCatalog Catalog = new([]);
    private static readonly DamageFilter Filter = new([]);

    private static DamageEvent Hit(int second, CombatDirection direction, decimal amount)
        => new(Start.AddSeconds(second), "raw", direction, amount, "target", "weapon", "Hits");

    private static ReplayPlayback Create() => new(
        [Hit(20, CombatDirection.Incoming, 80), Hit(0, CombatDirection.Outgoing, 100)],
        TimeSpan.FromSeconds(10), Catalog, Filter);

    [Fact]
    public void StartsAtFirstEventAndIncludesAnIdleWindowAtTheEnd()
    {
        var playback = Create();
        Assert.Equal(Start, playback.Start);
        Assert.Equal(Start.AddSeconds(30), playback.End);
        Assert.Equal(TimeSpan.FromSeconds(30), playback.Duration);
        Assert.Equal(100m, playback.Snapshot.Outgoing.TotalDamage);
        Assert.Equal(0m, playback.Snapshot.Incoming.TotalDamage);
        Assert.False(playback.IsPlaying);
    }

    [Fact]
    public void AdvancesOnlyWhilePlayingAndAppliesSpeed()
    {
        var playback = Create();
        playback.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(Start, playback.Current);

        playback.Play();
        playback.Speed = 4;
        playback.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(Start.AddSeconds(8), playback.Current);
        playback.Pause();
        playback.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(Start.AddSeconds(8), playback.Current);
    }

    [Fact]
    public void SeekingRecalculatesPastAndFutureWithoutChangingEvents()
    {
        var playback = Create();
        playback.Seek(TimeSpan.FromSeconds(21));
        Assert.Equal(80m, playback.Snapshot.Incoming.TotalDamage);
        Assert.Equal(8m, playback.Snapshot.Incoming.RollingDps);
        playback.Seek(TimeSpan.FromSeconds(5));
        Assert.Equal(0m, playback.Snapshot.Incoming.TotalDamage);
        Assert.Equal(100m, playback.Snapshot.Outgoing.TotalDamage);
        Assert.Equal(10m, playback.Snapshot.Outgoing.RollingDps);
    }

    [Fact]
    public void EndsWithZeroDpsAndCanRestart()
    {
        var playback = Create();
        playback.Play();
        playback.Advance(TimeSpan.FromHours(1));
        Assert.False(playback.IsPlaying);
        Assert.Equal(playback.End, playback.Current);
        Assert.Equal(0m, playback.Snapshot.Incoming.RollingDps);
        Assert.Equal(0m, playback.Snapshot.Outgoing.RollingDps);
        playback.Play();
        Assert.True(playback.IsPlaying);
        Assert.Equal(playback.Start, playback.Current);
    }

    [Fact]
    public void SeekClampsToTheReplayRange()
    {
        var playback = Create();
        playback.Seek(TimeSpan.FromSeconds(-1));
        Assert.Equal(playback.Start, playback.Current);
        playback.Seek(TimeSpan.FromHours(1));
        Assert.Equal(playback.End, playback.Current);
    }

    [Fact]
    public void RejectsEmptyEventsAndInvalidPlaybackSpeeds()
    {
        Assert.Throws<ArgumentException>(() => new ReplayPlayback([], TimeSpan.FromSeconds(10), Catalog, Filter));
        var playback = Create();
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Speed = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Speed = double.NaN);
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Advance(TimeSpan.FromTicks(-1)));
    }

    [Fact]
    public void CanSeekThroughARealLogAndSeeIdleDps()
    {
        var path = TestLog.Require("ReplayLogs", "20260418_194843_1715128115.txt");
        var replay = CombatLogReplay.Read(File.ReadLines(path));
        var playback = new ReplayPlayback(replay.Events, TimeSpan.FromSeconds(10), Catalog, Filter);
        var at = new DateTimeOffset(2026, 4, 18, 20, 56, 0, TimeSpan.Zero);
        playback.Seek(at - playback.Start);
        Assert.Equal(46.2m, playback.Snapshot.Outgoing.RollingDps);
        Assert.Equal(194.3m, playback.Snapshot.Incoming.RollingDps);
        playback.Seek(playback.Duration);
        Assert.Equal(0m, playback.Snapshot.Incoming.RollingDps);
        Assert.Equal(0m, playback.Snapshot.Outgoing.RollingDps);
    }
}
