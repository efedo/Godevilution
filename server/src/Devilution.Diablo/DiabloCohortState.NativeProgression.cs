using System.Text.Json.Serialization;
using Devilution.Domain;
namespace Devilution.Diablo;

/** First-entry generation contexts and mutable initial emergence for an explicit native run. */
public sealed record DiabloNativeProgressionCheckpoint(
    string RunFingerprint,
    IReadOnlyList<DiabloNativeFloorEntry> Entries,
    IReadOnlyList<AuthoritativeNativeInitialSpecialStand> InitialSpecialStand)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NativeQuestMode? QuestMode { get; init; }
}

/** Mutable Catacombs owner state for the v12 run; door geometry is reapplied from Doors. */
public sealed record DiabloNativeCatacombsCheckpoint(
    IReadOnlyList<AuthoritativeCatacombsDoorState> Doors,
    IReadOnlyList<AuthoritativeNativeMonsterPhase> MonsterPhases,
    IReadOnlyList<AuthoritativeNativeRangedAction> RangedActions,
    IReadOnlyList<AuthoritativeNativeArrowState> Arrows)
{
    internal void ValidateShape(IReadOnlySet<uint> levels)
    {
        if (Doors is null || MonsterPhases is null || RangedActions is null || Arrows is null
            || Doors.Any(value => value is null || !levels.Contains(value.LevelId))
            || MonsterPhases.Any(value => value is null || !levels.Contains(value.LevelId))
            || RangedActions.Any(value => value is null || !levels.Contains(value.LevelId))
            || Arrows.Any(value => value is null || !levels.Contains(value.LevelId)))
            throw new InvalidDataException("Catacombs owner state must belong to entered Catacombs floors.");
        foreach (var phase in MonsterPhases)
            phase.ValidateShape();
        foreach (var action in RangedActions)
            action.ValidateShape();
    }
}

public sealed partial record DiabloCohortState
{
    private void ValidateNativeWalkPathShape()
    {
        var hasPaths = Participants.Any(participant => participant.Player.NativeWalkPath is not null);
        if (FormatVersion != NativeDepthProgressionFormatVersion) {
            if (hasPaths)
                throw new InvalidDataException("Native destination walks require the depth-progression cohort format.");
            return;
        }

        var ownedLevels = new HashSet<uint> { 0, 1 };
        foreach (var entry in NativeProgression!.Entries)
            ownedLevels.Add(entry.LevelId);
        foreach (var participant in Participants) {
            if (participant.Player.NativeWalkPath is not { } path)
                continue;
            if (path.LevelId != participant.Player.LevelId || !IsOwnedNativeActionLevel(path.LevelId, ownedLevels)
                || path.Directions is null || path.Directions.Count is < 1 or > AuthoritativeNativePlayerPathfinder.MaximumPathLength
                || path.Directions.Any(direction => direction is < 1 or > 8)
                || participant.Player.Life <= 0
                || participant.Player.CombatMode is DiabloPlayerCombatMode.Death
                    or DiabloPlayerCombatMode.NewLevel or DiabloPlayerCombatMode.Quit)
                throw new InvalidDataException("A native destination walk has an invalid owner, queue, or lifecycle.");
        }
    }

