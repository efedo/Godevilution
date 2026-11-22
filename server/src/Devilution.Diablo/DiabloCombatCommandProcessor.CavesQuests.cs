namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    // items.cpp SpawnItem: multiplayer broadcasts the extra Brain before the normal drop.
    private AuthoritativeCathedralItemDeathTransaction? PrepareNativeMonsterLoot(
        AuthoritativeCombatTarget target, AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants,
        AuthoritativeCathedralThemeItemPlayerContext resources)
    {
        if (world.MushroomBrainFor(target) is not { } quest)
            return world.PrepareCathedralDeathLoot(target, player, participants, resources);

        uint? seed = null;
        var multiplayer = gameMode == DiabloGameMode.Multiplayer;
        if (multiplayer) {
            var spawn = new AuthoritativeCavesQuestSpawn(AuthoritativeCavesQuests.Brain, target.PositionX, target.PositionY,
                CavesQuestItemPlacement.Nearby);
            var brain = world.PrepareCavesQuestItem(target.LevelId, spawn, target.MonsterItemSeed, player, participants);
            seed = world.CommitCathedralDeathLoot(brain, () => AllocateWorldItemEntityId(participants));
        }
        var loot = world.PrepareCathedralDeathLoot(target, player, participants,
            resources, replacesLootWithBrain: !multiplayer, lootSeed: seed);
        quest.Variable1 = AuthoritativeCavesQuests.BrainSpawned;
        return loot;
    }
}
