using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeMonsterHitSoundOracleTests
{
    private static readonly AuthoritativeSpellDefinition ManaSpell = new(41, 255, 0, 0, 0, 0) {
        NativeSpellId = 37,
        DamageType = AuthoritativeDamageType.Magic,
        ProjectileBehavior = AuthoritativeProjectileBehavior.Mana,
        ProjectileLifetime = 1,
        ProjectileCount = 1,
        ManaAdjustmentDivisor = 1,
        ManaCostScale = 64,
        StaffLevel = -1,
    };

    [Fact(Explicit = true)]
    public void CraftedCombatSeedsMatchNative()
    {
        uint[] seeds = [1457187811U, 988045466U, 4203210069U, 2557708932U];
        string[] entries = ["thorns", "blocked-reflect", "unblocked-damage", "clamped-sword", "jester", "signed-leech", "mana"];
        string[] boundaries = ["thorns-fractional", "thorns-one-hp", "signed-leech-one-hp",
            "crown-lethal", "thorns-lethal", "blocked-reflect-lethal"];
        var cases = Corpus.Value.RootElement.GetProperty("seedSweep").EnumerateArray().ToArray();
        Assert.Equal(seeds.SelectMany(seed => entries.Select(entry => $"{entry}/{seed}")).Concat(boundaries).Order(),
            cases.Select(row => S(row, "name")).Order());
        NativeOracleCaseTable.Run(cases, row => S(row, "name"), CompareCombatSeed);
    }

    private static void CompareCombatSeed(JsonElement row)
    {
        var initial = new SeedInput(N(row, "damageRange"), N(row, "initialMonsterLife"), N(row, "initialPlayerLife"), U(row, "monsterItemSeed"));
        var actual = Run(S(row, "name"), S(row, "source"), N(row, "type"), N(row, "damage"), U(row, "seed"),
            N(row, "flags"), seedInput: initial);
        Assert.Equal(U(row, "random"), actual.Random);
        Assert.Equal(N(row, "monsterLife"), actual.MonsterLife);
        Assert.Equal(N(row, "monsterDamageQ6"), initial.InitialMonsterLife - actual.MonsterLife);
        Assert.Equal((N(row, "playerLife"), N(row, "playerLifeBase")), (actual.PlayerLife, actual.PlayerLifeBase));
        Assert.Equal((N(row, "playerMana"), N(row, "playerManaBase")), (actual.PlayerMana, actual.PlayerManaBase));
        Assert.Equal((N(row, "x"), N(row, "y")), (actual.X, actual.Y));
        Assert.Equal(B(row, "playerDead"), actual.PlayerDead);
        Assert.Equal(B(row, "blocked"), actual.Blocked);
        Assert.Equal(U(row, "reflectCharges"), actual.ReflectCharges);
        var loot = row.GetProperty("loot").EnumerateArray()
            .Select(item => $"{N(item, "itemIndex")}:{U(item, "seed")}:{N(item, "x")}:{N(item, "y")}:{N(item, "value")}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(string.Join(" ", loot), actual.Loot);
    }
}
