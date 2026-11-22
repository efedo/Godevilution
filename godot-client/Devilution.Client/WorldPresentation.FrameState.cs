using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Google.Protobuf.Collections;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private Snapshot? appliedPresentationSnapshot;
    private readonly bool recordDrawDiagnostics = Diagnostics.ClientFrameEvidenceRecorder.RequestsDetailedPresentationHistory(
        System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"),
        System.Environment.GetEnvironmentVariable("GODEVILUTION_PRESENTATION_HISTORY"));
    private ulong? appliedPresentationRevision;
    private bool snapshotDataChanged, nativePresentationMembers;
    private readonly HashSet<uint> activePresentationEntities = [];
    private PlayerSnapshot[] visiblePlayers = [];
    private MonsterSnapshot[] visibleMonsters = [];
    private WorldItemSnapshot[] visibleItems = [];
    private ObjectSnapshot[] visibleObjects = [];
    private CorpseSnapshot[] visibleCorpses = [];
    private PortalSnapshot[] visiblePortals = [];
    private ProjectileSnapshot[] visibleProjectiles = [];
    private readonly PresentationChangeGate<(string?, uint)> objectBindingChanges = new();
    private readonly PresentationChangeGate<(string?, string, RepeatedField<NativeTownResidentSnapshot>?)> townerBindingChanges = new();

    private void RefreshPresentationMembers(PlayerSnapshot? player, LevelGeometrySnapshot? geometry, int radius)
    {
        if (snapshot is null || player is null) return;
        var level = player.LevelId;
        var native = nativeSceneFamily is not null && level != 0;
        if (!snapshotDataChanged && native == nativePresentationMembers) return;
        nativePresentationMembers = native;
        var diablo = NativeDiabloPresentation.DyingBoss(snapshot, level);
        nativeVisibility.Update(native ? geometry : null, snapshot.Players, level, player.EntityId,
            diablo is null ? null : (diablo.PositionX, diablo.PositionY));
        var infra = native && NativeActorLighting.ViewerInfravision(player);
        var ordinaryVision = native ? null : geometry;

        // DrawDungeon shades objects, items and corpses by dLight without the actors' Lit gate.
        visiblePlayers = snapshot.Players.Where(value => value.EntityId == player.EntityId
            || AuthoritativeNativeVisionVisibility.IsVisible(value.LevelId, value.PositionX, value.PositionY,
                level, ordinaryVision, player.PositionX, player.PositionY, radius)
            && (!native || infra || nativeVisibility.IsLit(value.PositionX, value.PositionY))).ToArray();
        visibleMonsters = snapshot.Monsters.Where(MonsterDrawable).ToArray();
        visibleItems = snapshot.WorldItems.Where(value => AuthoritativeWorldItemPresentationVisibility.IsVisible(
            value, level, ordinaryVision, player.PositionX, player.PositionY, radius)).ToArray();
        visibleObjects = snapshot.Objects.Where(value => AuthoritativeObjectPresentationVisibility.IsVisible(
            value, level, ordinaryVision, player.PositionX, player.PositionY, radius)).ToArray();
        visibleCorpses = snapshot.Corpses.Where(value => AuthoritativeCorpsePresentationVisibility.IsVisible(
            value, level, ordinaryVision, player.PositionX, player.PositionY, radius)
            && (!native || !value.NativeStoneShatter || !NativeMonsterPresentation.HasStoneShatter(value.EntityId, snapshot.Projectiles))).ToArray();
        visiblePortals = snapshot.Portals.Where(value => AuthoritativePortalPresentation.Resolve(
            value, level, ordinaryVision, player.PositionX, player.PositionY, radius) is not null).ToArray();
        visibleProjectiles = snapshot.Projectiles.Where(value =>
            AuthoritativeEntityPositionProjection.IsVisibleOnActiveLevel(value.LevelId, level)
            && ProjectilePresentationStyle.Resolve(value) != Devilution.Client.Protocol.ProjectilePresentationKind.Hidden).ToArray();

        bool MonsterDrawable(MonsterSnapshot value)
        {
            if (!native) return AuthoritativeMonsterPresentationVisibility.IsDrawable(value, level,
                geometry, player.PositionX, player.PositionY, radius);
            if (NativeMonsterPresentation.IsStoneCorpse(value))
                return AuthoritativeLevelVisibility.IsVisible(value.LevelId, level)
                    && !NativeMonsterPresentation.HasStoneShatter(value.EntityId, snapshot.Projectiles);
            return AuthoritativeMonsterPresentationVisibility.IsDrawable(value, level)
                && (nativeVisibility.IsLit(value.PositionX, value.PositionY)
                    || infra && (NativeRenderSol(value.PositionX, value.PositionY) & 5) == 0);
        }
    }
}
