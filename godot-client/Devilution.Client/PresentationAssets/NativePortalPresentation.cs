using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** ProcessTownPortal/ProcessRedPortal: sixteen opening ticks, followed by the second frame group's cycle. */
public sealed class NativePortalPresentation
{
    public const int OpeningTicks = 16;
    private readonly Dictionary<uint, (double Start, ulong LastTick, uint Remaining, bool Synced)> phases = [];
    public void Reset() => phases.Clear();
    public bool TryResolve(NativeSpriteCatalog? catalog, PortalSnapshot portal, string? hash, uint level,
        ulong snapshotTick, double presentationTick, out NativeSpriteSelection selection)
    {
        selection = default;
        if (catalog is null || AuthoritativePortalPresentation.Resolve(portal, level) is null) return false;
        // Dynamic owned portals publish the native 100->1 opening counter. Static level routes have no blue portal missile.
        if (portal.OwnerEntityId == 0) return false;
        var tick = double.IsFinite(presentationTick) ? Math.Max(snapshotTick, presentationTick) : snapshotTick;
        if (!phases.TryGetValue(portal.PortalId, out var phase) || snapshotTick < phase.LastTick || portal.RemainingTicks > phase.Remaining) {
            var synced = level == 0 || portal.RemainingTicks <= 100 - OpeningTicks;
            var ageAtAdmission = synced ? OpeningTicks : Math.Max(0d, 100d - portal.RemainingTicks);
            phase = (snapshotTick - ageAtAdmission, snapshotTick, portal.RemainingTicks, synced);
        }
        // Counter one is held forever by authority: do not restart the idle cycle at every admission.
        phase = (phase.Start, snapshotTick, portal.RemainingTicks, phase.Synced); phases[portal.PortalId] = phase;
        var age = Math.Max(0, tick - phase.Start);
        // SyncPortals starts an existing endpoint at idle frame zero. A live ProcessTownPortal group switch
        // is followed by ProcessMissiles' generic advance in the same tick, so its first idle frame is one.
        var group = age < OpeningTicks ? 0 : 1;
        var frame = group == 0 ? (int)Math.Floor(age) : (int)Math.Floor(age - OpeningTicks + (phase.Synced ? 0 : 1)) % 16;
        return TryFrame(catalog, (int)NativeMissileGraphic.TownPortal, hash, level, group, frame, out selection);
    }
    public static bool TryFrame(NativeSpriteCatalog? catalog, int graphic, string? hash, uint level, int group, int frame,
        out NativeSpriteSelection selection, string kind = "missile")
    {
        selection = default;
        if (catalog is null || !catalog.TryGetClip(kind, graphic, hash, level, out var clip) || clip.Blend != "opaque") return false;
        // Portal/status lists have fixed native group lengths; no per-draw scans or allocations.
        var portal = graphic is (int)NativeMissileGraphic.TownPortal or (int)NativeMissileGraphic.RedPortal;
        if (portal ? clip.Delays.Length != 2 || clip.Frames.Count != 32 : clip.Delays.Length != 1 || clip.Frames.Count != 1) return false;
        var offset = graphic is (int)NativeMissileGraphic.TownPortal or (int)NativeMissileGraphic.RedPortal ? group * 16 + frame : frame;
        if ((uint)offset >= clip.Frames.Count) return false;
        var region = clip.Frames[offset];
        if (region.Direction != group || region.Frame != frame) return false;
        selection = new(clip, region); return true;
    }
}

/** DrawPlayerIcons always uses frame zero, with Reflect sixteen pixels lower; Etherealize has no native graphic/tint. */
public static class NativePlayerStatusPresentation
{
    public const int ReflectVerticalOffset = 16;
    public const bool EtherealizeHasGraphic = false;
    public static bool TryResolve(NativeSpriteCatalog? catalog, bool reflect, string? hash, uint level, out NativeSpriteSelection selection)
        => NativePortalPresentation.TryFrame(catalog, (int)(reflect ? NativeMissileGraphic.Reflect : NativeMissileGraphic.ManaShield),
            hash, level, 0, 0, out selection, reflect ? "player-status" : "missile");
}
