using Devilution.Data;
using Devilution.Domain;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeHellPopulationTests
{
    [Theory] [InlineData(1, true)] [InlineData(2, true)] [InlineData(3, false)] [InlineData(4, false)]
    public void EnchantedRandomShrinesAreRestrictedToNativeLevelTypesOneAndTwo(int levelType, bool enchanted)
    {
        var rng = new Devilution.Engine.DeterministicLegacyRandom(4);
        var type = DiabloWorldCommandProcessor.FindValidShrine(rng, DiabloGameMode.SinglePlayer, levelType);
        Assert.Equal(enchanted, type == 7);
        if (enchanted) Assert.Equal(new Devilution.Engine.DeterministicLegacyRandom(4).AdvanceSeed(), rng.State);
        else Assert.NotEqual(4U, rng.State);
    }

    [Theory]
    [InlineData(13, false)] [InlineData(14, false)] [InlineData(15, false)] [InlineData(16, false)]
    [InlineData(13, true)] [InlineData(14, true)] [InlineData(15, true)] [InlineData(16, true)]
    public void DetachedHellUsesNativePoolsWithoutInstallingRoutes(int depth, bool multiplayer)
    {
        var result = AuthoritativeHellPopulationGenerator.Generate(HellMetadataTestFixture.PopulationMetadata,
            depth, 2588, 0x13579BDF, new(11776, 1664, 10, 10, new(30, 31), true),
            gameMode: multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer);
        Assert.False(NativeDungeonFamilies.Hell.Available);
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
        Assert.NotEmpty(result.State.ActiveMonsterIds.Take(result.State.ActiveMonsterCount));
        Assert.DoesNotContain(result.State.ObjectSlots, o => o.Type is 1 or 2 or 42 or 43 or 53 or 54 or 74 or 75);
        Assert.DoesNotContain(result.Themes.Themes, t => t.ThemeType is 1 or 3 or 5);
        if (depth == 16) {
            Assert.Empty(result.Themes.Themes);
            Assert.Equal(new[] { 109, 108, 96, 110 }, result.Bestiary.SelectedNativeTypes.Take(4));
            Assert.Contains(result.State.MonsterSlots, m => m.Type == 110);
            Assert.Contains(result.State.MonsterSlots, m => m.UniqueType == 92);
            Assert.DoesNotContain(result.State.ObjectSlots, o => o.Type is >= 5 and <= 7 or >= 68 and <= 70);
        } else Assert.Contains(result.State.ObjectSlots, o => o.Type == 80);
        if (result.Themes.Themes.Count > 0) Assert.All(result.State.Transparency, t => Assert.True(t is 0 or 1));
        var ready = AuthoritativeHellPopulationGenerator.Prepare(result,
            new(0, false, false, false, 11776, new(0, 0), new(0, 0), true));
        Assert.Equal(result.FinalRandomState, ready.FinalRandomState);
    }
}
