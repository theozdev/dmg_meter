using System.Text.Json;

namespace DamageMeter.Core;

/// <summary>Explicit estimated cycle durations, in seconds, keyed by displayed module name.</summary>
public sealed class NeutralizerCycleCatalog
{
    private readonly Dictionary<string, decimal> _seconds = new(StringComparer.OrdinalIgnoreCase);

    public NeutralizerCycleCatalog(IEnumerable<(string Name, decimal Seconds)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        foreach (var (name, seconds) in entries)
        {
            if (string.IsNullOrWhiteSpace(name) || seconds <= 0 || seconds > 86400m)
                throw new ArgumentException("Cycle entries need a module name and a duration between 0 and 86400 seconds.", nameof(entries));
            _seconds.Add(name.Trim(), seconds);
        }
    }

    public decimal? FindSeconds(string? module) => module is not null &&
        _seconds.TryGetValue(module.Trim(), out var seconds) ? seconds : null;

    public static NeutralizerCycleCatalog ParseJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var entries = JsonSerializer.Deserialize<Dictionary<string, decimal>>(json)
            ?? throw new JsonException("Cycle configuration must be a JSON object.");
        return new NeutralizerCycleCatalog(entries.Select(entry => (entry.Key, entry.Value)));
    }
}
