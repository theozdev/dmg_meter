namespace DamageMeter.Core;

public enum LiveMonitorStatus
{
    SelectCharacter,
    Waiting,
    Watching
}

public sealed record LiveMonitorUpdate(
    IReadOnlyList<CharacterLog> Characters,
    LiveMonitorStatus Status,
    string? ActivePath,
    bool Reset,
    IReadOnlyList<CombatEvent> Events,
    int UnrecognizedLines,
    int DroppedLines,
    bool HasMore = false);

/// <summary>Polls sequentially on a worker; no UI or wall-clock dependency.</summary>
public sealed class LiveLogMonitor
{
    private readonly GameLogCatalog _catalog;
    private string? _selected;
    private long _selectionRevision;
    private string? _path;
    private LiveLogTail? _tail;
    private IReadOnlyList<CharacterLog> _characters = [];
    private DateTimeOffset? _latestSession;
    private string? _latestSessionPath;
    private bool _initialized;

    public LiveLogMonitor(string directory) => _catalog = new GameLogCatalog(directory);

    public LiveMonitorUpdate Poll(string? selectedCharacter, bool refreshCatalog = true, long selectionRevision = 0)
    {
        // A revision also distinguishes deselect/reselect when both occur between polls.
        var changedCharacter = _selectionRevision != selectionRevision ||
                               !string.Equals(_selected, selectedCharacter, StringComparison.OrdinalIgnoreCase);
        if (changedCharacter)
        {
            _selectionRevision = selectionRevision;
            _selected = selectedCharacter;
            _path = null;
            _tail = null;
            _latestSession = null;
            _latestSessionPath = null;
        }

        // Client discovery supplies the selector, so no log scan is needed until
        // there is a character to match. Still forget the previous tail above.
        if (string.IsNullOrWhiteSpace(selectedCharacter))
            return new(_characters, LiveMonitorStatus.SelectCharacter, null, changedCharacter, [], 0, 0);

        if (!_initialized || refreshCatalog)
        {
            try
            {
                _characters = _initialized ? _catalog.RefreshRecent(10) : _catalog.Scan();
                _initialized = true;
            }
            catch (DirectoryNotFoundException) { _characters = []; }
        }
        var characters = _characters;

        var selected = characters.FirstOrDefault(item => item.Character.Equals(selectedCharacter, StringComparison.OrdinalIgnoreCase));
        if (selected is null || IsOlderThanLastSession(selected))
        {
            // Keep the cursor in case the same file is only temporarily unavailable.
            return new(characters, LiveMonitorStatus.Waiting, _path, changedCharacter, [], 0, 0);
        }

        if (_tail is null || !string.Equals(_path, selected.Path, StringComparison.OrdinalIgnoreCase))
        {
            _path = selected.Path;
            // Explicitly selecting a character ignores pre-existing history. A later
            // session for the same selected character is read from its beginning.
            _tail = new LiveLogTail(_path, startAtEnd: changedCharacter);
        }

        var batch = _tail.Poll();
        if (!batch.IsAvailable)
            return new(characters, LiveMonitorStatus.Waiting, _path, changedCharacter, [], 0, 0);

        // Validate the header from the same open handle used by the tail. A file
        // replaced between scans must never be attributed to the old character.
        if (batch.NewGeneration && (batch.Header is null ||
            !batch.Header.Character.Equals(selectedCharacter, StringComparison.OrdinalIgnoreCase) || IsOlderThanLastSession(batch.Header)))
        {
            _catalog.Invalidate(selected.Path);
            _tail = null;
            _path = null;
            return new(characters, LiveMonitorStatus.Waiting, null, true, [], 0, batch.DroppedLines);
        }

        if (batch.NewGeneration && batch.Header is { } header)
        {
            _latestSession = header.SessionStarted;
            _latestSessionPath = header.Path;
        }

        var replay = CombatLogReplay.Read(batch.Lines);
        return new(characters, LiveMonitorStatus.Watching, _path,
            changedCharacter || batch.NewGeneration, replay.Events, replay.UnrecognizedCombatLines.Count, batch.DroppedLines, batch.HasMore);
    }

    private bool IsOlderThanLastSession(CharacterLog candidate) => _latestSession is { } latest &&
        (candidate.SessionStarted < latest || candidate.SessionStarted == latest &&
            StringComparer.OrdinalIgnoreCase.Compare(candidate.Path, _latestSessionPath) < 0);
}
