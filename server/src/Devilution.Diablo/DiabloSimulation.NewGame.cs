namespace Devilution.Diablo;

public sealed partial class DiabloSimulation
{
    /** Native PackPlayer/UnPackPlayer plus StartGame's fresh levels, quests, and portals. */
    public void RestoreNewGameHero(AuthoritativePlayerState destination, StorePlayerSnapshot saved)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(saved);
        if (saved.CharacterClassId != destination.CharacterClassId || saved.CharacterName != destination.CharacterName)
            throw new InvalidDataException("The saved hero does not match the selected class and name.");
        var source = ResolveSnapshotItemFootprints(saved with {
            EntityId = destination.EntityId,
            PositionX = destination.PositionX,
            PositionY = destination.PositionY,
            LevelId = destination.LevelId,
            VisitedLevelIds = [destination.LevelId],
            FullyExploredLevelIds = null,
            MonsterKillCounts = null,
            Life = saved.NativeLifeBase.HasValue ? Math.Max(64, saved.Life) : Math.Max(1, saved.Life),
            NativeLifeBase = saved.NativeLifeBase is { } lifeBase ? Math.Max(64, lifeBase) : null,
            CombatMode = DiabloPlayerCombatMode.Stand,
            CombatModeEndTick = 0,
            FacingDirection = destination.FacingDirection,
            ActiveStoreId = null,
            ActiveStoreOpeningSequence = 0,
            StoreLookPaid = false,
            StashOpen = false,
            // PackPlayer has no cursor item, so older hosts lost it when the hero changed games.
            HeldItem = worldCommands.SoundRandomReplayVersion is < NativeAutoGetItemReplayVersion ? null : saved.HeldItem,
            CurrentAction = null,
            NativeWalkPath = null,
            NativeQueuedRangedAttack = null,
            ManaShieldActive = false,
            StatusEffects = [],
        });
        ValidateSavedPlayer(source, destination, snapshotTick: 0);
        RestorePlayer(source, destination);
    }
}