    private void ValidateNativeQueuedRangedAttackShape()
    {
        var hasQueuedAttacks = Participants.Any(participant => participant.Player.NativeQueuedRangedAttack is not null);
        if (FormatVersion != NativeDepthProgressionFormatVersion) {
            if (hasQueuedAttacks)
                throw new InvalidDataException("Queued native ranged attacks require the depth-progression cohort format.");
            return;
        }

        var ownedLevels = new HashSet<uint> { 0, 1 };
        foreach (var entry in NativeProgression!.Entries)
            ownedLevels.Add(entry.LevelId);
        foreach (var participant in Participants) {
            var player = participant.Player;
            if (player.NativeQueuedRangedAttack is not { } pending)
                continue;
            var moving = player.CurrentAction?.Kind == DiabloPlayerActionKind.Move
                && (player.CombatMode is DiabloPlayerCombatMode.WalkNorthwards
                    or DiabloPlayerCombatMode.WalkSouthwards or DiabloPlayerCombatMode.WalkSideways);
            var rangedBeforeReady = player.CurrentAction is { Kind: DiabloPlayerActionKind.Attack } rangedAction
                && player.CombatMode == DiabloPlayerCombatMode.RangedAttack
                && rangedAction.ReadyTick > Tick;
            var recovery = player.CurrentAction is null
                && (player.CombatMode is DiabloPlayerCombatMode.Block or DiabloPlayerCombatMode.GotHit)
                && player.CombatModeEndTick > Tick;
            if (pending.LevelId != player.LevelId || !IsOwnedNativeActionLevel(pending.LevelId, ownedLevels)
                || player.Life <= 0 || player.NativeWalkPath is not null
                || !(moving || rangedBeforeReady || recovery)
                || (pending.TargetCell
                    ? pending.TargetEntityId != 0 || pending.TargetX is < 0 or > byte.MaxValue
                        || pending.TargetY is < 0 or > byte.MaxValue
                    : pending.TargetEntityId == 0 || pending.TargetX != 0 || pending.TargetY != 0))
                throw new InvalidDataException("A queued native ranged attack has an invalid owner, target, or lifecycle.");
        }
    }

    private bool HasSetLevelBacking(uint level)
        => NativeSetLevelRule.Rules.Any(rule => rule.LevelId == level)
            && Geometry?.Levels?.Any(backing => backing.LevelId == level) == true;

    private bool IsOwnedNativeActionLevel(uint level, IReadOnlySet<uint> ordinaryLevels)
        => ordinaryLevels.Contains(level) || HasSetLevelBacking(level);

