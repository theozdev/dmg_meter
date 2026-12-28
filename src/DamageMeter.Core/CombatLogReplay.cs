using System.Text.RegularExpressions;

namespace DamageMeter.Core;

public sealed record KnownCombatLine(int LineNumber, string Text, CombatEventKind Kind);
public sealed record UnrecognizedCombatLine(int LineNumber, string Text);

public sealed record CombatLogReplayResult(
    IReadOnlyList<CombatEvent> Events,
    IReadOnlyList<KnownCombatLine> KnownCombatLines,
    IReadOnlyList<UnrecognizedCombatLine> UnrecognizedCombatLines);

public static class CombatLogReplay
{
    public static CombatLogReplayResult Read(IEnumerable<string> lines)
    {
        var events = new List<CombatEvent>();
        var known = new List<KnownCombatLine>();
        var unknown = new List<UnrecognizedCombatLine>();
        var lineNumber = 0;

        foreach (var line in lines)
        {
            lineNumber++;
            CombatEvent? combatEvent;
            try { combatEvent = CombatEventParser.Parse(line); }
            catch (RegexMatchTimeoutException)
            {
                if (TryGetCombatMessage(line, out _)) unknown.Add(new UnrecognizedCombatLine(lineNumber, line));
                continue;
            }
            if (combatEvent is not null)
            {
                events.Add(combatEvent);
                continue;
            }

            if (!TryGetCombatMessage(line, out var message)) continue;
            CombatEventKind? kind;
            try { kind = CombatEventClassifier.Classify(message); }
            catch (RegexMatchTimeoutException) { kind = null; }
            if (kind is { } recognized)
                known.Add(new KnownCombatLine(lineNumber, line, recognized));
            else
                unknown.Add(new UnrecognizedCombatLine(lineNumber, line));
        }

        return new CombatLogReplayResult(events, known, unknown);
    }

    private static bool TryGetCombatMessage(string line, out string message)
    {
        var trimmed = line.TrimStart('\uFEFF', ' ');
        var timestampEnd = trimmed.IndexOf(']');
        const string category = "(combat)";
        if (trimmed.StartsWith('[') && timestampEnd >= 0)
        {
            var afterTimestamp = trimmed.AsSpan(timestampEnd + 1).TrimStart();
            if (afterTimestamp.StartsWith(category))
            {
                message = afterTimestamp[category.Length..].ToString();
                return true;
            }
        }
        message = string.Empty;
        return false;
    }
}
