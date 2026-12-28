namespace DamageMeter.Core;

public sealed record NeutralizerSizeAverage(decimal KnownEstimatedCount, int ActivationCount, int UnknownCycleActivations);
public sealed record NeutralizerGroupAverage(string? SourceLabel, string? ModuleName, NeutralizerSize Size,
    int ActivationCount, decimal? CycleSeconds, decimal? EstimatedCount);
public sealed record NeutralizationAverageSnapshot(
    IReadOnlyDictionary<NeutralizerSize, NeutralizerSizeAverage> BySize,
    IReadOnlyList<NeutralizerGroupAverage> Groups);

/// <summary>
/// Rolling, timestamp-based estimate of incoming cycling modules. Snapshot times
/// should advance; old events are discarded as the window advances.
/// </summary>
public sealed class NeutralizationRollingAverage
{
    public static TimeSpan DefaultWindow { get; } = TimeSpan.FromSeconds(12);
    private readonly TimeSpan _window;
    private readonly decimal _windowSeconds;
    private readonly NeutralizerCycleCatalog _cycles;
    private readonly List<NeutralizationEvent> _events = [];

    public NeutralizationRollingAverage(TimeSpan window, NeutralizerCycleCatalog cycles)
    {
        if (window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(window));
        ArgumentNullException.ThrowIfNull(cycles);
        _window = window;
        _windowSeconds = (decimal)window.Ticks / TimeSpan.TicksPerSecond;
        _cycles = cycles;
    }

    public void Add(IEnumerable<NeutralizationEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        _events.AddRange(events.Where(item => item.Direction == CombatDirection.Incoming));
    }

    public NeutralizationAverageSnapshot Snapshot(DateTimeOffset at)
    {
        var start = at - _window;
        _events.RemoveAll(item => item.Timestamp <= start);

        var groups = _events.Where(item => item.Timestamp <= at)
            .Select(item => (Event: item, Label: item.Label))
            .GroupBy(item => (item.Label.SourceLabel, item.Label.ModuleName, item.Event.Size))
            .Select(group =>
            {
                var seconds = _cycles.FindSeconds(group.Key.ModuleName);
                var count = group.Count();
                return new NeutralizerGroupAverage(group.Key.SourceLabel, group.Key.ModuleName, group.Key.Size,
                    count, seconds, seconds is { } known ? count * known / _windowSeconds : null);
            }).ToArray();

        var sizes = Enum.GetValues<NeutralizerSize>().ToDictionary(size => size, size =>
        {
            var matching = groups.Where(group => group.Size == size).ToArray();
            return new NeutralizerSizeAverage(matching.Sum(group => group.EstimatedCount ?? 0m),
                matching.Sum(group => group.ActivationCount),
                matching.Where(group => group.CycleSeconds is null).Sum(group => group.ActivationCount));
        });
        return new NeutralizationAverageSnapshot(sizes, groups);
    }

    public void Reset() => _events.Clear();
}