    private void ValidateNativeProgressionShape()
    {
        var nativeDepthProgression = FormatVersion == NativeDepthProgressionFormatVersion;
        if (FormatVersion != NativeProgressionFormatVersion && !nativeDepthProgression) {
            if (NativeProgression is not null)
                throw new InvalidDataException("Native progression cannot be down-converted to an older cohort.");
            return;
        }
        var run = NativeProgression
            ?? throw new InvalidDataException("A native progression cohort requires its explicit run checkpoint.");
        var deepest = DungeonFloorsAllowed ? NativeDungeonFamilies.MaximumPopulationDepth
            : AuthoritativeCathedralDepthGenerator.MaximumSupportedDepth;
        var allowedEntries = nativeDepthProgression ? deepest - 1 : 1;
        if (!AuthoritativeNativeMonsterInitialization.IsFingerprint(run.RunFingerprint)
            || run.Entries is null || run.InitialSpecialStand is null
            || run.Entries.Count > allowedEntries)
            throw new InvalidDataException("Native first-entry contexts require exact supported floor identities and unique history.");
        // Floors are captured in level order; the multiplayer Town warp may enter L5 before L2-L4.
        var entryLevels = run.Entries.Select(entry => entry?.LevelId ?? 0U).ToArray();
        if (!entryLevels.SequenceEqual(entryLevels.Distinct().Order())
            || run.Entries.Any(entry => entry is null || entry.LevelId < 2 || entry.LevelId > deepest || entry.Hero is null
                || (entry.CurrentLifeQ6 is > 0) != AuthoritativeNativeDungeonFamilyContext.IsExtendedLevel(entry.LevelId)
                || entry.CurrentLifeQ6 is <= 0
                || entry.DungeonEntry is not (null or AuthoritativeCatacombsEntry.Previous or AuthoritativeCatacombsEntry.TownWarpDown)
                || entry.DungeonEntry == AuthoritativeCatacombsEntry.Previous && !AuthoritativeNativeDungeonFamilyContext.IsExtendedLevel(entry.LevelId)
                || entry.DungeonEntry == AuthoritativeCatacombsEntry.TownWarpDown && entry.LevelId != NativeDungeonFamilies.At(entry.LevelId)!.FirstDepth
                || !AuthoritativeNativeMonsterInitialization.IsFingerprint(entry.GenerationFingerprint)
                || entry.InitialUniqueItemFlags is null
                || entry.InitialUniqueItemFlags.Any(flag => flag is < 0 or >= 128)
                || !entry.InitialUniqueItemFlags.SequenceEqual(entry.InitialUniqueItemFlags.Distinct().Order())))
            throw new InvalidDataException("Native first-entry contexts require exact supported floor identities and unique history.");
        var owned = new[] { 1U }.Concat(run.Entries.Select(entry => entry.LevelId)).ToArray();
        if (CathedralItems is null || CathedralDoors is null
            || !CathedralItems.Levels.Select(level => level.LevelId).SequenceEqual(owned)
            || !CathedralDoors.DoorLevels.Select(level => level.LevelId)
                .SequenceEqual(owned.Where(level => !AuthoritativeNativeDungeonFamilyContext.IsExtendedLevel(level))))
            throw new InvalidDataException("A native run must retain every visited floor's item and door owners.");
        if (run.InitialSpecialStand.Any(value => value is null)
            || !run.InitialSpecialStand.SequenceEqual(run.InitialSpecialStand
                .OrderBy(value => value.LevelId).ThenBy(value => value.NativeSlot))
            || run.InitialSpecialStand.Select(value => value.EntityId).Distinct().Count() != run.InitialSpecialStand.Count
            || run.InitialSpecialStand.Select(value => (value.LevelId, value.NativeSlot)).Distinct().Count() != run.InitialSpecialStand.Count)
            throw new InvalidDataException("Initial native emergence requires unique, ordered floor/slot and entity identities.");
        foreach (var phase in run.InitialSpecialStand) {
            phase.ValidateShape();
            if (!owned.Contains(phase.LevelId))
                throw new InvalidDataException("Initial native emergence belongs to an unvisited floor.");
            var target = CombatTargets.FirstOrDefault(value => value.Monster.EntityId == phase.EntityId);
            if (target is null) {
                if (!phase.Completed || !Corpses.Any(value => value.EntityId == phase.EntityId && value.LevelId == phase.LevelId))
                    throw new InvalidDataException("Initial native emergence lost its retained actor or death disposition.");
                continue;
            }
            if (target.NativeInitialization is not { } native
                || native.InitialState.Mode != 11
                || native.InitialState.Ai != 2 && !(native.InitialState.Ai == 3 && AuthoritativeNativeDungeonFamilyContext.IsExtendedLevel(phase.LevelId))
                || native.Binding.NativeSlot != phase.NativeSlot || native.Binding.LevelId != phase.LevelId
                || target.Monster.LevelId != phase.LevelId || native.SpecialAttackEffectFrame != 0
                || !phase.Completed && (target.Monster.Moving || target.Monster.HitPointsQ6 <= 0
                    || target.Monster.NativeMeleeCursor is not null
                    || target.Monster.PositionX != native.InitialState.Tile.X
                    || target.Monster.PositionY != native.InitialState.Tile.Y
                    || target.Monster.FuturePositionX != target.Monster.PositionX
                    || target.Monster.FuturePositionY != target.Monster.PositionY))
                throw new InvalidDataException("Initial native emergence conflicts with immutable provenance or its live phase.");
        }
        if (CombatTargets.Any(target => target.NativeInitialization?.InitialState.Mode == 11
            && !(HasSetLevelBacking(target.Monster.LevelId) && NativeSetLevelPresentation.Matches(target.Monster.LevelId, 1))
            && !run.InitialSpecialStand.Any(phase => phase.EntityId == target.Monster.EntityId)))
            throw new InvalidDataException("A native run omitted an initial SpecialStand actor's live phase.");
    }
}
