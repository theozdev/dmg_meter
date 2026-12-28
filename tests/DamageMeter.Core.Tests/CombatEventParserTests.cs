using DamageMeter.Core;
using Xunit;

namespace DamageMeter.Core.Tests;

public class CombatEventParserTests
{
    [Theory]
    [InlineData("[ 2026.12.19 16:04:58 ] (combat) <color=0xffcc0000><b>18</b> <font size=10>from</font> <b>Elder Blood Herald</b> - Smashes", CombatDirection.Incoming, 18, "Elder Blood Herald", null, "Smashes")]
    [InlineData("[ 2026.12.19 18:09:02 ] (combat) <b>129</b> from WarmVodka[74W](Vexor) - Infiltrator II - Smashes", CombatDirection.Incoming, 129, "WarmVodka[74W](Vexor)", "Infiltrator II", "Smashes")]
    [InlineData("[ 2026.12.19 18:07:42 ] (combat) <b>2362</b> to WarmVodka[74W](Vexor) - Mega Pulse Laser II - Hits", CombatDirection.Outgoing, 2362, "WarmVodka[74W](Vexor)", "Mega Pulse Laser II", "Hits")]
    public void ParsesDamageWithDirectionAndOptionalWeapon(string line, CombatDirection direction, int amount, string counterparty, string? weapon, string quality)
    {
        var hit = Assert.IsType<DamageEvent>(CombatEventParser.Parse(line));
        Assert.Equal(direction, hit.Direction);
        Assert.Equal(amount, hit.Amount);
        Assert.Equal(counterparty, hit.Counterparty);
        Assert.Equal(weapon, hit.Weapon);
        Assert.Equal(quality, hit.HitQuality);
        Assert.Equal(line, hit.RawLine);
    }

    [Theory]
    [InlineData("[ 2026.12.19 16:05:04 ] (combat) Elder Blood Follower misses you completely", CombatDirection.Incoming, "Elder Blood Follower", null)]
    [InlineData("[ 2026.12.19 18:08:39 ] (combat) WarmVodka misses you completely - Modal Electron Particle Accelerator I", CombatDirection.Incoming, "WarmVodka", "Modal Electron Particle Accelerator I")]
    [InlineData("[ 2026.12.19 16:06:01 ] (combat) Your Acolyte II misses VeritasAquitas completely", CombatDirection.Outgoing, "VeritasAquitas", "Acolyte II")]
    [InlineData("[ 2026.12.19 18:08:39 ] (combat) Your group of Mega Pulse Laser II misses ELF 85Level completely - Mega Pulse Laser II", CombatDirection.Outgoing, "ELF 85Level", "Mega Pulse Laser II")]
    public void ParsesMisses(string line, CombatDirection direction, string counterparty, string? weapon)
    {
        var miss = Assert.IsType<MissEvent>(CombatEventParser.Parse(line));
        Assert.Equal(direction, miss.Direction);
        Assert.Equal(counterparty, miss.Counterparty);
        Assert.Equal(weapon, miss.Weapon);
        Assert.Equal(line, miss.RawLine);
    }

    [Theory]
    [InlineData("Target - Extra", "Laser", "Target - Extra - Laser")]
    [InlineData("Target", "Experimental - Laser", "Target - Experimental - Laser")]
    public void PreservesAmbiguousHitDetailsWithoutGuessingTheBoundary(string target, string weapon, string unresolved)
    {
        string line = $"[ 2026.12.19 18:07:42 ] (combat) 100 to {target} - {weapon} - Hits";
        var hit = Assert.IsType<DamageEvent>(CombatEventParser.Parse(line));
        Assert.Equal(100m, hit.Amount);
        Assert.Equal(CombatDirection.Outgoing, hit.Direction);
        Assert.Null(hit.Counterparty);
        Assert.Null(hit.Weapon);
        Assert.Equal(unresolved, hit.UnresolvedDetails);
        Assert.Equal(line, hit.RawLine);
    }

