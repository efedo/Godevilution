namespace Devilution.Diablo;

internal sealed partial class DiabloContentBootstrap
{
    private static IEnumerable<NativeSetLevelBuild> InstallSetLevels(AuthoritativeWorld world,
        AuthoritativeNativeCampaign campaign, AuthoritativeSetLevelAssets assets,
        IReadOnlyList<AuthoritativeCathedralDepthGenerationCandidate> cathedral,
        AuthoritativeCatacombsNativeDepths? catacombs, NativePopulationSidecarData sidecars,
        AuthoritativeMonsterTypeCatalog monsterTypes, string monsterFingerprint)
    {
        foreach (var rule in NativeSetLevelRule.Rules.Where(rule => campaign.IsSelected(rule.QuestId))) {
            var entrance = rule.Id == 2 ? catacombs?.ChamberEntrance
                : cathedral.SingleOrDefault(candidate => candidate.Level.LevelId == rule.ParentDepth)
                    ?.GenerationResult.QuestSites?.Entrance;
            if (entrance is not { } tile) continue;
            var build = NativeSetLevelBuild.Create(assets.Load(rule, campaign.SeedForDepth(rule.Id)),
                sidecars.Population, sidecars.Runtime, monsterTypes, monsterFingerprint);
            world.AddLevel(build.Dungeon.Geometry);
            world.AddWarpTarget(new(rule.EnterWarpId, rule.ParentDepth, tile.X, tile.Y,
                rule.LevelId, rule.Entry.X, rule.Entry.Y, rule.QuestId, targetSetLevelId: rule.Id));
            world.AddWarpTarget(new(rule.ReturnWarpId, rule.LevelId, rule.Exit.X, rule.Exit.Y,
                rule.ParentDepth, tile.X + rule.ReturnOffset.X, tile.Y + rule.ReturnOffset.Y));
            yield return build;
        }
    }
}
