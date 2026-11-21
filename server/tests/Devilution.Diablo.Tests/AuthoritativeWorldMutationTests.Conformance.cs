using System.Buffers.Binary;
using Devilution.Data;
using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class AuthoritativeWorldMutationTests
{
    internal static void LoadsAndNormalizesCellOverlayDefinitions()
    {
        var catalog = AuthoritativeWorldMutationCatalog.LoadTsv(
            "world_mutations.tsv",
            "mutation_id\tlevel_id\tblocked_cells_add\tblocked_cells_remove\tmissile_blocked_cells_add\tmissile_blocked_cells_remove\n"
                + "7\t1\t6, 6\t5\tnone\t5\n");

        var mutation = Assert.Single(catalog.Definitions);
        Assert.Equal(7U, mutation.MutationId);
        Assert.Equal([6], mutation.BlockedCellsAdd);
        Assert.Equal([5], mutation.BlockedCellsRemove);
        Assert.Equal([], mutation.MissileBlockedCellsAdd);
        Assert.Equal([5], mutation.MissileBlockedCellsRemove);
    }

    internal static void RejectsAmbiguousWorldMutationLevelTargets()
    {
        Assert.Throws<InvalidDataException>(() =>
            AuthoritativeWorldMutationCatalog.LoadTsv(
                "world_mutations.tsv",
                "mutation_id\tlevel_id\tset_level_id\tblocked_cells_add\n"
                    + "7\t1\t2\t4\n"));
    }

    internal static void RejectsObjectAndUniqueIdentityAnchorsTogether()
    {
        Assert.Throws<InvalidDataException>(() => new AuthoritativeWorldMutation(
            7,
            1,
            anchorEntityId: 20,
            anchorUniqueIdentity: "Snotspill"));
    }

    internal static void RejectsMultipleWorldMutationAnchorKinds()
    {
        Assert.Throws<InvalidDataException>(() => new AuthoritativeWorldMutation(
            7,
            1,
            anchorEntityId: 20,
            anchorSetLevelId: 6));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeWorldMutation(
            7,
            1,
            anchorSetLevelId: 6,
            anchorProceduralQuestPieceOriginId: 2201));
    }

    internal static void ProceduralQuestOriginAnchorResolvesStableSymbol()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("procedural_origin", "halls_book", 2201),
        ]);
        var catalog = AuthoritativeWorldMutationCatalog.LoadTsv(
            "world_mutations.tsv",
            "mutation_id\tlevel_id\tanchor_procedural_origin_symbol\tgeometry_rect_add\n"
                + "7\t1\thalls_book\t0,0,1,1\n",
            stableIds);

        Assert.Equal(2201U, Assert.Single(catalog.Definitions).AnchorProceduralQuestPieceOriginId);
    }

    internal static void SetLevelAnchorResolvesStableSymbol()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("set_level", "SL_ARENA_CHURCH", 6),
        ]);
        var catalog = AuthoritativeWorldMutationCatalog.LoadTsv(
            "world_mutations.tsv",
            "mutation_id\tlevel_id\tanchor_set_level_symbol\tgeometry_rect_add\n"
                + "7\t1\tSL_ARENA_CHURCH\t0,0,1,1\n",
            stableIds);

        Assert.Equal(6, Assert.Single(catalog.Definitions).AnchorSetLevelId);
    }

    internal static void MutationValidationRejectsAnUnknownSecondaryFollowUpMutation()
    {
        var @object = new AuthoritativeWorldObject(
            20,
            4,
            1,
            1,
            0,
            questId: 30,
            effectKind: AuthoritativeObjectEffectKind.QuestSequence,
            effectAmount: 1,
            questSequenceFollowUpKind: AuthoritativeQuestSequenceFollowUpKind.SpawnNativeMonster,
            questSequenceFollowUpAmount: 137,
            questSequenceFollowUpWorldMutationId: 99);
        var mutations = new AuthoritativeWorldMutationCatalog([
            new AuthoritativeWorldMutation(137, 1),
        ]);

        var exception = Assert.Throws<InvalidDataException>(() =>
            AuthoritativeWorldObjectCatalog.ValidateMutationRequirements([@object], mutations));

        Assert.Contains("unknown world mutation 99", exception.Message, StringComparison.Ordinal);
    }

    internal static void ResolvesSetLevelMutationTargetsToRuntimeLevels()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("set_level", "SL_BONECHAMB", 2),
        ]);
        var catalog = AuthoritativeWorldMutationCatalog.LoadTsv(
            "world_mutations.tsv",
            "mutation_id\tset_level_id\tset_level_symbol\tactive_map\tblocked_cells_add\n"
                + "7\t2\tSL_BONECHAMB\t1\t4\n",
            stableIds);

        var mutation = Assert.Single(catalog.Definitions);
        Assert.Equal(
            AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(2, activeMap: true),
            mutation.LevelId);
        Assert.Equal([4], mutation.BlockedCellsAdd);
    }
}
