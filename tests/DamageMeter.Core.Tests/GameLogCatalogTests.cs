using System.Text;
using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public sealed class GameLogCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DamageMeterCatalogTests", Guid.NewGuid().ToString("N"));

    public GameLogCatalogTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void FindsNewestSessionForEachCharacterWithoutMixingThem()
    {
        Write("a.txt", "Pilot A", "2026.01.01 10:00:00");
        var newest = Write("b.txt", "Pilot A", "2026.01.01 11:00:00");
        var other = Write("c.txt", "Pilot B", "2026.01.01 09:00:00");
        // A log's latest write time is not its session start time.
        File.SetLastWriteTimeUtc(Path.Combine(_directory, "a.txt"), DateTime.UtcNow.AddMinutes(1));

        var catalog = new GameLogCatalog(_directory);
        var characters = catalog.Scan();
        Assert.Equal(2, characters.Count);
        Assert.Equal(newest, characters.Single(x => x.Character == "Pilot A").Path);
        Assert.Equal(other, characters.Single(x => x.Character == "Pilot B").Path);
    }

    [Fact]
    public void IncompleteHeaderCanBecomeSelectableOnALaterScan()
    {
        var path = Path.Combine(_directory, "new.txt");
        File.WriteAllText(path, "Gamelog\nSession Started: 2026.01.01 10:00:00\n");
        var catalog = new GameLogCatalog(_directory);
        Assert.Empty(catalog.Scan());

        File.AppendAllText(path, "Listener: Pilot A\n");
        Assert.Equal("Pilot A", Assert.Single(catalog.Scan()).Character);
    }

    [Fact]
    public void DoesNotUseFilesWithConflictingListenersOrMissingTimestamps()
    {
        File.WriteAllText(Path.Combine(_directory, "conflict.txt"),
            "Gamelog\nListener: Pilot A\nListener: Pilot B\nSession Started: 2026.01.01 10:00:00\n");
        File.WriteAllText(Path.Combine(_directory, "missing.txt"), "Gamelog\nListener: Pilot A\n");
        Assert.Empty(new GameLogCatalog(_directory).Scan());
    }

    [Fact]
    public void ReadsUtf16HeadersAndUpdatesAfterDeletion()
    {
        var path = Path.Combine(_directory, "wide.txt");
        File.WriteAllText(path, "Gamelog\nListener: Pilot A\nSession Started: 2026.01.01 10:00:00\n", Encoding.Unicode);
        var catalog = new GameLogCatalog(_directory);
        Assert.Equal("Pilot A", Assert.Single(catalog.Scan()).Character);
        File.Delete(path);
        Assert.Empty(catalog.Scan());
    }

    [Fact]
    public void CanUpdateCreatedChangedAndDeletedFilesWithoutRescanningTheFolder()
    {
        var catalog = new GameLogCatalog(_directory);
        Assert.Empty(catalog.Scan());
        var path = Path.Combine(_directory, "new.txt");
        File.WriteAllText(path, "Gamelog\nSession Started: 2026.01.01 10:00:00\n");
        Assert.Empty(catalog.RefreshPaths([path]));
        File.AppendAllText(path, "Listener: Pilot A\n");
        Assert.Equal("Pilot A", Assert.Single(catalog.RefreshPaths([path])).Character);
        File.Delete(path);
        Assert.Empty(catalog.RefreshPaths([path]));
    }

    [Fact]
    public void RecentRefreshReadsOnlyTheRequestedNumberOfNewestFiles()
    {
        var catalog = new GameLogCatalog(_directory);
        Assert.Empty(catalog.Scan());
        var baseTime = DateTime.UtcNow.AddMinutes(-20);
        for (var i = 0; i < 11; i++)
        {
            var path = Write($"{i:00}.txt", $"Pilot {i}", "2026.01.01 10:00:00");
            File.SetLastWriteTimeUtc(path, baseTime.AddMinutes(i));
        }

        var result = catalog.RefreshRecent(10);
        Assert.Equal(10, result.Count);
        Assert.DoesNotContain(result, item => item.Character == "Pilot 0");
        Assert.Contains(result, item => item.Character == "Pilot 10");
    }

    private string Write(string file, string character, string session)
    {
        var path = Path.Combine(_directory, file);
        File.WriteAllText(path, $"Gamelog\nListener: {character}\nSession Started: {session}\n---\n");
        return path;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
