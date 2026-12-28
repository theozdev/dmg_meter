using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class OutgoingHitParserTests
{
    [Theory]
    [InlineData("[ 2026.12.19 18:07:42 ] (combat) <color=0xff00ffff><b>2362</b> <color=0x77ffffff><font size=10>to</font> <b><color=0xffffffff>WarmVodka[74W](Vexor)</b><font size=10><color=0x77ffffff> - Mega Pulse Laser II - Hits", 2362, "WarmVodka[74W](Vexor)", "Mega Pulse Laser II", "Hits")]
    [InlineData("[ 2026.12.19 16:06:14 ] (combat) <color=0xff00ffff><b>182</b> <color=0x77ffffff><font size=10>to</font> <b><color=0xffffffff>VeritasAquitas[SLBRO](Osprey Navy Issue)</b><font size=10><color=0x77ffffff> - Acolyte II - Wrecks", 182, "VeritasAquitas[SLBRO](Osprey Navy Issue)", "Acolyte II", "Wrecks")]
    [InlineData("[ 2025.11.10 16:17:44 ] (combat) <color=0xff00ffff><b>29</b> <color=0x77ffffff><font size=10>to</font> <b><color=0xffffffff>Malekith the Accursed[TRY1N](Dramiel)</b><font size=10><color=0x77ffffff> - Imperial Navy Acolyte - Penetrates", 29, "Malekith the Accursed[TRY1N](Dramiel)", "Imperial Navy Acolyte", "Penetrates")]
    public void ReadsOutgoingHits(string line, int damage, string target, string weapon, string quality)
    {
        var result = Assert.IsType<DamageEvent>(CombatEventParser.Parse(line));
        Assert.Equal(CombatDirection.Outgoing, result.Direction);
        Assert.Equal(damage, result.Amount);
        Assert.Equal(target, result.Counterparty);
        Assert.Equal(weapon, result.Weapon);
        Assert.Equal(quality, result.HitQuality);
    }

    [Theory]
    [InlineData("[ 2026.12.19 18:08:59 ] (combat) <color=0xffcc0000><b>41</b> from WarmVodka - Acolyte II - Glances Off")]
    [InlineData("[ 2026.12.19 18:08:39 ] (combat) Your group of Mega Pulse Laser II misses ELF 85Level completely - Mega Pulse Laser II")]
    [InlineData("[ 2026.12.19 18:08:37 ] (combat) 73 GJ energy neutralized Vexor - Medium Energy Neutralizer II")]
    [InlineData("[ 2026.12.19 18:08:37 ] (notify) 73 to Vexor - Laser - Hits")]
    public void DoesNotTreatOtherMessagesAsOutgoingHits(string line)
        => Assert.False(CombatEventParser.Parse(line) is DamageEvent { Direction: CombatDirection.Outgoing });

    [Fact]
    public void PreservesCustomOverviewLabelsAndTimestamp()
    {
        const string line = "[ 2026.12.19 18:07:42 ] (combat) <color=0xff00ffff><b>2362</b> to <b>WarmVodka &amp; Friend <CORP></b> - Mega Pulse Laser II - Hits";
        var result = Assert.IsType<DamageEvent>(CombatEventParser.Parse(line));
        Assert.Equal("WarmVodka & Friend <CORP>", result.Counterparty);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 18, 7, 42, TimeSpan.Zero), result.Timestamp);
    }
}
