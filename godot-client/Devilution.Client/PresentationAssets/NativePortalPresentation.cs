using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** ProcessTownPortal/ProcessRedPortal: sixteen opening ticks, followed by the second frame group's cycle. */
public sealed class NativePortalPresentation
{
    public const int OpeningTicks = 16;
    private readonly Dictionary<uint, (double Start, ulong LastTick, uint Remaining, bool Synced)> phases = [];
    private uint? observedLevel;
    private readonly HashSet<uint> observed = [];
    private readonly List<uint> removed = [];
    public void Reset() { phases.Clear(); observedLevel = null; observed.Clear(); }

    /** SyncPortals idles existing endpoints on entry/resume. AddPortalInTown opens a newly observed endpoint. */
    public void Observe(Snapshot snapshot, uint level)
    {
        if (observedLevel != level) Reset();
        var entering = observedLevel is null;
        observedLevel = level;
        observed.Clear();
        foreach (var portal in snapshot.Portals) {
            if (portal.OwnerEntityId == 0 || AuthoritativePortalPresentation.Resolve(portal, level) is null) continue;
            observed.Add(portal.PortalId);
            if (!phases.TryGetValue(portal.PortalId, out var phase) || snapshot.Tick < phase.LastTick || portal.RemainingTicks > phase.Remaining)
                phases[portal.PortalId] = Initial(portal, level, snapshot.Tick, entering);
        }
        if (snapshot.LevelGeometry.FirstOrDefault(value => value.LevelId == level) is { } geometry)
            foreach (var warp in geometry.WarpTriggers) {
                if (!IsBetrayerPortal(warp)) continue;
                observed.Add(warp.WarpId);
                if (!phases.ContainsKey(warp.WarpId))
                    phases[warp.WarpId] = (snapshot.Tick, snapshot.Tick, 100, false);
            }
        removed.Clear();
        foreach (var id in phases.Keys) if (!observed.Contains(id)) removed.Add(id);
        foreach (var id in removed) phases.Remove(id);
    }

    private static (double Start, ulong LastTick, uint Remaining, bool Synced) Initial(PortalSnapshot portal, uint level, ulong tick, bool entering)
    {
        var synced = entering || level != 0 && portal.RemainingTicks <= 100 - OpeningTicks;
        var age = synced ? OpeningTicks : level == 0 ? 0 : Math.Max(0d, 100d - portal.RemainingTicks);
        return (tick - age, tick, portal.RemainingTicks, synced);
    }
    public bool TryResolve(NativeSpriteCatalog? catalog, PortalSnapshot portal, string? hash, uint level,
        ulong snapshotTick, double presentationTick, out NativeSpriteSelection selection, uint? artDepth = null)
    {
        selection = default;
        if (catalog is null || AuthoritativePortalPresentation.Resolve(portal, level) is null) return false;
        // Dynamic owned portals publish the native 100->1 opening counter. Static level routes have no blue portal missile.
        if (portal.OwnerEntityId == 0) return false;
        var tick = double.IsFinite(presentationTick) ? Math.Max(snapshotTick, presentationTick) : snapshotTick;
        if (!phases.TryGetValue(portal.PortalId, out var phase) || snapshotTick < phase.LastTick || portal.RemainingTicks > phase.Remaining) {
            // Legacy direct consumers have no observation baseline; production always calls Observe on admission.
            phase = Initial(portal, level, snapshotTick, observedLevel is null && level == 0);
        }
        // Counter one is held forever by authority: do not restart the idle cycle at every admission.
        phase = (phase.Start, snapshotTick, portal.RemainingTicks, phase.Synced); phases[portal.PortalId] = phase;
        var age = Math.Max(0, tick - phase.Start);
        // SyncPortals starts an existing endpoint at idle frame zero. A live ProcessTownPortal group switch
        // is followed by ProcessMissiles' generic advance in the same tick, so its first idle frame is one.
        var group = age < OpeningTicks ? 0 : 1;
        var frame = group == 0 ? (int)Math.Floor(age) : (int)Math.Floor(age - OpeningTicks + (phase.Synced ? 0 : 1)) % 16;
        return TryFrame(catalog, (int)NativeMissileGraphic.TownPortal, hash, artDepth ?? level, group, frame, out selection);
    }
    public static bool IsBetrayerPortal(WarpTriggerSnapshot warp)
        => warp.Available && NativeSetLevelPresentation.IsBetrayerPortal(warp.WarpId);

    public int BetrayerRadius(uint id, ulong snapshotTick, double tick)
        => Math.Min(15, 1 + (int)Math.Min(OpeningTicks, BetrayerAge(id, snapshotTick, tick)));

    private double BetrayerAge(uint id, ulong snapshotTick, double tick)
        => Math.Max(0, (double.IsFinite(tick) ? Math.Max(snapshotTick, tick) : snapshotTick)
            - (phases.TryGetValue(id, out var phase) ? phase.Start : snapshotTick));

    public bool TryResolveBetrayer(NativeSpriteCatalog? catalog, WarpTriggerSnapshot warp, string? hash, uint artDepth,
        ulong snapshotTick, double tick, out NativeSpriteSelection selection)
    {
        var age = BetrayerAge(warp.WarpId, snapshotTick, tick);
        var group = age < OpeningTicks ? 0 : 1;
        var frame = (int)((Math.Floor(age) + group) % OpeningTicks);
        selection = default;
        return IsBetrayerPortal(warp)
            && TryFrame(catalog, (int)NativeMissileGraphic.RedPortal, hash, artDepth, group, frame, out selection);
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
    public static bool UseInfravision(bool local, bool viewerInfravision, byte cellLight, bool tileLit = true)
        => !local && (!tileLit || viewerInfravision && cellLight > 8);

    public static bool TryResolve(NativeSpriteCatalog? catalog, bool reflect, string? hash, uint level, out NativeSpriteSelection selection,
        bool infravision = false)
        => NativePortalPresentation.TryFrame(catalog, (int)(reflect ? NativeMissileGraphic.Reflect : NativeMissileGraphic.ManaShield),
            hash, level, 0, 0, out selection, infravision ? "player-status-infra" : reflect ? "player-status" : "missile");
}
