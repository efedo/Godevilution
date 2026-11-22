using Devilution.Data;
using Devilution.Diablo;
using Devilution.Domain;
using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Tests;

/** Archive-free campaign maps for native Hell simulation and TCP menu tests. */
internal static class NativeHellCampaignTestFixture
{
    private static readonly string Repository = HellMetadataTestFixture.RepositoryRoot();
    internal static readonly TsvTable Speech = TsvTable.Parse(NativeCampaignContent.HellSpeechTable,
        "warlord_ticks\tlachdanan_ticks\n3\t4\n");
    private static readonly ContentPack QuestPack = CampaignPack();
    private static readonly Lazy<ContentPack> CampaignCatacombs = new(() => CavesRunTestFixture.Catacombs(
        NativeShrineTestFixture.CreateCathedralMetadata(),
        new[] { 0U, 1U }.SelectMany(seed => Enumerable.Range(5, 4).Select(depth => AuthoritativeCatacombsGenerator.Generate(
            depth, AuthoritativeNativeCampaign.CreateDungeonSeeds(seed)[depth], AuthoritativeCatacombsEntry.Main)))));

    private static ContentPack CampaignPack()
    {
        var cathedralSpeech = TsvTable.Parse(AuthoritativeCathedralQuestPieces.SpeechTable,
            "gharbad_ticks\tsnotspill_ticks\n3\t4\n");
        var pack = AuthoritativeCathedralQuestPieces.CreatePack(path => File.ReadAllBytes(Path.Combine(Repository, "test/fixtures", path)),
            cathedralSpeech, includeCaves: true);
        return new(pack.Id, pack.Version, pack.Tables.Append(Speech).ToArray(), pack.Dependencies, pack.Overlays,
            pack.Schema, pack.DependencyConstraints, pack.Assets);
    }

    internal static DiabloContentActivation Activate(uint seed, NativeQuestMode? mode, bool oldProfile = false,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer, AuthoritativeHellPopulationMetadata? hellMetadata = null)
    {
        var source = HellRoutingTestFixture.Content.Manifest;
        var pack = oldProfile ? NativeCampaignContent.RetainedQuestPacks(QuestPack).First() : QuestPack;
        var packs = source.Packs.Select(value => value.Id switch {
            AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId => CampaignCatacombs.Value,
            AuthoritativeHellPopulationMetadata.ProfileSidecarPackId => (hellMetadata ?? HellMetadataTestFixture.QuestRoutingMetadata).ToProfileSidecar(),
            _ => WithQuestFootprints(value, (VeilOfSteel, 2, 2), (GoldenElixir, 1, 1)),
        }).Append(pack).ToArray();
        return new DiabloContentBootstrap(DiabloSimulationFactory.Instance,
            AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1, enableCaves: true, enableHell: true)
            .ActivateNativeTownClass(ComposedContent.Compose(new(source.Id, source.Version, packs)), 0, seed,
                gameMode, mode);
    }

    internal static void MaterializeFinalFloor(DiabloSimulation simulation, AuthoritativePlayerState hero)
    {
        // Exercise real L16 admission without invoking Q7's L15 trigger or marking Betrayer complete.
        var world = simulation.WorldState;
        const uint level = AuthoritativeDiabloQuads.Level;
        hero.LevelId = level - 1;
        var entry = world.PrepareNativeProgressionEntry(hero, level, [], simulation.Items!, simulation.Spells)!.Value;
        world.CommitNativeProgressionEntry(entry.Admission, entry.Entry);
        hero.LevelId = level;
        var position = world.World!.GetStartPosition(level);
        hero.PositionX = position.X;
        hero.PositionY = position.Y;
    }

    internal static ContentPack WithQuestFootprints(ContentPack pack,
        params (int Index, int Width, int Height)[] additional)
    {
        var footprints = pack.Tables.SingleOrDefault(table => table.SourcePath.EndsWith("native-rogue-l1-inventory.tsv", StringComparison.Ordinal));
        if (footprints is null) return pack;
        // Match the published Diablo footprint rows for quest items. The Hellfire-only Bovine Plate has no row.
        (int Index, int Width, int Height)[] requested = [(6, 2, 3), (12, 2, 3), (13, 2, 2),
            (16, 2, 3), (17, 2, 2), (18, 1, 1), (19, 2, 2), (20, 1, 1), (AuthoritativeCavesQuests.GriswoldEdgeItem, 1, 3)];
        var rows = NativeShrineTestFixture.CreateCathedralMetadata().Items.Catalog.Items;
        var added = requested.Concat(additional).Where(item => !footprints.Rows.Any(row => row.RequiredInt32("native_item_index") == item.Index));
        var table = TsvTable.Parse(footprints.SourcePath, footprints.ToCanonicalTsv()
            + string.Concat(added.Select(item => $"{item.Index}\t{rows.Single(row => row.NativeItemIndex == item.Index).CursorGraphic + 12}"
                + $"\t{item.Width * 28}\t{item.Height * 28}\t{item.Width}\t{item.Height}\n")));
        return new(pack.Id, pack.Version, pack.Tables.Select(value => value == footprints ? table : value).ToArray(),
            pack.Dependencies, pack.Overlays, pack.Schema, pack.DependencyConstraints, pack.Assets);
    }
}
