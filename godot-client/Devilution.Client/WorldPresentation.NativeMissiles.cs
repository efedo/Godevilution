using Devilution.Client.PresentationAssets;
using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly NativeSpriteAssets nativeMissileAssets = new("GODEVILUTION_NATIVE_MISSILE_PACK", "missiles");
    private readonly Dictionary<uint, uint> nativeMissileUniqueSources = [];
    private object? nativeMissileSourceMonsters, nativeMissileSourceCorpses;
    private void ObserveNativeMissileSources()
    {
        if (snapshot is null || ReferenceEquals(nativeMissileSourceMonsters, snapshot.Monsters) && ReferenceEquals(nativeMissileSourceCorpses, snapshot.Corpses)) return;
        nativeMissileSourceMonsters = snapshot.Monsters; nativeMissileSourceCorpses = snapshot.Corpses;
        nativeMissileUniqueSources.Clear();
        foreach (var source in snapshot.Monsters) if (source.HasNativeUniqueType) nativeMissileUniqueSources[source.EntityId] = source.NativeUniqueType;
        foreach (var source in snapshot.Corpses) if (source.HasNativeUniqueType) nativeMissileUniqueSources[source.EntityId] = source.NativeUniqueType;
    }
    private readonly List<NativeSpriteDrawObservation> nativeMissileDraws = [];
    internal IReadOnlyList<NativeSpriteDrawObservation> BorrowNativeMissileDrawing() => nativeMissileDraws;
    internal void ObserveNativeMissileArtFrame(NativeSpriteJourneyEvidence evidence)
    {
        // The candidate check is independent of _Draw, including a missing/disabled retained actor canvas.
        evidence.Observe(nativeMissileDraws);
        if (snapshot is null) return;
        var size = nativeSceneViewport is { } view ? new Vector2(view.ViewportWidth, view.ViewportHeight) : GetViewportRect().Size;
        var bounds = new Rect2(Vector2.Zero, size);
        for (var i = 0; i < snapshot.Projectiles.Count; i++) {
            var projectile = snapshot.Projectiles[i];
            if (!AuthoritativeEntityPositionProjection.IsVisibleOnActiveLevel(projectile.LevelId, currentLevel.Id)
                || ProjectilePresentationStyle.Resolve(projectile) == Devilution.Client.Protocol.ProjectilePresentationKind.Hidden) continue;
            var point = NativeMissilePresentation.Position(projectile, snapshot.Tick, nativePlayerPresentationTick ?? snapshot.Tick, snapshot);
            if (bounds.HasPoint(ToScreen(point.X, point.Y))) evidence.ExpectDraw(currentLevel.Id, projectile.EntityId);
        }
    }
    private void BindNativeMissileArt(string? hash, uint level) {
        if (nativeMissileAssets.Hash != hash || nativeMissileAssets.Level != level) nativePortalPresentation.Reset();
        nativeMissileAssets.Bind(hash, level);
    }
    private bool TryDrawNativeMissile(ProjectileSnapshot projectile)
    {
        var tick = nativePlayerPresentationTick ?? snapshot!.Tick;
        var resolved = NativeMissilePresentation.TryResolve(nativeMissileAssets.Catalog, projectile, nativeMissileAssets.Hash,
            currentLevel.Id, snapshot!.Tick, tick, out var selection,
            nativeMissileUniqueSources.TryGetValue(projectile.SourceEntityId, out var unique) ? unique : null);
        var position = NativeMissilePresentation.Position(projectile, snapshot.Tick, tick, snapshot);
        var anchor = ToScreen(position.X, position.Y);
        var native = resolved && nativeMissileAssets.TryTexture(selection.Region.AtlasId, out _);
        if (native && nativeMissileAssets.TryTexture(selection.Region.AtlasId, out var texture)) {
            var f = selection.Region;
            RecordWorldDraw(NativeWorldDrawKind.Missile, anchor, true, projectile.EntityId, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height));
            DrawTextureRectRegion(texture, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height), new Rect2(f.X, f.Y, f.Width, f.Height));
        }
        if (recordDrawDiagnostics) {
            var size = nativeSceneViewport is { } viewport ? new Vector2(viewport.ViewportWidth, viewport.ViewportHeight) : GetViewportRect().Size;
            nativeMissileDraws.Add(new(snapshot.Tick, projectile.EntityId, currentLevel.Id, projectile.NativeAnimation is { } a ? (int)a.Graphic : null,
                native, new Rect2(Vector2.Zero, size).HasPoint(anchor), native ? null : nativeMissileAssets.Diagnostic));
        }
        return native;
    }
}
