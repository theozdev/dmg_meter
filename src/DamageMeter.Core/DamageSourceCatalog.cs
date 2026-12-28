using System.Text.Json;

namespace DamageMeter.Core;

// Categories are domain concepts, not UI switches. Add new categories here and
// provide verified source mappings; filters and summaries work for all of them.
public enum DamageSourceKind
{
    Unknown,
    Drone,
    ProjectileTurret,
    LaserTurret,
    Fighter
}

// Classification is separate from parsing. A log label alone does not prove a
// source category, so names without a verified mapping remain Unknown.
public sealed class DamageSourceCatalog
{
    private readonly Dictionary<string, DamageSourceKind> _sources =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DamageSourceKind> _outgoingOnly =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lazy<DamageSourceCatalog> DefaultCatalog = new(LoadBuiltIn);

    public DamageSourceCatalog(IEnumerable<(string Name, DamageSourceKind Kind)> sources)
        : this(sources, []) { }

    private DamageSourceCatalog(IEnumerable<(string Name, DamageSourceKind Kind)> sources,
        IEnumerable<(string Name, DamageSourceKind Kind)> outgoingOnly)
    {
        ArgumentNullException.ThrowIfNull(sources);
        AddSources(_sources, sources);
        AddSources(_outgoingOnly, outgoingOnly);
    }

    private static void AddSources(Dictionary<string, DamageSourceKind> destination,
        IEnumerable<(string Name, DamageSourceKind Kind)> sources)
    {
        foreach (var (name, kind) in sources)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Source names cannot be empty.", nameof(sources));
            if (!Enum.IsDefined(kind) || kind == DamageSourceKind.Unknown)
                throw new ArgumentException("Catalog entries must use a known source category.", nameof(sources));
            destination.Add(name.Trim(), kind);
        }
    }

    /// <summary>Embedded player-source names generated from the EVE static data export.</summary>
    public static DamageSourceCatalog BuiltIn => DefaultCatalog.Value;

    public DamageSourceKind Classify(string? name)
    {
        return name is not null && _sources.TryGetValue(name.Trim(), out var kind)
            ? kind : DamageSourceKind.Unknown;
    }

    public DamageSourceKind ClassifyEvent(CombatEvent combatEvent)
    {
        ArgumentNullException.ThrowIfNull(combatEvent);
        var (name, direction) = combatEvent switch
        {
            DamageEvent hit => (hit.Weapon ?? SourceAfterMarkedTarget(hit), (CombatDirection?)hit.Direction),
            MissEvent miss => (miss.Weapon, (CombatDirection?)miss.Direction),
            _ => ((string?)null, null)
        };
        var kind = Classify(name);
        if (kind != DamageSourceKind.Unknown || direction != CombatDirection.Outgoing || name is null) return kind;
        return _outgoingOnly.TryGetValue(name.Trim(), out var outgoing) ? outgoing : DamageSourceKind.Unknown;
    }

    // Custom overview labels can contain " - ". Only recover a source from the
    // original markup when it follows the target's closing bold tag.
    private static string? SourceAfterMarkedTarget(DamageEvent hit)
    {
        if (hit.UnresolvedDetails is null) return null;
        int endOfTarget = hit.RawLine.LastIndexOf("</b>", StringComparison.OrdinalIgnoreCase);
        if (endOfTarget < 0) return null;
        string tail = CombatLogText.PlainText(hit.RawLine[(endOfTarget + 4)..]).Trim();
        string ending = " - " + hit.HitQuality;
        if (!tail.StartsWith('-') || !tail.EndsWith(ending, StringComparison.Ordinal)) return null;
        string source = tail[1..^ending.Length].Trim();
        return source.Length == 0 ? null : source;
    }

    private static DamageSourceCatalog LoadBuiltIn()
    {
        const string resource = "DamageMeter.Core.Data.combat-sources.json";
        using var stream = typeof(DamageSourceCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The embedded combat source catalog is missing.");
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        static IEnumerable<(string, DamageSourceKind)> Entries(JsonElement root, string property, DamageSourceKind kind) =>
            root.GetProperty(property).EnumerateArray().Select(value => (value.GetString()!, kind)).ToArray();
        var sources = Entries(root, "Drones", DamageSourceKind.Drone)
            .Concat(Entries(root, "Fighters", DamageSourceKind.Fighter));
        var outgoingOnly = Entries(root, "OutgoingOnlyDrones", DamageSourceKind.Drone)
            .Concat(Entries(root, "OutgoingOnlyFighters", DamageSourceKind.Fighter));
        return new DamageSourceCatalog(sources, outgoingOnly);
    }
}
