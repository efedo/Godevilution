using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeQuestUniqueStateTests
{
    private const uint Warlord = 3012, Unique = 8;

    [Fact]
    public void LiveUniqueIsReturnedAndNotDefeated()
    {
        var scene = Scene();
        var boss = new MonsterSnapshot { EntityId = 5, LevelId = 13, Alive = true, NativeUniqueType = Unique };
        scene.Monsters.Add(boss);
        Assert.Same(boss, NativeQuestUniqueState.Require(scene, 13, Unique, Warlord));
        Assert.False(NativeQuestUniqueState.Defeated(scene, 13, Unique, Warlord));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, true, true)] // dying: the corpse follows when the row is replaced
    [InlineData(false, true, false, false)] // completed, but nothing shows the unique ever existed
    [InlineData(false, false, true, false)]
    public void AKillNeedsACorpseOrACompletedQuestWithItsDyingRow(bool corpse, bool completed, bool dying, bool defeated)
    {
        var scene = Scene();
        scene.Quests[0].Completed = completed;
        if (corpse) scene.Corpses.Add(new CorpseSnapshot { LevelId = 13, NativeUniqueType = Unique });
        if (dying) scene.Monsters.Add(new MonsterSnapshot { LevelId = 13, Alive = false, NativeUniqueType = Unique });
        Assert.Equal(defeated, NativeQuestUniqueState.Defeated(scene, 13, Unique, Warlord));
    }

    [Fact]
    public void AMissingUniqueIsNotTakenForAKillAndIsDescribed()
    {
        var scene = Scene();
        scene.Monsters.Add(new MonsterSnapshot { LevelId = 14, Alive = true, NativeUniqueType = 7, HitPoints = 300 });
        scene.Corpses.Add(new CorpseSnapshot { LevelId = 14, NativeUniqueType = Unique });
        scene.Corpses.Add(new CorpseSnapshot { LevelId = 13 });
        Assert.False(NativeQuestUniqueState.Defeated(scene, 13, Unique, Warlord));
        var failure = Assert.Throws<InvalidOperationException>(() => NativeQuestUniqueState.Require(scene, 13, Unique, Warlord));
        Assert.Contains("unique 8 is not alive on L13", failure.Message);
        Assert.Contains("quest variable=3, completed=False", failure.Message);
        Assert.Contains("7@L14:hp300", failure.Message);
    }

    private static Snapshot Scene() => new() {
        Players = { new PlayerSnapshot { LevelId = 13 } },
        Quests = { new QuestSnapshot { QuestId = Warlord, Variable1 = 3 } },
    };
}
