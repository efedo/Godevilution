using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Primitive evidence from the real canvas draw; keeps no texture or scene references. */
public readonly record struct NativeMonsterDrawObservation(ulong SnapshotTick, uint EntityId, uint LevelId,
    uint? NativeMonsterType, uint? NativeUniqueType, MonsterGraphic Graphic, int Direction, int Frame, bool Corpse,
    bool NativeArt, bool GenericFallback, string? AtlasPath, bool AnchorInsideViewport, string? Diagnostic);
