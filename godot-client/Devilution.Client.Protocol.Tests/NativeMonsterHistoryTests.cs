using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** monsters.cpp PrintMonstHistory from the receiving player's kill counts. */
public sealed class NativeMonsterHistoryTests
{
    // Ghoul: 7-11 hit points, IMMUNE_MAGIC. Black Death: 25-40, IMMUNE_MAGIC, on Hell also RESIST_LIGHTNING.
    private const uint Ghoul = 1, BlackDeath = 3, Fallen = 4;

    private static string Text(uint type, uint kills, bool showType = false, GameDifficulty difficulty = GameDifficulty.Normal,
        bool multiplayer = false)
    {
        var player = new PlayerSnapshot();
        player.MonsterKillCounts.Add(new MonsterKillCount { MonsterType = 9, Kills = 500 });
        if (kills != 0) player.MonsterKillCounts.Add(new MonsterKillCount { MonsterType = type, Kills = kills });
        return NativeInfoBox.Monster(new MonsterSnapshot { NativeMonsterType = type, IsUndead = true }, showType, player, difficulty, multiplayer).Text;
    }

    [Theory]
    [InlineData(0u, "Ghoul\nTotal kills: 0")]
    [InlineData(14u, "Ghoul\nTotal kills: 14")]
    [InlineData(15u, "Ghoul\nTotal kills: 15\nImmune: Magic")]
    [InlineData(29u, "Ghoul\nTotal kills: 29\nImmune: Magic")]
    [InlineData(30u, "Ghoul\nTotal kills: 30\nHit Points: 3-5\nImmune: Magic")]
    public void KillsRevealResistancesThenHitPoints(uint kills, string expected) => Assert.Equal(expected, Text(Ghoul, kills));

    [Fact]
    public void DifficultyAndGameModeScaleTheHitPoints()
    {
        Assert.Contains("Hit Points: 7-11", Text(Ghoul, 30, multiplayer: true));
        Assert.Contains("Hit Points: 109-115", Text(Ghoul, 30, difficulty: GameDifficulty.Nightmare));
        Assert.Contains("Hit Points: 228-244", Text(Ghoul, 30, difficulty: GameDifficulty.Hell, multiplayer: true));
        // A halved single hit point stays one.
        Assert.Contains("Hit Points: 1-2", Text(Fallen, 30));
    }

    [Fact]
    public void HellUsesItsOwnResistancesAndTheTypeOptionNamesTheClass()
    {
        Assert.Equal("Black Death\nType: Undead  Kills: 15\nImmune: Magic", Text(BlackDeath, 15, showType: true));
        Assert.Equal("Black Death\nTotal kills: 15\nResists: Lightning\nImmune: Magic", Text(BlackDeath, 15, difficulty: GameDifficulty.Hell));
        Assert.Equal("Fallen One\nTotal kills: 15\nNo magic resistance", Text(Fallen, 15));
    }

    [Fact]
    public void UniquesAndMonstersWithoutANativeTypeShowNoKills()
    {
        Assert.DoesNotContain("ills", NativeInfoBox.Monster(new MonsterSnapshot { NativeMonsterType = 1, NativeUniqueType = 1 }, true, new PlayerSnapshot()).Text);
        Assert.Equal("", NativeInfoBox.Monster(new MonsterSnapshot(), false, new PlayerSnapshot()).Text);
        // A host that keeps no counts: the name alone, not "Total kills: 0".
        Assert.Equal("Ghoul", NativeInfoBox.Monster(new MonsterSnapshot { NativeMonsterType = Ghoul }, true).Text);
    }

    [Fact]
    public void TheTableMatchesTheShippedMonsterData()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv")))
            directory = directory.Parent;
        var rows = TsvTable.Parse("monstdat.tsv",
            File.ReadAllText(Path.Combine(directory!.FullName, "assets/txtdata/monsters/monstdat.tsv"))).Rows;
        static int Flags(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries).Sum(name => name switch {
            "RESIST_MAGIC" => NativeMonsterHistory.ResistMagic,
            "RESIST_FIRE" => NativeMonsterHistory.ResistFire,
            "RESIST_LIGHTNING" => NativeMonsterHistory.ResistLightning,
            "IMMUNE_MAGIC" => NativeMonsterHistory.ImmuneMagic,
            "IMMUNE_FIRE" => NativeMonsterHistory.ImmuneFire,
            "IMMUNE_LIGHTNING" => NativeMonsterHistory.ImmuneLightning,
            "IMMUNE_ACID" => 0,
            _ => throw new InvalidDataException(name),
        });
        string Cell(TsvRow row, string name) => row.TryGet(name, out var value) ? value ?? "" : "";
        Assert.Equal(rows.Select(row => (int.Parse(Cell(row, "hitPointsMinimum")), int.Parse(Cell(row, "hitPointsMaximum")),
            Flags(Cell(row, "resistance")), Flags(Cell(row, "resistanceHell")))), NativeMonsterHistory.Types);
        Assert.Equal(rows.Select(row => Cell(row, "name")), NativeInfoBoxNames.Monsters);
    }
}
