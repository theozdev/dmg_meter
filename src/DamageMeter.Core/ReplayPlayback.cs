namespace DamageMeter.Core;

/// <summary>Controls simulated replay time without depending on a UI timer or system clock.</summary>
public sealed class ReplayPlayback
{
    private readonly CombatEvent[] _events;
    private readonly TimeSpan _window;
    private readonly DamageSourceCatalog _catalog;
    private readonly DamageFilter _filter;
    private double _speed = 1;

    public ReplayPlayback(IEnumerable<CombatEvent> events, TimeSpan window, DamageSourceCatalog catalog, DamageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(filter);
        if (window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(window));

        _events = events.ToArray();
        if (_events.Length == 0) throw new ArgumentException("A replay needs at least one combat event.", nameof(events));
        _window = window;
        _catalog = catalog;
        _filter = filter;
        Start = _events.Min(item => item.Timestamp);
        End = _events.Max(item => item.Timestamp) + window;
        Current = Start;
    }

    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public DateTimeOffset Current { get; private set; }
    public TimeSpan Duration => End - Start;
    public TimeSpan Position => Current - Start;
    public bool IsPlaying { get; private set; }
    public CombatSnapshot Snapshot => CombatStatistics.Calculate(_events, Current, _window, _catalog, _filter);

    public double Speed
    {
        get => _speed;
        set
        {
            if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            _speed = value;
        }
    }

    public void Play()
    {
        if (Current == End) Current = Start;
        IsPlaying = true;
    }

    public void Pause() => IsPlaying = false;

    public void Seek(TimeSpan position)
    {
        Current = Start + (position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position);
        if (Current == End) IsPlaying = false;
    }

    public void Advance(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (!IsPlaying) return;

        var remaining = End - Current;
        var ticks = elapsed.Ticks * Speed;
        if (ticks >= remaining.Ticks)
        {
            Current = End;
            IsPlaying = false;
        }
        else Current += TimeSpan.FromTicks((long)ticks);
    }
}
