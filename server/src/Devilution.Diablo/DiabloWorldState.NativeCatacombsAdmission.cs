namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    internal static DiabloWorldState CreateNativeCatacombsFloor(AuthoritativeCatacombsNativePopulationBuild build,
        AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells, AuthoritativeMonsterMissileCatalog missiles,
        IReadOnlyList<AuthoritativeNativeRangedAction>? rangedActions = null)
        => CreateNativeDungeonFloor(build.AsDungeonFloor(), items, spells, missiles, rangedActions);

    internal NativeDungeonFloorAdmission PrepareNativeCatacombsFloorAdmission(AuthoritativeCatacombsNativePopulationBuild build,
        AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells, AuthoritativeMonsterMissileCatalog missiles,
        IReadOnlyList<AuthoritativePlayerState> participants, bool verifyAtCommit = true)
        => PrepareNativeDungeonFloorAdmission(build.AsDungeonFloor(), items, spells, missiles, participants, verifyAtCommit);

    internal void CommitNativeCatacombsFloorAdmission(NativeDungeonFloorAdmission admission)
        => CommitNativeDungeonFloorAdmission(admission);
}
