namespace Devilution.Diablo;

/** Immutable family capabilities; new generators supply these rather than another admission/lifecycle path. */
internal sealed record AuthoritativeNativeDungeonObjectPolicy(
    AuthoritativeNativePopulationFamily Family,
    bool RequiresDoorCatalog,
    bool SupportsIntrinsicChestTraps,
    AuthoritativeCathedralItemObjectMutationPolicy DoorMutationPolicy,
    Func<int, bool> IsDoorType,
    Func<AuthoritativeWorldObject, bool> HasDoorProjection,
    Func<AuthoritativeCathedralThemeRoomState, AuthoritativeCathedralPopulationObjectState, bool> SupportsChest,
    Action<DiabloWorldState, AuthoritativeNativePopulationBindings, List<Action>?> ValidateDoors);

internal sealed partial class AuthoritativeNativePopulationBindings
{
    private static readonly AuthoritativeNativeDungeonObjectPolicy CathedralObjects = new(
        AuthoritativeNativePopulationFamily.Cathedral, false, false, AuthoritativeCathedralItemObjectMutationPolicy.CathedralDoor,
        type => type is 1 or 2, value => value.CathedralDoor is not null, IsSupportedNativeChest, (_, _, _) => { });
    private static readonly AuthoritativeNativeDungeonObjectPolicy CatacombsObjects = new(
        AuthoritativeNativePopulationFamily.Catacombs, true, true, AuthoritativeCathedralItemObjectMutationPolicy.CatacombsDoor,
        type => type is 42 or 43, _ => true, IsSupportedNativeCatacombsChest, (world, owner, deferred) => {
            if (deferred is null) world.ValidateNativeCatacombsDoors(owner);
            else deferred.Add(world.CaptureNativeCatacombsDoorValidation(owner));
        });

    private static readonly AuthoritativeNativeDungeonObjectPolicy CavesObjects = new(
        AuthoritativeNativePopulationFamily.Caves, true, true, AuthoritativeCathedralItemObjectMutationPolicy.CatacombsDoor,
        type => type is 74 or 75, _ => true, IsSupportedNativeCavesChest, (world, owner, deferred) => {
            if (deferred is null) world.ValidateNativeCatacombsDoors(owner);
            else deferred.Add(world.CaptureNativeCatacombsDoorValidation(owner));
        });

    private static readonly AuthoritativeNativeDungeonObjectPolicy HellObjects = new(
        AuthoritativeNativePopulationFamily.Hell, false, true, AuthoritativeCathedralItemObjectMutationPolicy.ExplicitlyRefused,
        _ => false, _ => false, IsSupportedNativeCavesChest, (_, _, _) => { });

    private static AuthoritativeNativeDungeonObjectPolicy DefaultObjectPolicy(AuthoritativeNativePopulationFamily family)
        => family switch {
            AuthoritativeNativePopulationFamily.Cathedral => CathedralObjects,
            AuthoritativeNativePopulationFamily.Catacombs => CatacombsObjects,
            AuthoritativeNativePopulationFamily.Caves => CavesObjects,
            AuthoritativeNativePopulationFamily.Hell => HellObjects,
            _ => throw new InvalidDataException("A native family must supply its object and door policy."),
        };

    internal AuthoritativeNativeDungeonObjectPolicy ObjectPolicy { get; }
}
