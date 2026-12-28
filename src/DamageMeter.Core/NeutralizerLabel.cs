using System.Text.RegularExpressions;

namespace DamageMeter.Core;

/// <summary>Separates the final module label while leaving the overview label intact.</summary>
public sealed record NeutralizerLabel(string? SourceLabel, string? ModuleName)
{
    private static readonly Regex Separator = new(@"\s+-\s+",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static NeutralizerLabel Parse(string details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var separators = Separator.Matches(details);
        if (separators.Count == 0) return new(details.Trim(), null);
        var last = separators[^1];
        var source = details[..last.Index].Trim();
        var module = details[(last.Index + last.Length)..].Trim();
        return new(source.Length == 0 ? null : source, module.Length == 0 ? null : module);
    }
}
