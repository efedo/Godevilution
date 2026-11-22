using Devilution.Protocol.V1;
using Devilution.Protocol;
using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

public readonly record struct NativeMonsterSelection(NativeMonsterClip Clip, NativeMonsterFrameRegion Region,
    MonsterGraphic Graphic, int Direction, int Frame)
{
    public int AtlasId => Region.AtlasId ?? Clip.AtlasId;
}
public readonly record struct NativeMonsterDestination(double X, double Y, int Width, int Height);

/** Projects server action cursors and timed native steps; owns only the last visible frame for petrification. */
public sealed class NativeMonsterPresentation
{
    private readonly Dictionary<uint, (uint Type, int? Unique, uint Level, NativeMonsterSelection Selection)> lastFrames = [];
    public void Reset() => lastFrames.Clear();

    public bool TryResolve(NativeMonsterCatalog? catalog, MonsterSnapshot state, string? hash, uint level,
        ulong snapshotTick, double presentationTick, out NativeMonsterSelection selection, out string diagnostic,
        bool infrared = false, uint? setLevelRenderDepth = null)
    {
        selection = default;
        if (catalog is null || !state.HasNativeMonsterType || !AuthoritativeLevelVisibility.IsVisible(state.LevelId, level)
            || setLevelRenderDepth is { } depth && !NativeSetLevelPresentation.Matches(level, depth)
            || !catalog.TryGetLocation(hash, setLevelRenderDepth ?? level, out var location)) {
            diagnostic = "Native monster art/type is unavailable or not bound to this profile and level."; return false;
        }
        if (state.HasNativeUniqueType && state.NativeUniqueType > 99) {
            diagnostic = "Native unique variant is invalid."; return false;
        }
        var unique = state.HasNativeUniqueType ? (int)state.NativeUniqueType : (int?)null;
        if (state.NativeMonsterType > 137 || unique is < 0 or > 99 || state.Direction is < 0 or > 7) {
            diagnostic = "Native monster type, unique variant or direction is invalid."; return false;
        }
        var tick = double.IsFinite(presentationTick) ? Math.Max(snapshotTick, presentationTick) : snapshotTick;
        if (state.Petrified && state.Animation is null && lastFrames.TryGetValue(state.EntityId, out var last)
            && last.Type == state.NativeMonsterType && last.Unique == unique && last.Level == level) {
            var frozen = last.Selection;
            if (TryAppearance(catalog, state, location, frozen.Graphic, unique, infrared, out var translated)
                && translated.Key != frozen.Clip.Key)
                frozen = new(translated, translated.Frame(frozen.Direction, frozen.Frame), frozen.Graphic, frozen.Direction, frozen.Frame);
            selection = frozen; diagnostic = ""; return true;
        }
        var firstFrozenFrame = state.Petrified && state.Animation is null;
        var graphic = state.Animation?.Graphic ?? (firstFrozenFrame ? MonsterGraphic.Stand : state.Moving ? MonsterGraphic.Walk : MonsterGraphic.Stand);
        if (!TryAppearance(catalog, state, location, graphic, unique, infrared, out var clip)) {
            diagnostic = $"Native monster type {state.NativeMonsterType}, variant {unique}, {graphic} art is missing."; return false;
        }
        int frame;
        if (state.Animation is { } animation) {
            if (!TryActionFrame(animation, clip, snapshotTick, tick, state.Petrified, out frame, out diagnostic)) return false;
        } else if (firstFrozenFrame) {
            frame = 0; // A fresh host has no visible pre-petrification frame to retain.
        } else if (state.Moving) {
            var start = state.MovementStartedTick; var end = state.MovementEffectTick;
            var progress = end > start ? Math.Clamp((tick - start) / (end - start), 0, 1) : 0;
            frame = Math.Min(clip.FrameCount - 1, (int)Math.Floor(progress * clip.FrameCount));
        } else {
            frame = (int)(Math.Floor((state.Petrified ? snapshotTick : tick) / clip.TicksPerFrame) % clip.FrameCount);
        }
        selection = new(clip, clip.Frame(state.Direction, frame), graphic, state.Direction, frame);
        lastFrames[state.EntityId] = (state.NativeMonsterType, unique, level, selection);
        diagnostic = ""; return true;
    }

    private static bool TryAppearance(NativeMonsterCatalog catalog, MonsterSnapshot state, string location,
        MonsterGraphic graphic, int? unique, bool infrared, out NativeMonsterClip clip)
        => state.Petrified && !infrared && catalog.TryGetClip(state.NativeMonsterType, null, location, (int)graphic, out clip, petrified: true)
            || catalog.TryGetClip(state.NativeMonsterType, infrared ? null : unique, location, (int)graphic, out clip);

