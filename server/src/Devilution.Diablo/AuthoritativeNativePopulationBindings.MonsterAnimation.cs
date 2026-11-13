namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativePopulationBindings
{
    /** Immutable native animation metadata is already owned by the generated floor. */
    internal AuthoritativeCathedralPopulationMonsterDefinition? MonsterAnimationDefinition(int nativeType)
        => populationMonsterDefinitions.GetValueOrDefault(nativeType);
}
