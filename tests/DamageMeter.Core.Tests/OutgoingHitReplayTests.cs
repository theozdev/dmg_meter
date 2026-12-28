using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class OutgoingHitReplayTests
{
    [Theory]
    [InlineData("20261219_155532_1715128115.txt", 983, 73576)]
    [InlineData("20261219_174837_1715128115.txt", 14, 19090)]
    public void ReplaysOutgoingHitsFromFullLog(string file, int expectedHits, int expectedDamage)
    {
        string path = TestLog.Require("ReplayLogs", file);

        var hits = File.ReadLines(path)
            .Select(CombatEventParser.Parse)
            .OfType<DamageEvent>()
            .Where(hit => hit.Direction == CombatDirection.Outgoing)
            .ToArray();

        Assert.Equal(expectedHits, hits.Length);
        Assert.Equal(expectedDamage, hits.Sum(hit => hit.Amount));
    }
}
