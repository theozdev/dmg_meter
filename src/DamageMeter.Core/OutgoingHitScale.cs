namespace DamageMeter.Core;

/// <summary>One outgoing event with the reference observed when it entered the display queue.</summary>
public sealed record ScaledOutgoingHit(CombatEvent Event, decimal? Median, decimal? Maximum,
    int SampleCount, int MinimumSamples, double Level)
{
    public bool IsCalibrated => SampleCount >= MinimumSamples;
}

/// <summary>Scales outgoing hits against the median and maximum of a bounded recent sample.</summary>
public sealed class OutgoingHitScale
{
    public const int DefaultSampleSize = RollingValueScale.DefaultSampleSize;
    public const int DefaultMinimumSamples = RollingValueScale.DefaultMinimumSamples;
    private readonly RollingValueScale _scale;

    public OutgoingHitScale(int sampleSize = DefaultSampleSize, int? minimumSamples = null)
    {
        _scale = new RollingValueScale(sampleSize, minimumSamples);
    }

    public ScaledOutgoingHit Observe(CombatEvent combatEvent)
    {
        ArgumentNullException.ThrowIfNull(combatEvent);
        var reference = combatEvent switch
        {
            DamageEvent { Direction: CombatDirection.Outgoing } hit when hit.Amount < 0 =>
                throw new ArgumentOutOfRangeException(nameof(combatEvent), "Damage cannot be negative."),
            DamageEvent { Direction: CombatDirection.Outgoing } hit => _scale.Observe(hit.Amount),
            MissEvent { Direction: CombatDirection.Outgoing } => _scale.Snapshot(),
            _ => throw new ArgumentException("Only outgoing hits and misses can be scaled.", nameof(combatEvent))
        };
        return new(combatEvent, reference.Median, reference.Maximum, reference.SampleCount, reference.MinimumSamples, reference.Level);
    }

    public void Reset() => _scale.Reset();
}
