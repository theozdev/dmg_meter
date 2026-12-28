using System.Globalization;
using System.Text;

namespace DamageMeter.Core;

public sealed record CharacterLog(string Character, string Path, DateTimeOffset SessionStarted);

/// <summary>Finds one latest session per character using the headers of EVE game logs.</summary>
public sealed class GameLogCatalog
{
    private sealed record CachedHeader(long Length, DateTime LastWriteUtc, CharacterLog? Log);
    private readonly string _directory;
    private readonly Dictionary<string, CachedHeader> _cache = new(StringComparer.OrdinalIgnoreCase);

    public GameLogCatalog(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(directory));
    }

    public IReadOnlyList<CharacterLog> Scan()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles("*.txt"))
        {
            seen.Add(file.FullName);
            UpdateFile(file);
        }

        foreach (var path in _cache.Keys.Where(path => !seen.Contains(path)).ToArray()) _cache.Remove(path);
        return Snapshot();
    }

    /// <summary>Rechecks changed paths supplied by a directory watcher between full scans.</summary>
    public IReadOnlyList<CharacterLog> RefreshPaths(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var file = new FileInfo(path);
            if (!string.Equals(file.DirectoryName, _directory, StringComparison.OrdinalIgnoreCase)
                || !file.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)) continue;
            if (!file.Exists) _cache.Remove(file.FullName);
            else UpdateFile(file);
        }
        return Snapshot();
    }

    /// <summary>Rechecks headers of only the most recently written log files.</summary>
    public IReadOnlyList<CharacterLog> RefreshRecent(int count)
    {
        if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count));
        var recent = new DirectoryInfo(_directory).EnumerateFiles("*.txt")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenByDescending(file => file.Name, StringComparer.OrdinalIgnoreCase)
            .Take(count).Select(file => file.FullName).ToArray();
        return RefreshPaths(recent);
    }

    private void UpdateFile(FileInfo file)
    {
        try
        {
            if (_cache.TryGetValue(file.FullName, out var cached)
                && cached.Length == file.Length && cached.LastWriteUtc == file.LastWriteTimeUtc) return;
            _cache[file.FullName] = new CachedHeader(file.Length, file.LastWriteTimeUtc, ReadHeader(file.FullName));
        }
        catch (IOException) { _cache.Remove(file.FullName); }
        catch (UnauthorizedAccessException) { _cache.Remove(file.FullName); }
    }

    private IReadOnlyList<CharacterLog> Snapshot() =>
        _cache.Values.Select(item => item.Log).OfType<CharacterLog>()
            .GroupBy(item => item.Character, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(item => item.SessionStarted)
                .ThenByDescending(item => item.Path, StringComparer.OrdinalIgnoreCase).First())
            .OrderBy(item => item.Character, StringComparer.OrdinalIgnoreCase).ToArray();

    private static CharacterLog? ReadHeader(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ReadHeader(stream, path);
    }

    internal void Invalidate(string path) => _cache.Remove(path);

    internal static CharacterLog? ReadHeader(FileStream stream, string path)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        string? character = null;
        DateTimeOffset? session = null;
        var ambiguous = false;
        for (var i = 0; i < 20 && reader.ReadLine() is { } line; i++)
        {
            line = line.Trim().TrimStart('\uFEFF');
            if (line.StartsWith('[')) break;
            if (line.StartsWith("Listener:", StringComparison.OrdinalIgnoreCase))
            {
                var name = line["Listener:".Length..].Trim();
                if (name.Length == 0) continue;
                if (character is not null && !character.Equals(name, StringComparison.OrdinalIgnoreCase)) ambiguous = true;
                character ??= name;
            }
            else if (line.StartsWith("Session Started:", StringComparison.OrdinalIgnoreCase)
                && DateTimeOffset.TryParseExact(line["Session Started:".Length..].Trim(), "yyyy.MM.dd HH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
                session = parsed;
        }
        return !ambiguous && character is not null && session is not null
            ? new CharacterLog(character, path, session.Value) : null;
    }
}
