using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

internal sealed record NativeFightFrame(string File, ulong SnapshotTick, string Graphic, int Frame, int Direction);
internal sealed record NativeFightCapture(uint LevelId, uint EntityId, uint NativeMonsterType,
    NativeFightFrame Fight, NativeFightFrame Corpse);
internal readonly record struct NativeFightCaptureRequest(NativeMonsterDrawObservation Draw, string File);

/** A visible fight/corpse pair comes from the same clicked target and the exact rendered frames saved to disk. */
internal sealed class NativeMonsterFightCaptureEvidence
{
    private readonly uint first, last;
    internal NativeMonsterFightCaptureEvidence(uint first, uint last)
    {
        if (!NativeDungeonArtScope.Contains(first) || first > last || !NativeDungeonArtScope.Contains(last))
            throw new ArgumentOutOfRangeException(nameof(first));
        this.first = first; this.last = last;
    }
    internal bool Includes(uint level) => level >= first && level <= last;
    private sealed class Floor
    {
        public uint Target;
        public ulong Since;
        public NativeMonsterDrawObservation? Fight;
        public NativeFightFrame? FightFile, CorpseFile;
    }
    private readonly Dictionary<uint, Floor> floors = [];

    internal void Target(uint level, uint entity, ulong tick)
    {
        if (level < first || level > last || entity == 0) return;
        if (!floors.TryGetValue(level, out var floor)) floors.Add(level, floor = new());
        if (floor.Target == entity || floor.CorpseFile is not null) return;
        floor.Target = entity; floor.Since = tick;
    }

    internal bool HasFight(uint level, uint entity) => HasPair(level)
        || floors.TryGetValue(level, out var floor) && floor.Fight?.EntityId == entity;
    internal bool HasPair(uint level) => floors.TryGetValue(level, out var floor) && floor.CorpseFile is not null;

    internal NativeFightCaptureRequest? Select(IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        foreach (var (level, floor) in floors) {
            if (floor.CorpseFile is not null) continue;
            // Complete an existing pair before considering a later attack target.
            if (floor.Fight is { } fight)
                for (var index = 0; index < draws.Count; index++) {
                    var draw = draws[index];
                    if (Valid(draw, level) && draw.Corpse && draw.Graphic == MonsterGraphic.Death
                        && draw.EntityId == fight.EntityId && draw.NativeMonsterType == fight.NativeMonsterType
                        && draw.NativeUniqueType == fight.NativeUniqueType && draw.SnapshotTick >= fight.SnapshotTick)
                        return new(draw, FileName(level, corpse: true));
                }
            for (var index = 0; index < draws.Count; index++) {
                var draw = draws[index];
                if (!Valid(draw, level) || draw.Corpse || draw.EntityId != floor.Target || draw.SnapshotTick < floor.Since
                    || draw.Graphic is not (MonsterGraphic.Stand or MonsterGraphic.Walk or MonsterGraphic.Attack or MonsterGraphic.GotHit or MonsterGraphic.Special)) continue;
                if (floor.Fight is null || floor.Fight.Value.EntityId != draw.EntityId
                    || !Preferred(floor.Fight.Value.Graphic) && Preferred(draw.Graphic))
                    return new(draw, FileName(level, corpse: false));
            }
        }
        return null;
    }

    /** Called only after SavePng succeeds, never when a candidate is merely observed. */
    internal void Saved(NativeFightCaptureRequest request)
    {
        var draw = request.Draw;
        if (!floors.TryGetValue(draw.LevelId, out var floor) || floor.CorpseFile is not null
            || !Valid(draw, draw.LevelId) || request.File != FileName(draw.LevelId, draw.Corpse))
            throw new InvalidOperationException("Invalid native fight capture publication.");
        var frame = new NativeFightFrame(request.File, draw.SnapshotTick, draw.Graphic.ToString(), draw.Frame, draw.Direction);
        if (draw.Corpse) {
            if (floor.Fight is not { } fight || draw.EntityId != fight.EntityId || draw.Graphic != MonsterGraphic.Death
                || draw.NativeMonsterType != fight.NativeMonsterType || draw.NativeUniqueType != fight.NativeUniqueType
                || draw.SnapshotTick < fight.SnapshotTick) throw new InvalidOperationException("The native corpse capture does not match its fight target.");
            floor.CorpseFile = frame;
        } else {
            if (draw.EntityId != floor.Target || draw.SnapshotTick < floor.Since) throw new InvalidOperationException("The native fight capture changed its target.");
            floor.Fight = draw; floor.FightFile = frame;
        }
    }

    internal NativeFightCapture[] Capture()
    {
        for (var level = first; level <= last; level++)
            if (!HasPair(level)) throw new InvalidOperationException($"L{level} lacks its visible native fight/corpse capture pair.");
        return floors.OrderBy(pair => pair.Key).Select(pair => new NativeFightCapture(pair.Key,
            pair.Value.Fight!.Value.EntityId, pair.Value.Fight.Value.NativeMonsterType!.Value,
            pair.Value.FightFile!, pair.Value.CorpseFile!)).ToArray();
    }

    private string FileName(uint level, bool corpse) => $"native-fight-{(level - first) * 2 + (corpse ? 2 : 1):D2}-L{level}.png";
    private static bool Preferred(MonsterGraphic graphic) => graphic is MonsterGraphic.Attack or MonsterGraphic.GotHit;
    private static bool Valid(NativeMonsterDrawObservation draw, uint level) => draw.LevelId == level && draw.NativeArt
        && !draw.GenericFallback && draw.AnchorInsideViewport && draw.NativeMonsterType is not null && !string.IsNullOrEmpty(draw.AtlasPath);
}
