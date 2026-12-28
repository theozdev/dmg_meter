namespace DamageMeter.Core;

/// <summary>Shows each received event in order without merging events sharing a timestamp.</summary>
public sealed class LiveEventLane<TEvent> where TEvent : class
{
    public static readonly TimeSpan MinimumDisplay = TimeSpan.FromMilliseconds(100);
    private readonly Queue<TEvent> _pending = new();
    private DateTimeOffset _shownAt;

    public TEvent? Current { get; private set; }
    public int PendingCount => _pending.Count;
    public long Revision { get; private set; }

    public void Add(IEnumerable<TEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        foreach (var item in events) _pending.Enqueue(item);
    }

    public void Advance(DateTimeOffset now)
    {
        if (_pending.Count > 0 && (Current is null || now - _shownAt >= MinimumDisplay))
        {
            Current = _pending.Dequeue();
            _shownAt = now;
            Revision++;
        }
    }

    public void Reset()
    {
        _pending.Clear();
        Current = null;
        Revision++;
    }
}
