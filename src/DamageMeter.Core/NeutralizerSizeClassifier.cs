using System.Text.RegularExpressions;

namespace DamageMeter.Core;

/// <summary>Classifies recognizable module labels without guessing from energy amounts.</summary>
public static class NeutralizerSizeClassifier
{
    private static readonly Regex ModuleLabel = new(
        @"\bEnergy Neutralizer(?:\s+I{1,3})?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex SizeWord = new(
        @"\b(?:small|medium|heavy)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static NeutralizerSize Classify(string details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var module = NeutralizerLabel.Parse(details).ModuleName;
        if (module is null || !ModuleLabel.IsMatch(module)) return NeutralizerSize.Unknown;
        var sizes = SizeWord.Matches(module);
        if (sizes.Count != 1) return NeutralizerSize.Unknown;
        return sizes[0].Value.ToLowerInvariant() switch
        {
            "small" => NeutralizerSize.Small,
            "medium" => NeutralizerSize.Medium,
            "heavy" => NeutralizerSize.Heavy,
            _ => NeutralizerSize.Unknown
        };
    }
}
