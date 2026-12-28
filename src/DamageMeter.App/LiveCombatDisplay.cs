using DamageMeter.Core;

namespace DamageMeter.App;

internal sealed record ScaledNeutralization(NeutralizationEvent Event, ValueScaleSnapshot Scale);

/// <summary>Queues the meter's visible events and clears the display after combat activity stops.</summary>
internal sealed class LiveCombatDisplay
{
    private static readonly TimeSpan InactivityDelay = TimeSpan.FromSeconds(30);
    private static readonly DamageSourceCatalog EmptyCatalog = new([]);
    private static readonly DamageFilter IncludeAll = new([]);
    private readonly OutgoingHitScale _hitScale = new();
    private readonly AdaptiveDpsMeter _outgoingDps;
    private readonly DamageSourceCatalog _sources;
    private readonly DamageFilter _filter;
    private readonly RollingValueScale _incomingNeutScale = new(method: ValueScaleMethod.ProportionOfMaximum);
    private readonly RollingValueScale _outgoingNeutScale = new(method: ValueScaleMethod.ProportionOfMaximum);
    private TimeSpan? _lastActivity;
    private TimeSpan? _lastPresented;

    public LiveCombatDisplay(DateTimeOffset timelineOrigin, DamageSourceCatalog? sources = null, DamageFilter? filter = null)
    {
        _outgoingDps = new AdaptiveDpsMeter(timelineOrigin);
        _sources = sources ?? EmptyCatalog;
        _filter = filter ?? IncludeAll;
    }

    public static LiveCombatDisplay CreateForMeter(DateTimeOffset timelineOrigin) =>
        new(timelineOrigin, DamageSourceCatalog.BuiltIn, new DamageFilter([DamageSourceKind.Drone]));

    public LiveEventLane<ScaledOutgoingHit> OutgoingHits { get; } = new();
    public LiveEventLane<ScaledNeutralization> IncomingNeuts { get; } = new();
    public LiveEventLane<ScaledNeutralization> OutgoingNeuts { get; } = new();
    public int PendingCount => OutgoingHits.PendingCount + IncomingNeuts.PendingCount + OutgoingNeuts.PendingCount;
    public double OutgoingDpsLevel => _outgoingDps.Level;
    public double OutgoingDps => _outgoingDps.CurrentDps;

    public void Add(IReadOnlyList<CombatEvent> events, TimeSpan now)
    {
        var included = events.Where(item => item switch
        {
            DamageEvent { Direction: CombatDirection.Outgoing } or MissEvent { Direction: CombatDirection.Outgoing }
                => DamageAnalysis.IsIncluded(item, _sources, _filter),
            _ => true
        }).ToArray();
        if (included.Length == 0) return;
        _lastActivity = now;
        foreach (var hit in included.OfType<DamageEvent>().Where(item => item.Direction == CombatDirection.Outgoing))
            _outgoingDps.Add(hit, now);
        OutgoingHits.Add(included.Where(item => item is DamageEvent { Direction: CombatDirection.Outgoing }
            or MissEvent { Direction: CombatDirection.Outgoing }).Select(_hitScale.Observe));
        IncomingNeuts.Add(included.OfType<NeutralizationEvent>().Where(item => item.Direction == CombatDirection.Incoming)
            .Select(item => new ScaledNeutralization(item, _incomingNeutScale.Observe(item.EnergyGJ))));
        OutgoingNeuts.Add(included.OfType<NeutralizationEvent>().Where(item => item.Direction == CombatDirection.Outgoing)
            .Select(item => new ScaledNeutralization(item, _outgoingNeutScale.Observe(item.EnergyGJ))));
    }

    // Returns true only when the visible state changes. The supplied time must be monotonic.
    public bool Advance(TimeSpan now)
    {
        bool dpsChanged = _outgoingDps.Advance(now);
        var timestamp = DateTimeOffset.UnixEpoch + now;
        var hitRevision = OutgoingHits.Revision;
        var incomingRevision = IncomingNeuts.Revision;
        var outgoingRevision = OutgoingNeuts.Revision;
        OutgoingHits.Advance(timestamp);
        IncomingNeuts.Advance(timestamp);
        OutgoingNeuts.Advance(timestamp);
        bool displayed = hitRevision != OutgoingHits.Revision || incomingRevision != IncomingNeuts.Revision ||
                         outgoingRevision != OutgoingNeuts.Revision;
        if (displayed) _lastPresented = now;

        // Never discard a backlog or erase the final queued event on the tick that presents it.
        if (!displayed && PendingCount == 0 && _lastActivity is { } last && now - last >= InactivityDelay &&
            (_lastPresented is not { } lastShown || now - lastShown >= LiveEventLane<ScaledOutgoingHit>.MinimumDisplay))
        {
            ClearDisplay();
            _lastActivity = null;
            return true;
        }
        return displayed || dpsChanged;
    }

    public void ResetSession()
    {
        ClearDisplay();
        _hitScale.Reset();
        _incomingNeutScale.Reset();
        _outgoingNeutScale.Reset();
        _lastActivity = null;
    }

    private void ClearDisplay()
    {
        OutgoingHits.Reset();
        IncomingNeuts.Reset();
        OutgoingNeuts.Reset();
        _outgoingDps.Reset();
        _lastPresented = null;
    }
}
