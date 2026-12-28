using System.Globalization;
using System.Text.RegularExpressions;

namespace DamageMeter.Core;

public static class CombatEventParser
{
    private static Regex Pattern(string expression) =>
        new(expression, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex Header = Pattern(
        @"^\[\s*(?<time>\d{4}\.\d{2}\.\d{2} \d{2}:\d{2}:\d{2})\s*\]\s*\(combat\)\s+(?<message>.+)$");
    private static readonly Regex Damage = Pattern(
        @"^(?<amount>\d+(?:\.\d+)?)\s+(?<direction>to|from)\s+(?<peer>.+?)\s+-\s+(?:(?<weapon>.+?)\s+-\s+)?(?<quality>Grazes|Glances Off|Hits|Penetrates|Smashes|Wrecks)\s*$");
    private static readonly Regex Separator = Pattern(@"\s+-\s+");
    private static readonly Regex IncomingMiss = Pattern(
        @"^(?<peer>.+?)\s+misses you completely(?:\s+-\s+(?<weapon>.+))?\s*$");
    private static readonly Regex OutgoingMiss = Pattern(
        @"^Your\s+(?<source>.+?)\s+misses\s+(?<peer>.+?)\s+completely(?:\s+-\s+(?<weapon>.+))?\s*$");
    private static readonly Regex Neutralization = Pattern(
        @"^(?<amount>\d+(?:\.\d+)?)\s+GJ\s+energy neutralized\s+(?<details>.+?)\s*$");
    private static readonly Regex LeadingColor = new(
        @"^\s*<color\s*=\s*['""]?(?<color>0x[0-9a-f]{8}|#[0-9a-f]{8})['""]?\s*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static CombatEvent? Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var header = Header.Match(line.TrimStart('\uFEFF', ' '));
        if (!header.Success || !DateTimeOffset.TryParseExact(header.Groups["time"].Value,
                "yyyy.MM.dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
            return null;

        var rawMessage = header.Groups["message"].Value;
        var message = CombatLogText.PlainText(rawMessage).Trim();
        var neutralization = Neutralization.Match(message);
        if (neutralization.Success && decimal.TryParse(neutralization.Groups["amount"].Value,
                NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var energy))
        {
            // EVE uses these colors on the leading amount. Overview label colors
            // later in the line are not evidence of direction.
            var color = LeadingColor.Match(rawMessage).Groups["color"].Value;
            CombatDirection? direction = color.ToLowerInvariant() switch
            {
                "0xff7fffff" or "#ff7fffff" => CombatDirection.Outgoing,
                "0xffe57f7f" or "#ffe57f7f" => CombatDirection.Incoming,
                _ => null
            };
            if (direction is { } known)
            {
                var details = neutralization.Groups["details"].Value.Trim();
                return new NeutralizationEvent(time, line, known, energy, details);
            }
            return null;
        }
        var hit = Damage.Match(message);
        if (hit.Success && decimal.TryParse(hit.Groups["amount"].Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
        {
            var peer = hit.Groups["peer"].Value.Trim();
            var weapon = Optional(hit.Groups["weapon"]);
            // More than one possible target/weapon boundary cannot be resolved
            // from plain text without evidence such as a verified item catalog.
            var unresolved = weapon is not null && Separator.IsMatch(weapon)
                ? $"{peer} - {weapon}" : null;
            return new DamageEvent(time, line,
                hit.Groups["direction"].Value == "to" ? CombatDirection.Outgoing : CombatDirection.Incoming,
                amount, unresolved is null ? peer : null, unresolved is null ? weapon : null,
                hit.Groups["quality"].Value, unresolved);
        }

        var incoming = IncomingMiss.Match(message);
        if (incoming.Success)
            return new MissEvent(time, line, CombatDirection.Incoming,
                incoming.Groups["peer"].Value.Trim(), Optional(incoming.Groups["weapon"]));

        var outgoing = OutgoingMiss.Match(message);
        if (outgoing.Success)
        {
            var source = outgoing.Groups["source"].Value.Trim();
            // Grouped weapons can be identified by the suffix when present.
            // Without it, preserve the displayed source instead of guessing.
            var weapon = Optional(outgoing.Groups["weapon"]) ?? source;
            return new MissEvent(time, line, CombatDirection.Outgoing,
                outgoing.Groups["peer"].Value.Trim(), weapon);
        }

        return null;
    }

    private static string? Optional(Group group) => group.Success ? group.Value.Trim() : null;
}