    // Dead Stone Curse targets may remain as model actors after the shatter missile expires.
    public static bool IsStoneCorpse(MonsterSnapshot state) => !state.Alive && state.Petrified && state.HasNativeMonsterType;

    public static bool HasStoneShatter(uint entityId, IReadOnlyList<ProjectileSnapshot> projectiles)
    {
        for (var i = 0; i < projectiles.Count; i++) {
            var projectile = projectiles[i];
            if (projectile.TargetEntityId == entityId && projectile.RemainingTicks > 0
                && ((AuthoritativeProjectileBehavior)projectile.Behavior == AuthoritativeProjectileBehavior.StoneCurse
                    || projectile.NativeAnimation?.Graphic == (uint)NativeMissileGraphic.StoneCurseShatter))
                return true;
        }
        return false;
    }

    public static bool TryResolveCorpse(NativeMonsterCatalog? catalog, CorpseSnapshot state, string? hash, uint level,
        out NativeMonsterSelection selection, out string diagnostic)
        => TryResolveCorpse(catalog, state, hash, level, 0, 0, out selection, out diagnostic);

    /** Corpses own native death playback immediately; its absence means the terminal Death frame. */
    public static bool TryResolveCorpse(NativeMonsterCatalog? catalog, CorpseSnapshot state, string? hash, uint level,
        ulong snapshotTick, double presentationTick, out NativeMonsterSelection selection, out string diagnostic,
        uint? setLevelRenderDepth = null)
    {
        selection = default;
        if (catalog is null || state.NativeStoneShatter || !state.HasNativeMonsterType || state.NativeMonsterType > 137
            || !AuthoritativeLevelVisibility.IsVisible(state.LevelId, level) || state.Direction is < 0 or > 7
            || state.HasNativeUniqueType && state.NativeUniqueType > 99
            || setLevelRenderDepth is { } depth && !NativeSetLevelPresentation.Matches(level, depth)
            || !catalog.TryGetLocation(hash, setLevelRenderDepth ?? level, out var location)
            || !catalog.TryGetClip(state.NativeMonsterType, state.HasNativeUniqueType ? (int)state.NativeUniqueType : null,
                location, (int)MonsterGraphic.Death, out var clip)) {
            diagnostic = "Native monster corpse type, variant, direction or Death art is unavailable."; return false;
        }
        var frame = clip.FrameCount - 1;
        if (state.Animation is { } animation) {
            if (animation.Graphic != MonsterGraphic.Death) {
                diagnostic = "Native corpse animation must use Death art."; return false;
            }
            if (!TryActionFrame(animation, clip, snapshotTick, presentationTick, false, out frame, out diagnostic)) return false;
        }
        selection = new(clip, clip.Frame(state.Direction, frame), MonsterGraphic.Death, state.Direction, frame);
        diagnostic = ""; return true;
    }

    private static bool TryActionFrame(MonsterAnimationSnapshot animation, NativeMonsterClip clip,
        ulong snapshotTick, double presentationTick, bool publishedOnly, out int frame, out string diagnostic)
    {
        frame = 0;
        if (animation.TicksPerFrame > 64 || animation.FrameCount is 0 or > 64
            || animation.Frame >= animation.FrameCount
            || (animation.TicksPerFrame != 0 && animation.FrameTick >= animation.TicksPerFrame)
            || animation.FrameCount > clip.FrameCount) {
            diagnostic = "Native monster action cursor is outside its source frames."; return false;
        }
        // monsters.cpp ProcessMonsters: ALLOW_SPECIAL holds Gargoyles; LOCK_ANIMATION reverses healing/fades.
        if (publishedOnly || animation.TicksPerFrame == 0) {
            frame = (int)animation.Frame; diagnostic = ""; return true;
        }
        var elapsed = double.IsFinite(presentationTick) ? Math.Max(0, presentationTick - snapshotTick) : 0;
        var advance = Math.Floor((animation.FrameTick + elapsed) / animation.TicksPerFrame);
        frame = (int)(animation.Reverse ? Math.Max(0, animation.Frame - advance)
            : Math.Min(animation.FrameCount - 1, animation.Frame + advance));
        diagnostic = ""; return true;
    }

    /** DrawMonsterHelper/CombatActor: inclusive raster bottom at the interpolated tile anchor, centered by monstdat width. */
    public static NativeMonsterDestination Place(double anchorX, double anchorY, NativeMonsterSelection selection)
        => new(anchorX + selection.Region.AnchorX, anchorY + selection.Region.AnchorY, selection.Region.Width, selection.Region.Height);
}