    [Theory]
    [InlineData("[ 2025.11.09 17:43:51 ] (combat) <color=0xff7fffff><b>405 GJ</b><color=0x77ffffff><font size=10> energy neutralized </font><b> Zarmazd [HYDRA] [GENOS] [Skithblatnir]</b> - Dark Blood Heavy Energy Neutralizer", CombatDirection.Outgoing, 405)]
    [InlineData("[ 2025.11.09 17:43:51 ] (combat) <color=0xffe57f7f><b>405 GJ</b><color=0x77ffffff><font size=10> energy neutralized </font><b> Nightmare [HYDRA] [GENOS] [scubather]</b> - Dark Blood Heavy Energy Neutralizer", CombatDirection.Incoming, 405)]
    [InlineData("[ 2026.04.28 18:34:27 ] (combat) <color=0xffe57f7f><b>600 GJ</b><color=0x77ffffff><font size=10> energy neutralized </font><b>Vargur Cleo Caz</b> - Corpus C-Type Heavy Energy Neutralizer", CombatDirection.Incoming, 600)]
    public void ParsesNeutralizationUsingTheLeadingAmountColor(string line, CombatDirection direction, int energy)
    {
        var result = Assert.IsType<NeutralizationEvent>(CombatEventParser.Parse(line));
        Assert.Equal(direction, result.Direction);
        Assert.Equal(energy, result.EnergyGJ);
        Assert.Contains("Energy Neutralizer", result.Details);
        Assert.Equal(line, result.RawLine);
    }

    [Theory]
    [InlineData("Pilot - Corpii A-Type Small Energy Neutralizer", NeutralizerSize.Small)]
    [InlineData("Pilot - Medium Energy Neutralizer II", NeutralizerSize.Medium)]
    [InlineData("Pilot - Corpus C-Type Heavy Energy Neutralizer", NeutralizerSize.Heavy)]
    [InlineData("Pilot - Heavy Infectious Scoped Energy Neutralizer", NeutralizerSize.Heavy)]
    [InlineData("Pilot - Mysterious Energy Neutralizer", NeutralizerSize.Unknown)]
    [InlineData("Pilot Heavy - Mysterious Energy Neutralizer", NeutralizerSize.Unknown)]
    [InlineData("Pilot - Small Heavy Energy Neutralizer", NeutralizerSize.Unknown)]
    [InlineData("Pilot - Heavy Weapon", NeutralizerSize.Unknown)]
    [InlineData("Heavy Energy Neutralizer II", NeutralizerSize.Unknown)]
    public void ClassifiesNeutralizerFromModuleLabelOnly(string details, NeutralizerSize expected)
    {
        var line = $"[ 2026.04.28 18:34:27 ] (combat) <color=0xffe57f7f><b>600 GJ</b> energy neutralized {details}";
        var neut = Assert.IsType<NeutralizationEvent>(CombatEventParser.Parse(line));
        Assert.Equal(expected, neut.Size);
        Assert.Equal(details, neut.Details);
    }

    [Fact]
    public void DoesNotInferNeutralizationDirectionFromAColorInsideTheCounterpartyLabel()
    {
        const string line = "[ 2026.04.28 18:34:27 ] (combat) <b>600 GJ</b> energy neutralized <color=0xff7fffff>Target</color> - Medium Energy Neutralizer II";
        Assert.Null(CombatEventParser.Parse(line));
        Assert.Equal(line, Assert.Single(CombatLogReplay.Read([line]).UnrecognizedCombatLines).Text);
    }

    [Theory]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) 55 from target - gun - Unknown impact")]
    [InlineData("[ 2026.12.19 18:08:40 ] (combat) Your group misses completely")]
    [InlineData("[ invalid ] (combat) 55 to target - gun - Hits")]
    [InlineData("[ 2026.12.19 18:08:40 ] (notify) 55 to target - gun - Hits")]
    public void DoesNotInventEventsForUnsupportedOrMalformedLines(string line)
        => Assert.Null(CombatEventParser.Parse(line));
}
