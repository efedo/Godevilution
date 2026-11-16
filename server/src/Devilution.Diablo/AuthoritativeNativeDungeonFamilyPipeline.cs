using Devilution.Domain;

namespace Devilution.Diablo;

/** Detached result shared by family generators. It borrows no mutable state from the running world. */
internal sealed record AuthoritativeNativeDungeonFloorBuild(
    AuthoritativeNativePopulationBindings Owner,
    uint CharacterClassId,
    uint FinalRandomState,
    AuthoritativeCathedralFreshLevelHeroContext Hero,
    int LifeCurrentQ6,
    IReadOnlySet<int> InitialUniqueItemFlags,
    AuthoritativeNativeMonsterRuntimeAdapterResult Monsters,
    IReadOnlyList<AuthoritativeWorldObject> Objects,
    AuthoritativeCathedralItemRuntimeProfile Items,
    Action<DiabloWorldState, IReadOnlyList<AuthoritativeCatacombsDoorState>?> BindDoors,
    Action<DiabloWorldState> ValidateDoors)
{
    internal string Fingerprint => Owner.Fingerprint;
}

/** A family's generator, metadata and object/door policies enter the common chain at this boundary. */
internal sealed class AuthoritativeNativeDungeonFamilyPipeline(
    NativeDungeonFamilyDescriptor descriptor,
    Func<DiabloNativeFloorEntry, AuthoritativeNativeDungeonFloorBuild> generate)
{
    internal NativeDungeonFamilyDescriptor Descriptor { get; } = descriptor == NativeDungeonFamilies.For(descriptor.Family)
        && AuthoritativeNativeDungeonFamilyContext.HasPopulation(descriptor) ? descriptor : throw new InvalidDataException("A dungeon pipeline requires an installed family descriptor.");

    internal AuthoritativeNativeDungeonFloorBuild Build(DiabloNativeFloorEntry entry)
    {
        if (!AuthoritativeNativeDungeonFamilyContext.HasPopulation(Descriptor) || !Descriptor.Contains(entry.LevelId))
            throw new InvalidDataException("A native family pipeline cannot generate an unavailable or foreign depth.");
        var result = generate(entry);
        if ((NativeDungeonFamily)result.Owner.Family != Descriptor.Family
            || result.Owner.Depth != entry.LevelId || result.Owner.LevelId != entry.LevelId)
            throw new InvalidDataException("A native family generator returned a foreign floor owner.");
        return result;
    }
}
