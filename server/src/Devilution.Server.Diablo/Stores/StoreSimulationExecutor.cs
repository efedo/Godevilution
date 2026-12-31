using Devilution.Engine;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;

namespace Devilution.Server.Stores;

/**
 * Protocol adapter and authoritative simulation composition for the current
 * gameplay vertical slice.
 *
 * Gameplay commands are translated into module-owned Diablo intents. The host
 * supplies stable session order and tick numbers for autonomous transitions.
 * The outer command server provides command-level deduplication, so each intent
 * is applied once even when a client command is retried.
 */
public sealed class StoreSimulationExecutor
    : IAuthoritativeGameHostAdapter, IAuthoritativeDeferredGameCohortAdapter, IAuthoritativeFloorEntryWarmup,
        IAuthoritativeMenuHeroProvider
{
    /** Reserved service-only store used by Adria's mana refill action. */
    public const uint AdriaStoreId = DiabloStoreCommandProcessor.AdriaStoreId;
    private const int NativeMaximumInventoryCount = AuthoritativeProtocolLimits.NativeMaximumInventoryCount;
    private const int NativeMaximumBeltCount = AuthoritativeProtocolLimits.NativeMaximumBeltCount;
    private const int NativeMaximumEquipmentCount = AuthoritativeProtocolLimits.NativeMaximumEquipmentCount;
    private const int NativeStashPageCount = AuthoritativeProtocolLimits.NativeStashPageCount;
    private const int NativeStashCellCount = AuthoritativeProtocolLimits.NativeStashCellCount;
    private const string CohortModuleIdentity = "devilution.diablo";
    private readonly ReaderWriterLockSlim activeStateBarrier = new();
    private ActiveState activeState = null!;
    private long activeStateGeneration;

    public AuthoritativeProtocolFeatures SupportedProtocolFeatures { get; }

    private sealed class ActiveState
    {
        public ActiveState(
            DiabloSimulation simulation,
            AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime,
            AuthoritativeSaveCodec saveCodec,
            Func<string, uint?, DiabloPlayerTemplate> playerTemplateFactory,
            Func<DiabloCohortState, DiabloCohortCandidate>? cohortCandidateFactory,
            bool isRestoredCohort)
        {
            Simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            Runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            SaveCodec = saveCodec ?? throw new ArgumentNullException(nameof(saveCodec));
            PlayerTemplateFactory = playerTemplateFactory
                ?? throw new ArgumentNullException(nameof(playerTemplateFactory));
            CohortCandidateFactory = cohortCandidateFactory;
            IsRestoredCohort = isRestoredCohort;
            Simulation.WorldState.EnableNativeAudio();
        }

        public Google.Protobuf.ByteString AudioStreamId { get; } =
            Google.Protobuf.ByteString.CopyFrom(Guid.NewGuid().ToByteArray());

        public DiabloSimulation Simulation { get; }

        public AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> Runtime { get; }

        public AuthoritativeSaveCodec SaveCodec { get; }

        public Func<string, uint?, DiabloPlayerTemplate> PlayerTemplateFactory { get; }

        public Func<DiabloCohortState, DiabloCohortCandidate>? CohortCandidateFactory { get; }

        public bool IsRestoredCohort { get; }
    }

    private sealed class PreparedCohortRestore : IAuthoritativePreparedCohortRestore
    {
        private readonly StoreSimulationExecutor owner;
        private readonly object synchronization = new();
        private readonly ActiveState expectedActiveState;
        private readonly long expectedGeneration;
        private readonly ActiveState candidateActiveState;
        private bool completed;
        private bool committed;

        public PreparedCohortRestore(
            StoreSimulationExecutor owner,
            ActiveState expectedActiveState,
            long expectedGeneration,
            ActiveState candidateActiveState,
            AuthoritativeModuleCohortState cohortState)
        {
            this.owner = owner;
            this.expectedActiveState = expectedActiveState;
            this.expectedGeneration = expectedGeneration;
            this.candidateActiveState = candidateActiveState;
            CohortState = cohortState;
        }

        public AuthoritativeModuleCohortState CohortState { get; }

        public void Dispose()
        {
            lock (synchronization) {
                if (!committed)
                    completed = true;
            }
        }

        public void Commit()
        {
            lock (synchronization) {
                if (completed)
                    throw new InvalidOperationException(
                        "The prepared Diablo cohort has already been consumed or disposed.");
                owner.InstallPreparedCohort(this);
                committed = true;
                completed = true;
            }
        }

        public void ValidateOwner(StoreSimulationExecutor candidateOwner)
        {
            if (!ReferenceEquals(candidateOwner, owner))
                throw new InvalidOperationException(
                    "The prepared Diablo cohort belongs to another executor.");
        }

        public ActiveState ExpectedActiveState => expectedActiveState;

        public long ExpectedGeneration => expectedGeneration;

        public ActiveState CandidateActiveState => candidateActiveState;
    }

    /** Creates the protocol adapter over module-activated content and state. */
    public StoreSimulationExecutor(
        DiabloContentActivation content,
        DiabloPlayerTemplate playerTemplate,
        AuthoritativeSaveCodec? saveCodec = null)
        : this(content, CreateFixedPlayerTemplateFactory(playerTemplate), saveCodec)
    {
    }

    /** Creates an adapter that can select a validated template per session. */
    public StoreSimulationExecutor(
        DiabloContentActivation content,
        Func<string, uint?, DiabloPlayerTemplate> playerTemplateFactory,
        AuthoritativeSaveCodec? saveCodec = null)
        : this(content, playerTemplateFactory, saveCodec, AuthoritativeProtocolFeatures.None)
    {
    }

    internal StoreSimulationExecutor(
        DiabloContentActivation content,
        Func<string, uint?, DiabloPlayerTemplate> playerTemplateFactory,
        AuthoritativeSaveCodec? saveCodec,
        AuthoritativeProtocolFeatures supportedProtocolFeatures)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(playerTemplateFactory);
        if ((supportedProtocolFeatures
                & ~(AuthoritativeProtocolFeatures.TargetCellPathing
                    | AuthoritativeProtocolFeatures.QueuedRangedAttacks
                    | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots
                    | AuthoritativeProtocolFeatures.Running
                    | AuthoritativeProtocolFeatures.CursorPickup
                    | AuthoritativeProtocolFeatures.MonsterKillCounts)) != 0)
            throw new ArgumentOutOfRangeException(nameof(supportedProtocolFeatures));
        SupportedProtocolFeatures = supportedProtocolFeatures;
        var simulation = content.Simulation;
        var defaultTemplate = playerTemplateFactory("default", null)
            ?? throw new InvalidOperationException(
                "The player-template factory returned no default template.");
        var runtime = simulation.CreateRuntime(defaultTemplate);
        var selectedSaveCodec = saveCodec ?? new AuthoritativeSaveCodec(simulation.Items);
        activeState = new ActiveState(
            simulation,
            runtime,
            selectedSaveCodec,
            playerTemplateFactory,
            content.CohortCandidateFactory,
            isRestoredCohort: false);
    }

    /** Compatibility constructor retained for focused host-adapter tests. */
    public StoreSimulationExecutor(
        StoreCatalog catalog,
        uint startingGold,
        uint startingExperience = 0,
        int startingLife = 0,
        int startingMana = 0,
        PlayerAttributesState? startingAttributes = null,
        IReadOnlyList<EquippedStoreItem>? startingEquipment = null,
        IReadOnlyList<int>? startingInventoryGrid = null,
        IStoreGameplayRules? gameplayRules = null,
        IReadOnlyList<BeltStoreItem>? startingBelt = null,
        int? startingManaMaximum = null,
        int startingPositionX = 0,
        int startingPositionY = 0,
        int? startingLifeMaximum = null,
        uint startingCharacterLevel = 1,
        IReadOnlyList<AuthoritativeCombatTarget>? startingCombatTargets = null,
        int worldWidth = 40,
        int worldHeight = 40,
        uint startingLevelId = 0,
        IReadOnlyList<int>? startingBlockedCells = null,
        IReadOnlyList<AuthoritativePortal>? startingPortals = null,
        AuthoritativeWorld? startingWorld = null,
        AuthoritativeSpellCatalog? startingSpells = null,
        AuthoritativeCombatRules? startingCombatRules = null,
        IReadOnlyList<AuthoritativeWorldItem>? startingWorldItems = null,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null,
        IReadOnlyList<AuthoritativeCorpse>? startingCorpses = null,
        IReadOnlyList<AuthoritativeWorldObject>? startingObjects = null,
        IReadOnlyList<AuthoritativeQuestState>? startingQuests = null,
        int startingArmorClass = 0,
        IDiabloStoreRules? diabloRules = null,
        IDiabloSimulationFactory? simulationFactory = null,
        AuthoritativeSaveCodec? saveCodec = null,
        uint startingCharacterClassId = 0,
        IReadOnlyList<OwnedStoreItem>? startingInventory = null,
        uint startingAbilitySpellId = 0,
        IReadOnlyList<MemorizedSpellState>? startingMemorizedSpells = null,
        uint startingRandomSeed = 0,
        AuthoritativePlayerClassCatalog? startingPlayerClasses = null,
        AuthoritativePlayerAnimationCatalog? startingPlayerAnimations = null,
        IReadOnlyList<int>? startingMissileBlockedCells = null,
        bool useNativePlayerActionTiming = false,
        OwnedStoreItem? startingHeldItem = null,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloPlayerDirection startingFacingDirection = DiabloPlayerDirection.South,
        string startingCharacterName = "",
        AuthoritativeItemCatalog? startingItems = null,
        bool startingManaShieldActive = false,
        uint identifyAbilitySpellId = 0,
        uint repairAbilitySpellId = 0,
        uint rechargeAbilitySpellId = 0,
        uint trapDisarmAbilitySpellId = 0,
        uint startingReflectCharges = 0,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal,
        AuthoritativeMonsterMissileCatalog? startingMonsterMissiles = null,
        AuthoritativeMonsterTypeCatalog? startingMonsterTypes = null,
        AuthoritativePlayerClassDefinition? startingPlayerClass = null,
        AuthoritativeItemQuestEffectCatalog? startingItemQuestEffects = null,
        uint startingStatPoints = 0,
        IReadOnlyList<StashStoreItem>? startingStash = null,
        uint startingStashGold = 0,
        AuthoritativeMonsterSpawnPlanner? startingMonsterSpawnPlanner = null,
        DiabloPlayerAbilityKind startingAbilityKind = DiabloPlayerAbilityKind.None)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var storeRules = diabloRules ?? (gameplayRules switch {
            null => DiabloModule.Instance.Rules,
            DiabloGameplayModule module => module.Rules,
            _ => new StoreGameplayRulesBridge(gameplayRules),
        });
        var selectedSimulationFactory = simulationFactory ?? DiabloSimulationFactory.Instance;
        var simulationOptions = new DiabloSimulationOptions(catalog, storeRules) {
                World = startingWorld,
                FallbackWidth = worldWidth,
                FallbackHeight = worldHeight,
                FallbackBlockedCells = startingBlockedCells,
                FallbackMissileBlockedCells = startingMissileBlockedCells,
                CombatTargets = startingCombatTargets,
                Portals = startingPortals,
                WorldItems = startingWorldItems,
                Projectiles = startingProjectiles,
                Corpses = startingCorpses,
                Objects = startingObjects,
                Quests = startingQuests,
                ItemQuestEffects = startingItemQuestEffects,
                Spells = startingSpells,
                CombatRules = startingCombatRules,
                Items = startingItems,
                IdentifyAbilitySpellId = identifyAbilitySpellId,
                RepairAbilitySpellId = repairAbilitySpellId,
                RechargeAbilitySpellId = rechargeAbilitySpellId,
                TrapDisarmAbilitySpellId = trapDisarmAbilitySpellId,
                PlayerClasses = startingPlayerClasses,
                PlayerAnimations = startingPlayerAnimations,
                UseNativePlayerActionTiming = useNativePlayerActionTiming,
                RandomSeed = startingRandomSeed,
                GameMode = gameMode,
                Difficulty = difficulty,
                MonsterMissiles = startingMonsterMissiles,
                MonsterTypes = startingMonsterTypes,
                MonsterSpawnPlanner = startingMonsterSpawnPlanner,
            };
        var simulation = selectedSimulationFactory.Create(simulationOptions);
        var compatibilityTemplate = new DiabloPlayerTemplate(
            startingGold,
            startingExperience,
            startingLife,
            startingMana,
            startingManaMaximum ?? startingMana,
            startingAttributes,
            startingEquipment,
            startingInventoryGrid,
            startingBelt,
            startingPositionX,
            startingPositionY,
            startingLifeMaximum ?? startingLife,
            startingCharacterLevel,
            startingLevelId,
            startingArmorClass,
            startingCharacterClassId,
            startingInventory,
            startingAbilitySpellId,
            startingMemorizedSpells,
            abilityKind: startingAbilityKind,
            heldItem: startingHeldItem,
            facingDirection: startingFacingDirection,
            characterName: startingCharacterName,
            manaShieldActive: startingManaShieldActive,
            reflectCharges: startingReflectCharges,
            items: startingItems,
            playerClass: startingPlayerClass,
            statPoints: startingStatPoints,
            stash: startingStash,
            stashGold: startingStashGold);
        var playerTemplateFactory = new Func<string, uint?, DiabloPlayerTemplate>(
            (_, _) => compatibilityTemplate);
        var runtime = simulation.CreateRuntime(compatibilityTemplate);
        var selectedSaveCodec = saveCodec ?? new AuthoritativeSaveCodec(simulation.Items);
        var cohortCandidateFactory = selectedSimulationFactory
            is IDiabloCohortSimulationFactory cohortFactory
            ? new Func<DiabloCohortState, DiabloCohortCandidate>(
                state => cohortFactory.CreateCohortCandidate(simulationOptions, state))
            : null;
        activeState = new ActiveState(
            simulation,
            runtime,
            selectedSaveCodec,
            playerTemplateFactory,
            cohortCandidateFactory,
            isRestoredCohort: false);
    }

    public bool SupportsCohortPersistence
        => WithActiveState(state => state.CohortCandidateFactory is not null);

    public string CohortModuleId => CohortModuleIdentity;

    public int CohortFormatVersion => DiabloCohortState.CurrentFormatVersion;

    public bool IsEntityIdOccupied(uint entityId)
    {
        if (entityId == 0)
            return false;
        return WithActiveState(state => state.Simulation.WorldState.IsEntityIdOccupied(entityId)
            || state.Runtime.CaptureCohort(
                (_, participants) => participants.Any(
                    participant => participant.State.EntityId == entityId)));
    }

    public AuthoritativeModuleCohortState CaptureCohortState() => CaptureCohortStateCore(null);

    public AuthoritativeModuleCohortState CaptureCohortStateForReplay(string recordedModuleState)
        => CaptureCohortStateCore(recordedModuleState);

    private AuthoritativeModuleCohortState CaptureCohortStateCore(string? recordedModuleState)
        => WithActiveState(state => {
            RequireCohortCapability(state);
            return CreateModuleCohortState(
                state.Simulation.CaptureCohortState(state.Runtime), recordedModuleState);
        });

    /** Only the graph is captured here; the encoder owns no live simulation references. */
    public Func<AuthoritativeModuleCohortState> CaptureCohortForDeferredEncoding()
    {
        return WithActiveState(state => {
            RequireCohortCapability(state);
            var captured = state.Simulation.CaptureCohortForDeferredEncoding(state.Runtime, out var validate);
            return (Func<AuthoritativeModuleCohortState>)(() => {
                validate();
                return CreateModuleCohortState(captured);
            });
        });
    }

    internal void UseRulesForReplay(uint version)
    {
        _ = WithActiveState(state => {
            state.Simulation.UseSoundRandomForReplay(version);
            return true;
        });
    }

    public IAuthoritativePreparedCohortRestore PrepareCohortRestore(AuthoritativeModuleCohortState state)
        => PrepareCohortRestoreCore(state, replayVersion: null);

    public IAuthoritativePreparedCohortRestore PrepareCohortRestoreForReplay(
        AuthoritativeModuleCohortState state, uint replayVersion)
        => PrepareCohortRestoreCore(state, replayVersion);

    private IAuthoritativePreparedCohortRestore PrepareCohortRestoreCore(
        AuthoritativeModuleCohortState state, uint? replayVersion)
    {
        ArgumentNullException.ThrowIfNull(state);
        return WithActiveState(active => {
            RequireCohortCapability(active);
            ValidateModuleCohortState(state);
            var decoded = new DiabloCohortCodec().Deserialize(state.SerializedState);
            var candidate = active.CohortCandidateFactory!(decoded)
                ?? throw new InvalidDataException(
                    "The Diablo cohort candidate factory returned no candidate.");
            if (replayVersion is { } version)
                candidate.Simulation.UseSoundRandomForReplay(version);
            var candidateRuntime = candidate.CreateRuntime(forReplay: replayVersion.HasValue);
            var actualState = candidate.Simulation.CaptureCohortState(candidateRuntime);
            var actualCohort = CreateModuleCohortState(actualState);
            ValidatePreparedCohortState(state, actualCohort);
            var candidateActiveState = new ActiveState(
                candidate.Simulation,
                candidateRuntime,
                active.SaveCodec,
                active.PlayerTemplateFactory,
                active.CohortCandidateFactory,
                isRestoredCohort: true);
            return (IAuthoritativePreparedCohortRestore)new PreparedCohortRestore(
                this,
                active,
                activeStateGeneration,
                candidateActiveState,
                actualCohort);
        });
    }

    public void CommitCohortRestore(IAuthoritativePreparedCohortRestore prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared is not PreparedCohortRestore owned)
            throw new InvalidOperationException(
                "The prepared Diablo cohort belongs to another adapter implementation.");
        owned.ValidateOwner(this);
        owned.Commit();
    }

    private void InstallPreparedCohort(PreparedCohortRestore prepared)
    {
        activeStateBarrier.EnterWriteLock();
        try {
            if (!ReferenceEquals(activeState, prepared.ExpectedActiveState)
                || activeStateGeneration != prepared.ExpectedGeneration)
                throw new InvalidOperationException(
                    "The Diablo cohort target changed after preparation.");
            if (activeState.IsRestoredCohort)
                throw new InvalidOperationException(
                    "A restored Diablo cohort can only be installed once.");
            var isFresh = activeState.Runtime.CaptureCohort(
                (tick, participants) => tick == 0 && participants.Count == 0);
            if (!isFresh)
                throw new InvalidOperationException(
                    "A Diablo cohort can only be committed into a fresh executor.");
            activeState = prepared.CandidateActiveState;
            activeStateGeneration++;
        } finally {
            activeStateBarrier.ExitWriteLock();
        }
    }

    private static AuthoritativeModuleCohortState CreateModuleCohortState(
        DiabloCohortState state, string? recordedModuleState = null)
    {
        var participants = Array.AsReadOnly(state.Participants
            .Select(participant => new AuthoritativeModuleCohortParticipant(
                participant.SessionId,
                participant.EntityId))
            .ToArray());
        var codec = new DiabloCohortCodec();
        var serializedState = recordedModuleState is null ? codec.Serialize(state)
            : codec.SerializeForReplay(state, recordedModuleState);
        return new AuthoritativeModuleCohortState(
            CohortModuleIdentity,
            DiabloCohortState.CurrentFormatVersion,
            state.Tick,
            participants,
            serializedState);
    }

    private static void ValidateModuleCohortState(
        AuthoritativeModuleCohortState state)
    {
        if (!string.Equals(state.ModuleId, CohortModuleIdentity, StringComparison.Ordinal))
            throw new InvalidDataException(
                $"The cohort belongs to module '{state.ModuleId}', not '{CohortModuleIdentity}'.");
        if (state.FormatVersion != DiabloCohortState.CurrentFormatVersion)
            throw new InvalidDataException(
                $"Unsupported Diablo cohort format version {state.FormatVersion}.");
        if (string.IsNullOrWhiteSpace(state.SerializedState))
            throw new InvalidDataException("The Diablo cohort payload is empty.");
    }

    private static void ValidatePreparedCohortState(
        AuthoritativeModuleCohortState supplied,
        AuthoritativeModuleCohortState actual)
    {
        if (supplied.Tick != actual.Tick)
            throw new InvalidDataException(
                "The Diablo cohort tick does not match the candidate recapture.");
        if (supplied.Participants is null
            || supplied.Participants.Count != actual.Participants.Count
            || supplied.Participants.Zip(actual.Participants)
                .Any(pair => !string.Equals(
                        pair.First.SessionId,
                        pair.Second.SessionId,
                        StringComparison.Ordinal)
                    || pair.First.EntityId != pair.Second.EntityId))
            throw new InvalidDataException(
                "The Diablo cohort participant bindings do not match the candidate recapture.");
    }

    private static void RequireCohortCapability(ActiveState state)
    {
        if (state.CohortCandidateFactory is null)
            throw new NotSupportedException(
                "The active Diablo configuration does not support complete cohort persistence.");
    }

    private T WithActiveState<T>(Func<ActiveState, T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        activeStateBarrier.EnterReadLock();
        try {
            return operation(activeState);
        } finally {
            activeStateBarrier.ExitReadLock();
        }
    }

    // Command helper methods execute only while their public operation holds
    // the read lease, so these aliases remain one immutable active holder.
    private DiabloSimulation simulation => activeState.Simulation;

    private AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime
        => activeState.Runtime;

    public void InitializeParticipant(
        string sessionId,
        AuthoritativeParticipantSelection selection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(selection);
        _ = WithActiveState(state => {
            var archived = selection.MenuHero;
            if (archived is not null && (archived.SessionId != sessionId || archived.ModuleId != CohortModuleId))
                throw new InvalidDataException("The saved hero belongs to a different session or game module.");
            var packedPlayer = archived is { PackedPlayer: true }
                ? DiabloCohortCodec.UnpackMenuHero(archived.SerializedModuleState) : null;
            var template = state.PlayerTemplateFactory(sessionId, packedPlayer?.CharacterClassId ?? selection.ArchetypeId)
                ?? throw new InvalidOperationException(
                    "The player-template factory returned no selected template.");
            var multiplayer = state.Simulation.GameMode == DiabloGameMode.Multiplayer;
            var characterName = packedPlayer?.CharacterName ?? selection.CharacterName;
            if (!string.IsNullOrEmpty(characterName)) {
                if (multiplayer)
                    DiabloPlayerName.RequireValid(characterName, nameof(selection.CharacterName));
                template = template.WithCharacterName(characterName);
            }
            var player = template.CreatePlayer();
            if (selection.EntityId is uint entityId) {
                if (entityId == 0)
                    throw new InvalidDataException(
                        "A participant entity binding must be nonzero.");
                player.EntityId = entityId;
            }
            if (archived is not null) {
                var savedPlayer = packedPlayer ?? new DiabloCohortCodec().Deserialize(archived.SerializedModuleState).Participants
                    .SingleOrDefault(candidate => candidate.SessionId == sessionId)?.Player
                    ?? throw new InvalidDataException("The saved world does not contain the selected hero.");
                state.Simulation.RestoreNewGameHero(player, savedPlayer);
                if (packedPlayer is not null) {
                    // A packed hero starts at the host's status clock. Replay does not publish a first snapshot.
                    player.LastAppliedTick = state.Runtime.LastAdvancedTick;
                }
            }
            if (multiplayer && selection.EnforceMultiplayerDifficulty) {
                var difficulty = DiabloProtocolMapper.ToProtocolDifficulty(state.Simulation.Difficulty);
                var requiredLevel = NativeMultiplayerDifficulty.MinimumLevel(difficulty);
                if (player.CharacterLevel < requiredLevel)
                    throw new InvalidDataException($"Your character must reach level {requiredLevel} to enter a multiplayer game of {difficulty} difficulty.");
            }
            AddParticipant(state, sessionId, player, selection.EntityId.HasValue);
            return 0;
        });
    }

    public void LoadParticipantLevel(string sessionId)
    {
        _ = WithActiveState(state => {
            state.Runtime.Write(sessionId, player => state.Simulation.LoadParticipantLevel(player));
            return 0;
        });
    }

    /** Registers an explicitly constructed module template for deterministic replay setup. */
    public void InitializeParticipant(
        string sessionId,
        DiabloPlayerTemplate template)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(template);
        _ = WithActiveState(state => {
            AddParticipant(state, sessionId, template.CreatePlayer());
            return 0;
        });
    }

    private static void AddParticipant(
        ActiveState state,
        string sessionId,
        AuthoritativePlayerState player,
        bool explicitBinding = false)
    {
        if ((explicitBinding || state.IsRestoredCohort) && player.EntityId != 0
            && (state.Simulation.WorldState.IsEntityIdOccupied(player.EntityId)
                || state.Runtime.CaptureCohort(
                    (_, participants) => participants.Any(
                        participant => participant.State.EntityId == player.EntityId))))
            throw new InvalidDataException(
                $"Entity ID {player.EntityId} is already occupied by the active simulation.");
        if (state.IsRestoredCohort) {
            state.Simulation.AdmitCohortParticipant(state.Runtime, sessionId, player);
            return;
        }
        state.Runtime.AddParticipant(sessionId, player);
    }

    private static Func<string, uint?, DiabloPlayerTemplate> CreateFixedPlayerTemplateFactory(
        DiabloPlayerTemplate playerTemplate)
    {
        ArgumentNullException.ThrowIfNull(playerTemplate);
        return (_, _) => playerTemplate;
    }

    public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(sessionId))
            return CommandExecutionResult.Rejected(CommandRejectReason.Malformed);
        if (command.IntentCase == Command.IntentOneofCase.MoveRequested
            && command.MoveRequested.FollowPath) {
            if (!command.MoveRequested.TargetCell)
                return CommandExecutionResult.Rejected(CommandRejectReason.Malformed);
            if ((SupportedProtocolFeatures & AuthoritativeProtocolFeatures.TargetCellPathing) == 0)
                return CommandExecutionResult.Rejected(CommandRejectReason.NotAllowed);
        }
        // Running is an addition the host may refuse (multiplayer host setting).
        if (command.IntentCase == Command.IntentOneofCase.MoveRequested && command.MoveRequested.Run
            && (SupportedProtocolFeatures & AuthoritativeProtocolFeatures.Running) == 0)
            return CommandExecutionResult.Rejected(CommandRejectReason.NotAllowed);
        if (command.IntentCase == Command.IntentOneofCase.AttackRequested
            && command.AttackRequested.QueueDuringMove
            && (SupportedProtocolFeatures & AuthoritativeProtocolFeatures.QueuedRangedAttacks) == 0)
            return CommandExecutionResult.Rejected(CommandRejectReason.NotAllowed);

        if ((command.PickupWorldItemRequested?.ToCursor == true
                || command.MoveItemRequested?.Item?.Location == PlayerItemLocation.Held
                || command.AutoEquipItemRequested?.Item?.Location == PlayerItemLocation.Held)
            && (SupportedProtocolFeatures & AuthoritativeProtocolFeatures.CursorPickup) == 0)
            return CommandExecutionResult.Rejected(CommandRejectReason.NotAllowed);

        return WithActiveState(_ => runtime.Execute(
            sessionId,
            appliedTick,
            (player, participants) => command.IntentCase switch {
                Command.IntentOneofCase.OpenStoreRequested => ExecuteStoreOpening(player, command, appliedTick),
                Command.IntentOneofCase.CloseStoreRequested => ExecuteStoreIntent(
                    player,
                    new DiabloCloseStoreIntent(),
                    appliedTick),
                Command.IntentOneofCase.OpenStashRequested => ExecuteStoreIntent(
                    player,
                    new DiabloOpenStashIntent(),
                    appliedTick),
                Command.IntentOneofCase.CloseStashRequested => ExecuteStoreIntent(
                    player,
                    new DiabloCloseStashIntent(),
                    appliedTick),
                Command.IntentOneofCase.DepositStashGoldRequested => ExecuteStoreIntent(
                    player,
                    new DiabloDepositStashGoldIntent(
                        command.DepositStashGoldRequested.Amount),
                    appliedTick),
                Command.IntentOneofCase.WithdrawStashGoldRequested => ExecuteStoreIntent(
                    player,
                    new DiabloWithdrawStashGoldIntent(
                        command.WithdrawStashGoldRequested.Amount),
                    appliedTick),
                Command.IntentOneofCase.SplitGoldRequested => ExecuteSplitGoldIntent(
                    player,
                    command.SplitGoldRequested,
                    appliedTick),
                Command.IntentOneofCase.SortInventoryRequested => ExecuteStoreIntent(
                    player,
                    new DiabloSortInventoryIntent(),
                    appliedTick),
                Command.IntentOneofCase.PurchaseRequested => ExecuteStorePurchase(player, command, appliedTick),
                Command.IntentOneofCase.ViewStoreItemRequested => ExecuteStoreIntent(
                    player,
                    new DiabloViewStoreItemIntent(command.ViewStoreItemRequested.StoreId),
                    appliedTick),
                Command.IntentOneofCase.SellItemRequested => ExecuteItemServiceIntent(
                    player,
                    command.SellItemRequested.Item,
                    command.SellItemRequested.InventoryIndex,
                    static (item, index) => new DiabloSellItemIntent(item, index),
                    appliedTick),
                Command.IntentOneofCase.RepairItemRequested => ExecuteRepairItemIntent(
                    player,
                    command.RepairItemRequested,
                    appliedTick),
                Command.IntentOneofCase.RechargeItemRequested => ExecuteRechargeItemIntent(
                    player,
                    command.RechargeItemRequested,
                    appliedTick),
                Command.IntentOneofCase.IdentifyItemRequested => ExecuteIdentifyItemIntent(
                    player,
                    command.IdentifyItemRequested,
                    appliedTick),
                Command.IntentOneofCase.ReadBookRequested => ExecuteReadBookIntent(
                    player,
                    command.ReadBookRequested,
                    appliedTick),
                Command.IntentOneofCase.UseConsumableRequested => ExecuteUseConsumableIntent(
                    player,
                    command.UseConsumableRequested,
                    appliedTick),
                Command.IntentOneofCase.MoveInventoryItemRequested => ExecuteMoveInventoryItemIntent(
                    player,
                    command.MoveInventoryItemRequested,
                    appliedTick),
                Command.IntentOneofCase.MoveItemRequested => ExecuteMoveItemIntent(
                    player,
                    command.MoveItemRequested,
                    appliedTick),
                Command.IntentOneofCase.AutoEquipItemRequested => ExecuteAutoEquipItemIntent(
                    player,
                    command.AutoEquipItemRequested,
                    appliedTick),
                Command.IntentOneofCase.RefillManaRequested => ExecuteStoreIntent(
                    player,
                    new DiabloRefillManaIntent(),
                    appliedTick),
                Command.IntentOneofCase.MoveRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    command.MoveRequested.TargetCell
                        ? new DiabloMoveToIntent(
                            command.MoveRequested.TargetX,
                            command.MoveRequested.TargetY,
                            command.MoveRequested.FollowPath,
                            command.MoveRequested.Run)
                        : new DiabloMoveIntent(
                            command.MoveRequested.DirectionX,
                            command.MoveRequested.DirectionY,
                            command.MoveRequested.Run),
                    appliedTick),
                Command.IntentOneofCase.CastRequested => ExecuteCastIntent(
                    player,
                    participants,
                    command.CastRequested,
                    appliedTick),
                Command.IntentOneofCase.AttackRequested => ExecuteCombatIntent(
                    player,
                    participants,
                    command.AttackRequested.TargetCell
                        ? new DiabloAttackAtIntent(
                            command.AttackRequested.TargetX,
                            command.AttackRequested.TargetY) {
                            QueueDuringMove = command.AttackRequested.QueueDuringMove,
                        }
                        : new DiabloAttackIntent(command.AttackRequested.TargetEntityId) {
                            QueueDuringMove = command.AttackRequested.QueueDuringMove,
                        },
                    appliedTick),
                Command.IntentOneofCase.UsePortalRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloUsePortalIntent(command.UsePortalRequested.PortalId),
                    appliedTick),
                Command.IntentOneofCase.PickupWorldItemRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloPickupWorldItemIntent(
                        command.PickupWorldItemRequested.ItemEntityId,
                        command.PickupWorldItemRequested.ToCursor),
                    appliedTick),
                Command.IntentOneofCase.DropHeldItemRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloDropHeldItemIntent(
                        command.DropHeldItemRequested.TargetX,
                        command.DropHeldItemRequested.TargetY),
                    appliedTick),
                Command.IntentOneofCase.DropItemRequested => ExecuteDropItemIntent(
                    player,
                    participants,
                    command.DropItemRequested,
                    appliedTick),
                Command.IntentOneofCase.OperateObjectRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloOperateObjectIntent(
                        command.OperateObjectRequested.ObjectEntityId),
                    appliedTick),
                Command.IntentOneofCase.DisarmTrapRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloDisarmTrapIntent(
                        command.DisarmTrapRequested.ObjectEntityId),
                    appliedTick),
                Command.IntentOneofCase.AdvanceQuestRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloAdvanceQuestIntent(command.AdvanceQuestRequested.QuestId),
                    appliedTick),
                Command.IntentOneofCase.TalkToQuestRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloTalkToQuestIntent(
                        command.TalkToQuestRequested.QuestId,
                        command.TalkToQuestRequested.TargetEntityId),
                    appliedTick),
                Command.IntentOneofCase.TurnInQuestRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloTurnInQuestIntent(
                        command.TurnInQuestRequested.QuestId,
                        command.TurnInQuestRequested.TownerId),
                    appliedTick),
                Command.IntentOneofCase.TalkToTownerRequested => ExecuteTownerInteraction(player, participants, command, appliedTick),
                Command.IntentOneofCase.SetFriendlyModeRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloSetFriendlyModeIntent(
                        command.SetFriendlyModeRequested.FriendlyMode),
                    appliedTick),
                Command.IntentOneofCase.AllocateAttributeRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    CreateAllocateAttributeIntent(command.AllocateAttributeRequested),
                    appliedTick),
                Command.IntentOneofCase.RestartTownRequested => ExecuteWorldIntent(
                    player,
                    participants,
                    new DiabloRestartTownIntent(),
                    appliedTick),
                _ => new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                    CommandExecutionResult.Rejected(CommandRejectReason.Malformed)),
            }));
    }

    private static DiabloAllocateAttributeIntent CreateAllocateAttributeIntent(
        AllocateAttributeRequested request)
    {
        var attribute = request.Attribute switch {
            PlayerAttribute.Strength => DiabloPlayerAttribute.Strength,
            PlayerAttribute.Magic => DiabloPlayerAttribute.Magic,
            PlayerAttribute.Dexterity => DiabloPlayerAttribute.Dexterity,
            PlayerAttribute.Vitality => DiabloPlayerAttribute.Vitality,
            _ => (DiabloPlayerAttribute)0,
        };
        return new DiabloAllocateAttributeIntent(attribute, request.Amount);
    }

    public StorePlayerSnapshot GetPlayerState(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        return WithActiveState(state =>
            state.Runtime.Read(sessionId, state.Simulation.CapturePlayerState));
    }

    public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        return WithActiveState(active => active.Runtime.Capture(sessionId, tick, (state, participants) => {
            if (active.IsRestoredCohort && state.EntityId != entityId)
                throw new InvalidOperationException(
                    "A restored cohort snapshot cannot rebind a participant entity.");
            if (!active.IsRestoredCohort)
                state.EntityId = entityId;
            var participantSnapshots = participants
                .Where(participant => participant.EntityId != 0)
                .Select(active.Simulation.CapturePlayerState)
                .ToArray();
            return DiabloProtocolMapper.ToProtocolSnapshot(
                active.Simulation.CapturePresentationSnapshot(state, tick),
                participantSnapshots,
                state.PlayerClass?.Flags.HasFlag(DiabloPlayerClassFlags.TrapSense) ?? true,
                active.Simulation.Spells,
                active.Simulation.SpellBooks,
                active.Simulation.Items,
                active.Simulation.WorldState.CapturePresentationLevelGeometry(),
                active.Simulation.WorldState.PublishedWarpTargets,
                allowZeroPlayerEntityId: entityId == 0,
                monsterMissiles: active.Simulation.MonsterMissiles);
        }));
    }

    /**
     * Serializes complete authoritative session state for persistence or migration.
     * Capturing at the last advanced tick flushes native-timed effects before save.
     */
    public string ExportPlayerSave(string sessionId)
    {
        return WithActiveState(active => {
            var tick = active.Runtime.LastAdvancedTick;
            var snapshot = active.Runtime.Capture(
                sessionId,
                tick,
                state => active.Simulation.CaptureSnapshot(state, tick));
            return active.SaveCodec.Serialize(snapshot);
        });
    }

    public PackedAuthoritativeMenuHero PackMenuHero(string sessionId)
        => WithActiveState(active => active.Runtime.Capture(sessionId, active.Runtime.LastAdvancedTick, state => {
            var player = active.Simulation.CapturePlayerState(state);
            return new PackedAuthoritativeMenuHero(player.CharacterLevel, DiabloCohortCodec.PackMenuHero(player));
        }));

    /** Restore roster progress into the existing world actor, retaining the owner's ID and command ledger. */
    public void RefreshMenuHero(string sessionId, AuthoritativeMenuHero hero)
    {
        if (!hero.PackedPlayer || hero.SessionId != sessionId || hero.ModuleId != CohortModuleId)
            throw new InvalidDataException("The saved multiplayer hero belongs to a different participant or module.");
        var saved = DiabloCohortCodec.UnpackMenuHero(hero.SerializedModuleState);
        _ = WithActiveState(active => {
            var requiredLevel = NativeMultiplayerDifficulty.MinimumLevel(DiabloProtocolMapper.ToProtocolDifficulty(active.Simulation.Difficulty));
            if (saved.CharacterLevel < requiredLevel)
                throw new InvalidDataException($"Your character must reach level {requiredLevel} to enter this multiplayer game.");
            active.Runtime.Write(sessionId, player => {
                active.Simulation.RestoreNewGameHero(player, saved);
                player.LastAppliedTick = active.Runtime.LastAdvancedTick;
            });
            return 0;
        });
    }

    /** Exports the complete player and authoritative world state for migration. */
    public string ExportSessionState(string sessionId)
    {
        return ExportPlayerSave(sessionId);
    }

    /** Restores a validated save into an existing session without changing world configuration. */
    public void ImportPlayerSave(string sessionId, string serializedSave)
    {
        _ = WithActiveState(active => {
            var snapshot = active.SaveCodec.Deserialize(serializedSave);
            active.Runtime.WriteOrAddParticipant(
                sessionId,
                () => {
                    var savedTemplate = active.PlayerTemplateFactory(
                        sessionId,
                        snapshot.Player.CharacterClassId)
                        ?? throw new InvalidOperationException(
                            "The player-template factory returned no saved-class template.");
                    return savedTemplate.CreatePlayer();
                },
                player => active.Simulation.RestoreSnapshot(player, snapshot));
            active.Runtime.RestoreAtTick(snapshot.Tick);
            return 0;
        });
    }

    /** Restores the complete player and authoritative world state for migration. */
    public void ImportSessionState(string sessionId, string serializedState)
    {
        ImportPlayerSave(sessionId, serializedState);
    }

    /** Returns the world tick restored from the server-owned session state. */
    public ulong GetSessionStateTick(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        return WithActiveState(state => state.Runtime.LastAdvancedTick);
    }

    /** Advances statuses and autonomous monster behavior at a server tick boundary. */
    public void WarmFloorEntries()
        => WithActiveState(state => state.Simulation).WarmNativeFloorEntries();

    public void AdvanceTo(ulong tick)
    {
        _ = WithActiveState(state => {
            state.Runtime.AdvanceTo(tick);
            return 0;
        });
    }

    public AudioEventWatermark CaptureAudioWatermark() => WithActiveState(state => new AudioEventWatermark {
        StreamId = state.AudioStreamId,
        ThroughSequence = state.Simulation.WorldState.NativeAudioSequence,
    });

    public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("A session ID is required.", nameof(sessionId));

        return WithActiveState(state => {
            var gameplay = state.Runtime.DrainEvents(sessionId);
            var batch = DiabloProtocolMapper.ToProtocolEventBatch(gameplay, entityId, tick, state.Simulation.DialogueMessages);
            return DiabloProtocolMapper.AppendNativeAudio(batch, state.Simulation.WorldState.DrainNativeAudio(entityId),
                state.AudioStreamId, tick);
        });
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteStoreOpening(
        AuthoritativePlayerState player, Command command, ulong appliedTick)
    {
        var result = ExecuteStoreIntent(player, new DiabloOpenStoreIntent(command.OpenStoreRequested.StoreId), appliedTick);
        if (result.Result.Succeeded) player.RecordStoreSessionOpening(command.ClientSequence);
        return result;
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteTownerInteraction(
        AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants, Command command, ulong appliedTick)
    {
        var result = ExecuteWorldIntent(player, participants,
            new DiabloTalkToTownerIntent(checked((int)command.TalkToTownerRequested.TownerId)), appliedTick);
        if (result.Result.Succeeded && command.TalkToTownerRequested.TownerId == 6 && simulation.WorldState.HasNativeCathedralItems)
            player.RecordStoreSessionOpening(command.ClientSequence);
        return result;
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteStorePurchase(
        AuthoritativePlayerState player, Command command, ulong appliedTick)
    {
        // The ledger resolves known attempts first. An unknown older command must not borrow a reopened shop.
        if (!player.IsStorePurchaseSequenceCurrent(command.ClientSequence))
            return new(CommandExecutionResult.Rejected(CommandRejectReason.NotAllowed));
        return ExecuteStoreIntent(player,
            new DiabloPurchaseIntent(command.PurchaseRequested.StoreId, command.PurchaseRequested.StoreSlot) {
                // The host marks a quote-capable peer's omitted quote as invalid.
                // Only legacy unquoted requests reach the sequence-guarded path.
                ExpectedOfferId = command.PurchaseRequested.HasOfferId ? command.PurchaseRequested.OfferId : null,
                Premium = command.PurchaseRequested.Premium,
            }, appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteStoreIntent(
        AuthoritativePlayerState player,
        DiabloStoreIntent intent,
        ulong appliedTick)
    {
        var result = simulation.Execute(player, intent, appliedTick);
        if (result.Succeeded)
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Accepted,
                result.Events);

        var rejectReason = DiabloGameplayModule.ToCommandRejectReason(result.Failure)
            ?? throw new InvalidOperationException("A rejected Diablo intent must provide a reason.");
        return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
            CommandExecutionResult.Rejected(rejectReason),
            result.Events);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteWorldIntent(
        AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants,
        DiabloWorldIntent intent,
        ulong appliedTick)
    {
        var result = simulation.Execute(player, intent, appliedTick, participants);
        if (result.Succeeded) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Accepted,
                result.Events);
        }

        var rejectReason = DiabloGameplayModule.ToCommandRejectReason(result.Failure)
            ?? throw new InvalidOperationException("A rejected Diablo intent must provide a reason.");
        return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
            CommandExecutionResult.Rejected(rejectReason),
            result.Events);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteCombatIntent(
        AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants,
        DiabloCombatIntent intent,
        ulong appliedTick)
    {
        var result = simulation.Execute(player, intent, appliedTick, participants);
        if (result.Succeeded) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Accepted,
                result.Events);
        }

        var rejectReason = DiabloGameplayModule.ToCommandRejectReason(result.Failure)
            ?? throw new InvalidOperationException("A rejected Diablo intent must provide a reason.");
        return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
            CommandExecutionResult.Rejected(rejectReason),
            result.Events);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteCastIntent(
        AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants,
        CastRequested request,
        ulong appliedTick)
    {
        var source = request.Source switch {
            CastSourceKind.Unspecified => DiabloCastSourceKind.Unspecified,
            CastSourceKind.Ability => DiabloCastSourceKind.Ability,
            CastSourceKind.MemorizedSpell => DiabloCastSourceKind.MemorizedSpell,
            CastSourceKind.ChargedItem => DiabloCastSourceKind.ChargedItem,
            CastSourceKind.ConsumableItem => DiabloCastSourceKind.ConsumableItem,
            _ => (DiabloCastSourceKind?)null,
        };
        if (!source.HasValue
            || !TryMapItemReference(request.SourceItem, out var sourceItem)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }

        return ExecuteCombatIntent(
            player,
            participants,
            new DiabloCastIntent(
                request.SpellId,
                request.TargetEntityId,
                request.TargetX,
                request.TargetY,
                source.Value,
                sourceItem),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteItemServiceIntent(
        AuthoritativePlayerState player,
        PlayerItemReference? reference,
        uint inventoryIndex,
        Func<DiabloPlayerItemReference?, uint, DiabloStoreIntent> createIntent,
        ulong appliedTick)
    {
        if (!TryMapItemReference(reference, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(player, createIntent(item, inventoryIndex), appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteIdentifyItemIntent(
        AuthoritativePlayerState player,
        IdentifyItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        if (!TryMapItemServiceSource(request.Source, out var source)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        if (!TryMapItemReference(request.SourceItem, out var sourceItem)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloIdentifyItemIntent(item, request.InventoryIndex, source, sourceItem),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteReadBookIntent(
        AuthoritativePlayerState player,
        ReadBookRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloReadBookIntent(item, request.InventoryIndex),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteUseConsumableIntent(
        AuthoritativePlayerState player,
        UseConsumableRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item) || !item.HasValue) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        if (!TryMapItemReference(request.TargetItem, out var target)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloUseConsumableIntent(item.Value, target),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteMoveInventoryItemIntent(
        AuthoritativePlayerState player,
        MoveInventoryItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloMoveInventoryItemIntent(item, request.InventoryIndex, request.TargetCell),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteRepairItemIntent(
        AuthoritativePlayerState player,
        RepairItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        if (!TryMapItemServiceSource(request.Source, out var source)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloRepairItemIntent(item, request.InventoryIndex, source),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteRechargeItemIntent(
        AuthoritativePlayerState player,
        RechargeItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        if (!TryMapItemServiceSource(request.Source, out var source)) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }
        return ExecuteStoreIntent(
            player,
            new DiabloRechargeItemIntent(item, request.InventoryIndex, source),
            appliedTick);
    }

    private static bool TryMapItemServiceSource(
        ItemServiceSourceKind source,
        out DiabloItemServiceSourceKind mapped)
    {
        mapped = source switch {
            ItemServiceSourceKind.Unspecified => DiabloItemServiceSourceKind.Vendor,
            ItemServiceSourceKind.ClassAbility => DiabloItemServiceSourceKind.ClassAbility,
            ItemServiceSourceKind.ConsumableItem => DiabloItemServiceSourceKind.ConsumableItem,
            _ => (DiabloItemServiceSourceKind)(-1),
        };
        return Enum.IsDefined(mapped);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteMoveItemIntent(
        AuthoritativePlayerState player,
        MoveItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item, allowHeld: true)
            || !item.HasValue
            || !TryMapItemReference(request.Destination, out var destination)
            || !destination.HasValue) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }

        return ExecuteStoreIntent(
            player,
            new DiabloMoveItemIntent(item.Value, destination.Value),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteDropItemIntent(
        AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants,
        DropItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item)
            || !item.HasValue) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }

        return ExecuteWorldIntent(
            player,
            participants,
            new DiabloDropItemIntent(
                item.Value,
                request.TargetX,
                request.TargetY),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteSplitGoldIntent(
        AuthoritativePlayerState player,
        SplitGoldRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item) || !item.HasValue) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }

        return ExecuteStoreIntent(
            player,
            new DiabloSplitGoldIntent(item.Value, request.Amount),
            appliedTick);
    }

    private SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent> ExecuteAutoEquipItemIntent(
        AuthoritativePlayerState player,
        AutoEquipItemRequested request,
        ulong appliedTick)
    {
        if (!TryMapItemReference(request.Item, out var item, allowHeld: true) || !item.HasValue) {
            return new SimulationStepResult<CommandExecutionResult, DiabloGameplayEvent>(
                CommandExecutionResult.Rejected(CommandRejectReason.Malformed));
        }

        return ExecuteStoreIntent(
            player,
            new DiabloAutoEquipItemIntent(
                item.Value,
                request.HasEquipmentSlot ? request.EquipmentSlot : null),
            appliedTick);
    }

    private static bool TryMapItemReference(
        PlayerItemReference? source,
        out DiabloPlayerItemReference? destination,
        bool allowHeld = false)
    {
        if (source is null) {
            destination = null;
            return true;
        }

        var location = source.Location switch {
            PlayerItemLocation.Inventory => DiabloPlayerItemLocation.Inventory,
            PlayerItemLocation.Belt => DiabloPlayerItemLocation.Belt,
            PlayerItemLocation.Equipment => DiabloPlayerItemLocation.Equipment,
            PlayerItemLocation.Stash => DiabloPlayerItemLocation.Stash,
            PlayerItemLocation.Held when allowHeld => DiabloPlayerItemLocation.Held,
            _ => (DiabloPlayerItemLocation?)null,
        };
        if (!location.HasValue) {
            destination = null;
            return false;
        }

        if (source.Slot >= (location.Value switch {
            DiabloPlayerItemLocation.Inventory => NativeMaximumInventoryCount,
            DiabloPlayerItemLocation.Belt => NativeMaximumBeltCount,
            DiabloPlayerItemLocation.Equipment => NativeMaximumEquipmentCount,
            DiabloPlayerItemLocation.Stash => NativeStashCellCount,
            DiabloPlayerItemLocation.Held => 1,
            _ => 0,
        })
            || location.Value == DiabloPlayerItemLocation.Stash
                && source.Page >= NativeStashPageCount) {
            destination = null;
            return false;
        }

        destination = new DiabloPlayerItemReference(
            location.Value,
            source.Slot,
            source.StableItemId,
            source.Page);
        return true;
    }

}
