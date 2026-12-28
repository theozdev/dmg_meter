using System.Text.RegularExpressions;

namespace DamageMeter.Core;

public enum CombatEventKind
{
    WarpScrambleAttempt,
    WarpDisruptionAttempt
}

internal static class CombatEventClassifier
{
    private static Regex Pattern(string expression) => new(expression, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly (CombatEventKind Kind, Regex Pattern)[] Patterns =
    [
        (CombatEventKind.WarpScrambleAttempt, Pattern(@"^Warp scramble attempt\s+from\s+.+?\s+to\s+.+\s*$")),
        (CombatEventKind.WarpDisruptionAttempt, Pattern(@"^Warp disruption attempt\s+from\s+.+?\s+to\s+.+\s*$"))
    ];

    public static CombatEventKind? Classify(string message)
    {
        string plain = CombatLogText.PlainText(message).Trim();
        foreach (var (kind, pattern) in Patterns)
            if (pattern.IsMatch(plain)) return kind;
        return null;
    }
}
