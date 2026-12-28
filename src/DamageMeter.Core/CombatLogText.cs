using System.Net;
using System.Text.RegularExpressions;

namespace DamageMeter.Core;

internal static class CombatLogText
{
    // EVE markup is not always balanced. Keep unrecognized angle-bracketed labels.
    private static readonly Regex Formatting = new(
        @"</?(?:color|font|fontsize|b|i|u|a|url|localized|br|p|span|div|strong|em)\b(?:[^>""']|""[^""]*""|'[^']*')*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(100));

    public static string PlainText(string text) => WebUtility.HtmlDecode(Formatting.Replace(text, ""));
}
