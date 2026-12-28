using System.Globalization;
using DamageMeter.Core;

if (args.Length is < 1 or > 2 || (args.Length == 2 && args[1] != "--timeline"))
{
    Console.Error.WriteLine("Usage: dotnet run --project src/DamageMeter.Replay -- <log-file> [--timeline]");
    return 1;
}

try
{
    var replay = CombatLogReplay.Read(File.ReadLines(args[0]));
    var window = CombatStatistics.DefaultWindow;
    // No production source catalog is bundled yet, so all source types remain unknown.
    var catalog = new DamageSourceCatalog([]);
    var filter = new DamageFilter([]);
    if (replay.Events.Count > 0)
    {
        var lastTime = replay.Events.Max(item => item.Timestamp);
        var snapshot = CombatStatistics.Calculate(replay.Events, lastTime, window, catalog, filter);
        Console.WriteLine($"At {lastTime:yyyy-MM-dd HH:mm:ss} UTC, {window.TotalSeconds:g}-second rolling DPS:");
        PrintDirection("Outgoing", "to", snapshot.Outgoing);
        PrintDirection("Incoming", "from", snapshot.Incoming);

        if (args.Length == 2)
        {
            Console.WriteLine("\nTimeline (one snapshot per event timestamp; all events at that timestamp are included):");
            foreach (var time in replay.Events.Select(item => item.Timestamp).Distinct().Order())
                PrintTimeline(time, CombatStatistics.Calculate(replay.Events, time, window, catalog, filter));
            var idleTime = lastTime + window;
            PrintTimeline(idleTime, CombatStatistics.Calculate(replay.Events, idleTime, window, catalog, filter));
        }
    }
    else Console.WriteLine("No supported damage or miss events in this log.");
    var incomingNeuts = replay.Events.OfType<NeutralizationEvent>().Where(item => item.Direction == CombatDirection.Incoming).ToArray();
    var outgoingNeuts = replay.Events.OfType<NeutralizationEvent>().Where(item => item.Direction == CombatDirection.Outgoing).ToArray();
    Console.WriteLine(FormattableString.Invariant($"Neutralization: {incomingNeuts.Length} incoming / {outgoingNeuts.Length} outgoing; {incomingNeuts.Sum(item => item.EnergyGJ)} / {outgoingNeuts.Sum(item => item.EnergyGJ)} GJ"));
    var unresolved = replay.Events.OfType<DamageEvent>().Count(hit => hit.UnresolvedDetails is not null);
    Console.WriteLine($"Damage events with unresolved target/weapon: {unresolved}");
    Console.WriteLine($"Other known combat events: {replay.KnownCombatLines.Count}");
    foreach (var group in replay.KnownCombatLines.GroupBy(line => line.Kind).OrderBy(group => group.Key))
        Console.WriteLine($"  {group.Key}: {group.Count()}");
    Console.WriteLine($"Unrecognized combat lines: {replay.UnrecognizedCombatLines.Count}");
    foreach (var line in replay.UnrecognizedCombatLines)
        Console.WriteLine($"{line.LineNumber}: {line.Text}");
    return 0;
}
catch (IOException ex)
{
    Console.Error.WriteLine($"Cannot read log: {ex.Message}");
    return 1;
}
catch (UnauthorizedAccessException ex)
{
    Console.Error.WriteLine($"Cannot read log: {ex.Message}");
    return 1;
}

static void PrintDirection(string label, string relation, DirectionStatistics stats)
{
    Console.WriteLine(FormattableString.Invariant($"{label}: {stats.TotalDamage} damage; {stats.HitCount} hits; {stats.MissCount} misses; {stats.RollingDps:0.##} DPS"));
    if (stats.LastHit is { } hit)
        Console.WriteLine(FormattableString.Invariant($"  Last hit: {hit.Amount} {relation} {hit.Counterparty ?? "[unresolved target]"} at {hit.Timestamp:HH:mm:ss} UTC"));
    if (stats.LastMiss is { } miss)
        Console.WriteLine(FormattableString.Invariant($"  Last miss: {relation} {miss.Counterparty} at {miss.Timestamp:HH:mm:ss} UTC"));
}

static void PrintTimeline(DateTimeOffset time, CombatSnapshot snapshot)
{
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{time:yyyy-MM-dd HH:mm:ss} UTC  outgoing {snapshot.Outgoing.RollingDps:0.##} DPS  incoming {snapshot.Incoming.RollingDps:0.##} DPS"));
}
