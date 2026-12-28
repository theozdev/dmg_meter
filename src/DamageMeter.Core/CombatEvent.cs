namespace DamageMeter.Core;

public enum CombatDirection
{
    Incoming,
    Outgoing
}

public enum NeutralizerSize
{
    Unknown,
    Small,
    Medium,
    Heavy
}

public abstract record CombatEvent(DateTimeOffset Timestamp, string RawLine);

public sealed record DamageEvent(
    DateTimeOffset Timestamp,
    string RawLine,
    CombatDirection Direction,
    decimal Amount,
    string? Counterparty,
    string? Weapon,
    string HitQuality,
    string? UnresolvedDetails = null) : CombatEvent(Timestamp, RawLine);

public sealed record MissEvent(
    DateTimeOffset Timestamp,
    string RawLine,
    CombatDirection Direction,
    string Counterparty,
    string? Weapon) : CombatEvent(Timestamp, RawLine);

public sealed record NeutralizationEvent(
    DateTimeOffset Timestamp,
    string RawLine,
    CombatDirection Direction,
    decimal EnergyGJ,
    string Details) : CombatEvent(Timestamp, RawLine)
{
    public NeutralizerLabel Label => NeutralizerLabel.Parse(Details);
    public NeutralizerSize Size => NeutralizerSizeClassifier.Classify(Details);
}
