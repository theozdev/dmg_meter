namespace DamageMeter.Core;

/// <summary>Tracks outgoing damage in event time against a gradually decaying recent DPS peak.</summary>
public sealed class AdaptiveDpsMeter
{
    public static readonly TimeSpan DamageWindow = TimeSpan.FromSeconds(10);
    private const double DisplayTimeConstantSeconds = 3;
    private static readonly TimeSpan PeakHold = TimeSpan.FromSeconds(20);
    private const double PeakDecayTimeConstantSeconds = 30;
    private readonly DateTimeOffset _origin;
    private readonly PriorityQueue<decimal, long> _damage = new();
    private decimal _windowDamage;
    private TimeSpan? _lastUpdated;
    private double _smoothedDps;
    private double _referenceDps;
    private TimeSpan _peakHeldUntil;
    private bool _initialized;

    public AdaptiveDpsMeter(DateTimeOffset origin) => _origin = origin;

    public double CurrentDps => (double)(_windowDamage / (decimal)DamageWindow.TotalSeconds);
    public double SmoothedDps => _smoothedDps;
    public double ReferenceDps => _referenceDps;
    public double Level => _referenceDps > 0 ? Math.Clamp(_smoothedDps / _referenceDps, 0, 1) : 0;

    public void Add(DamageEvent hit, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (hit.Direction != CombatDirection.Outgoing || hit.Amount < 0)
            throw new ArgumentException("Only nonnegative outgoing damage can be added.", nameof(hit));

        // An event with a future timestamp cannot contribute before it is observed.
        var eventTime = hit.Timestamp - _origin;
        if (eventTime > now) eventTime = now;
        if (eventTime <= now - DamageWindow) return;
        _damage.Enqueue(hit.Amount, eventTime.Ticks);
        _windowDamage += hit.Amount;
    }

    public bool Advance(TimeSpan now)
    {
        if (_lastUpdated is { } last && now < last)
            throw new ArgumentOutOfRangeException(nameof(now), "Time must be monotonic.");
        double previousLevel = Level;
        while (_damage.TryPeek(out _, out long ticks) && ticks <= (now - DamageWindow).Ticks)
            _windowDamage -= _damage.Dequeue();

        double currentDps = CurrentDps;
        if (!_initialized && currentDps > 0)
        {
            _initialized = true;
            _smoothedDps = _referenceDps = currentDps;
            _peakHeldUntil = now + PeakHold;
        }
        else if (_initialized && _lastUpdated is { } previous)
        {
            double elapsed = (now - previous).TotalSeconds;
            _smoothedDps += (currentDps - _smoothedDps) * Weight(elapsed, DisplayTimeConstantSeconds);
            // Hold a high long enough for a subsequent drop to be visible, then
            // fade it gradually toward the sustained current performance.
            var decayStart = previous > _peakHeldUntil ? previous : _peakHeldUntil;
            double decaySeconds = now > decayStart ? (now - decayStart).TotalSeconds : 0;
            double decayedPeak = _referenceDps * Math.Exp(-decaySeconds / PeakDecayTimeConstantSeconds);
            if (_smoothedDps >= decayedPeak)
            {
                _referenceDps = _smoothedDps;
                _peakHeldUntil = now + PeakHold;
            }
            else _referenceDps = decayedPeak;
        }
        _lastUpdated = now;
        return Math.Abs(Level - previousLevel) > 0.000001;
    }

    public void Reset()
    {
        _damage.Clear();
        _windowDamage = 0;
        _lastUpdated = null;
        _peakHeldUntil = default;
        _smoothedDps = _referenceDps = 0;
        _initialized = false;
    }

    private static double Weight(double elapsedSeconds, double timeConstantSeconds) =>
        1 - Math.Exp(-elapsedSeconds / timeConstantSeconds);
}
