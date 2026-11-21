using Devilution.Data;

namespace Devilution.Diablo;

/** Optional server-owned encounter policy used during content activation. */
public sealed record DiabloMonsterSpawnConfiguration(
    int MaximumMonsters,
    uint? LevelId = null)
{
    public DiabloMonsterSpawnConfiguration Validate()
    {
        if (MaximumMonsters < 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumMonsters));
        return this;
    }
}

/** Fully validated module-owned game state created from composed content. */
public sealed record DiabloContentActivation
{
    public DiabloContentActivation(
        DiabloSimulation simulation,
        IDiabloStoreRules storeRules,
        AuthoritativePlayerClassCatalog playerClasses,
        AuthoritativePlayerAnimationCatalog playerAnimations,
        AuthoritativePlayerLoadoutCatalog playerLoadouts,
        uint defaultStartingLevelId,
        AuthoritativeLevelGenerationCatalog? levelGeneration = null,
        AuthoritativeQuestTypeCatalog? questTypes = null,
        AuthoritativeQuestPoolCatalog? questPools = null,
        AuthoritativeSetLevelNameCatalog? setLevelNames = null,
        AuthoritativeMonsterSpawnPlanner? monsterSpawnPlanner = null,
        AuthoritativeMonsterMissileCatalog? monsterMissiles = null,
        uint adriaStoreId = DiabloStoreCommandProcessor.AdriaStoreId,
        uint storytellerStoreId = DiabloStoreCommandProcessor.StorytellerStoreId,
        AuthoritativeWorldRules? worldRules = null,
        AuthoritativeSpellBookCatalog? spellBooks = null,
        AuthoritativeQuestTownerInteractionCatalog? questTownerInteractions = null,
        AuthoritativeQuestDialogueStageCatalog? questDialogueStages = null,
        AuthoritativeQuestRouteMessageCatalog? questRouteMessages = null,
        AuthoritativeDialogueMessageCatalog? dialogueMessages = null,
        AuthoritativeSetLevelObjectCatalog? setLevelObjects = null,
        AuthoritativeSetLevelMapCatalog? setLevelMaps = null,
        AuthoritativeNativeDunObjectCatalog? nativeDunObjects = null,
        AuthoritativeNativeDunFragmentCatalog? nativeDunFragments = null,
        AuthoritativeNativeDunFragmentObjectCatalog? nativeDunFragmentObjects = null,
        AuthoritativeQuestSequenceVariantCatalog? questSequenceVariants = null,
        AuthoritativeUniqueMonsterPlacementCatalog? uniqueMonsterPlacements = null,
        AuthoritativeProceduralSetPieceOriginCatalog? proceduralSetPieceOrigins = null,
        AuthoritativeNativeDunMonsterCatalog? nativeDunMonsters = null,
        AuthoritativeUniqueMonsterPackCatalog? uniqueMonsterPacks = null,
        AuthoritativeExperienceCatalog? experience = null,
        AuthoritativeNativeMissileCatalog? nativeMissiles = null,
        AuthoritativeNativeMissileSpriteCatalog? nativeMissileSprites = null,
        AuthoritativeMonsterSpawnPolicyCatalog? monsterSpawnPolicies = null,
        AuthoritativeTownerGreetingCatalog? townerGreetings = null,
        AuthoritativeNativeDunGeometryCatalog? nativeDunGeometry = null,
        AuthoritativeNativeSpellCatalog? nativeSpells = null,
        AuthoritativeNativeMiscCatalog? nativeItemMisc = null,
        AuthoritativeNativeItemTopologyCatalog? nativeItemTopology = null,
        AuthoritativeNativeItemTagCatalog? nativeItemTags = null)
    {
        Simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
        StoreRules = storeRules ?? throw new ArgumentNullException(nameof(storeRules));
        PlayerClasses = playerClasses
            ?? throw new ArgumentNullException(nameof(playerClasses));
        PlayerAnimations = playerAnimations
            ?? throw new ArgumentNullException(nameof(playerAnimations));
        PlayerLoadouts = playerLoadouts
            ?? throw new ArgumentNullException(nameof(playerLoadouts));
        DefaultStartingLevelId = defaultStartingLevelId;
        LevelGeneration = levelGeneration;
        QuestTypes = questTypes;
        QuestPools = questPools;
        SetLevelNames = setLevelNames;
        MonsterSpawnPlanner = monsterSpawnPlanner;
        MonsterSpawnPolicies = monsterSpawnPolicies;
        MonsterMissiles = monsterMissiles;
        AdriaStoreId = adriaStoreId;
        StorytellerStoreId = storytellerStoreId;
        WorldRules = worldRules ?? AuthoritativeWorldRules.NativeDefaults;
        SpellBooks = spellBooks;
        QuestTownerInteractions = questTownerInteractions;
        QuestDialogueStages = questDialogueStages;
        QuestRouteMessages = questRouteMessages;
        DialogueMessages = dialogueMessages;
        SetLevelObjects = setLevelObjects;
        ProceduralSetPieceOrigins = proceduralSetPieceOrigins;
        SetLevelMaps = setLevelMaps;
        NativeDunObjects = nativeDunObjects;
        NativeDunFragments = nativeDunFragments;
        NativeDunGeometry = nativeDunGeometry;
        NativeDunFragmentObjects = nativeDunFragmentObjects;
        NativeDunMonsters = nativeDunMonsters;
        QuestSequenceVariants = questSequenceVariants;
        UniqueMonsterPlacements = uniqueMonsterPlacements;
        UniqueMonsterPacks = uniqueMonsterPacks;
        Experience = experience;
        NativeMissiles = nativeMissiles;
        NativeMissileSprites = nativeMissileSprites;
        TownerGreetings = townerGreetings;
        NativeSpells = nativeSpells;
        NativeItemMisc = nativeItemMisc;
        NativeItemTopology = nativeItemTopology;
        NativeItemTags = nativeItemTags;
    }

    public DiabloSimulation Simulation { get; }

    /** Canonical class-bound native starting facts; absent outside native population profiles. */
    public AuthoritativeCathedralNativeCharacterStart? NativeCharacterStart { get; init; }

    /** The profile's Catacombs (L5-L8) metadata; absent outside native profiles built since batch 2.1. */
    public AuthoritativeCatacombsPopulationMetadata? NativeCatacombsMetadata { get; init; }

    /** Optional L9-L12 inputs; older profiles without this sidecar retain their original route. */
    public AuthoritativeCavesPopulationMetadata? NativeCavesMetadata { get; init; }
    public AuthoritativeHellPopulationMetadata? NativeHellMetadata { get; init; }

    internal DiabloSimulationOptions? TrustedOptions { get; init; }

    /** Trusted activated configuration retained without exposing host persistence. */
    public Func<DiabloCohortState, DiabloCohortCandidate>? CohortCandidateFactory { get; init; }

    public IDiabloStoreRules StoreRules { get; }

    public AuthoritativePlayerClassCatalog PlayerClasses { get; }

    public AuthoritativePlayerAnimationCatalog PlayerAnimations { get; }

    public AuthoritativePlayerLoadoutCatalog PlayerLoadouts { get; }

    public uint DefaultStartingLevelId { get; }

    /** Native level-range rules reserved for server-owned map generation. */
    public AuthoritativeLevelGenerationCatalog? LevelGeneration { get; }

    public AuthoritativeQuestTypeCatalog? QuestTypes { get; }

    public AuthoritativeQuestPoolCatalog? QuestPools { get; }

    public AuthoritativeSetLevelNameCatalog? SetLevelNames { get; }

    /** Server-owned level spawn planning from the activated content contract. */
    public AuthoritativeMonsterSpawnPlanner? MonsterSpawnPlanner { get; }

    /** Validated content-owned procedural monster admission roles. */
    public AuthoritativeMonsterSpawnPolicyCatalog? MonsterSpawnPolicies { get; }

    /** Validated native AI-to-missile mappings from the active content pack. */
    public AuthoritativeMonsterMissileCatalog? MonsterMissiles { get; }

    /** Validated native missile identities and presentation metadata. */
    public AuthoritativeNativeMissileCatalog? NativeMissiles { get; }

    /** Validated native missile sprite dimensions and animation timing. */
    public AuthoritativeNativeMissileSpriteCatalog? NativeMissileSprites { get; }

    public AuthoritativeTownerGreetingCatalog? TownerGreetings { get; }

    /** Validated native spell namespace retained for legacy item compatibility. */
    public AuthoritativeNativeSpellCatalog? NativeSpells { get; }

    /** Validated native miscellaneous-item namespace retained for legacy compatibility. */
    public AuthoritativeNativeMiscCatalog? NativeItemMisc { get; }

    /** Validated native item topology namespace retained for legacy compatibility. */
    public AuthoritativeNativeItemTopologyCatalog? NativeItemTopology { get; }

    /** Validated native item-generation tags retained for legacy compatibility. */
    public AuthoritativeNativeItemTagCatalog? NativeItemTags { get; }

    /** Service-only store identity supplied by the active world rules. */
    public uint AdriaStoreId { get; }

    /** Service-only store identity supplied by the active world rules. */
    public uint StorytellerStoreId { get; }

    /** Validated world identities and optional Town Portal destination geometry. */
    public AuthoritativeWorldRules WorldRules { get; }

    /** Validated native dynamic spell-book metadata from the active content pack. */
    public AuthoritativeSpellBookCatalog? SpellBooks { get; }

    /** Validated repeatable quest/towner interactions from the active content pack. */
    public AuthoritativeQuestTownerInteractionCatalog? QuestTownerInteractions { get; }

    /** Validated staged unique-monster dialogue from the active content pack. */
    public AuthoritativeQuestDialogueStageCatalog? QuestDialogueStages { get; }

    /** Validated route-entry dialogue supplied by the active content pack. */
    public AuthoritativeQuestRouteMessageCatalog? QuestRouteMessages { get; }

    /** Validated server-owned text for authored dialogue events. */
    public AuthoritativeDialogueMessageCatalog? DialogueMessages { get; }

    /** Validated native fixed-object placements materialized when geometry is available. */
    public AuthoritativeSetLevelObjectCatalog? SetLevelObjects { get; }

    /** Validated deterministic origin rules for generated set-piece placements. */
    public AuthoritativeProceduralSetPieceOriginCatalog? ProceduralSetPieceOrigins { get; }

    /** Validated mappings for native DUN object-layer materialization. */
    public AuthoritativeNativeDunObjectCatalog? NativeDunObjects { get; }

    /** Validated native DUN fragments composed into ordinary runtime levels. */
    public AuthoritativeNativeDunFragmentCatalog? NativeDunFragments { get; }

    /** Shared validated native geometry definitions retained by activation. */
    public AuthoritativeNativeDunGeometryCatalog? NativeDunGeometry { get; }

    /** Validated anchor-relative authored objects for native DUN fragments. */
    public AuthoritativeNativeDunFragmentObjectCatalog? NativeDunFragmentObjects { get; }

    /** Validated raw DUN monster-layer conversion mappings. */
    public AuthoritativeNativeDunMonsterCatalog? NativeDunMonsters { get; }

    /** Validated native ordered-quest layout alternatives selected at activation. */
    public AuthoritativeQuestSequenceVariantCatalog? QuestSequenceVariants { get; }

    /** Validated content-owned placements for generated unique encounters. */
    public AuthoritativeUniqueMonsterPlacementCatalog? UniqueMonsterPlacements { get; }

    /** Validated pack placement metadata for generated unique encounters. */
    public AuthoritativeUniqueMonsterPackCatalog? UniqueMonsterPacks { get; }

    /** Validated native set-level map assets and entry points used by activation. */
    public AuthoritativeSetLevelMapCatalog? SetLevelMaps { get; }

    /** Acceptance-only played equipment uses the native generator and the ordinary item projection. */
    public EquippedStoreItem CreateNativeTestEquipment(uint slot, uint itemId, uint seed, int itemLevel)
    {
        if (seed == 0 || itemLevel is < 1 or > 50) throw new InvalidDataException("Invalid native test equipment roll.");
        var profile = TrustedOptions?.NativeCathedralItems
            ?? throw new InvalidDataException("Native test equipment requires the compiled native item profile.");
        var definition = Simulation.Items!.GetRequired(itemId);
        var result = AuthoritativeCathedralThemeItemGenerator.SetupAllItems(
            new(seed, definition.NativeItemIndex, itemLevel, 0, true, false, ResetBeforeGetItemAttrs: true),
            profile.ItemCatalog, profile.ItemPolicy);
        if (result.Item.Magical != 1) throw new InvalidDataException("A native test equipment seed must produce ordinary magic gear.");
        var runtime = new AuthoritativeCathedralItemRuntime(profile);
        // Played gear may predate this fresh world's L1 bindings (for example a deep-floor ring).
        var binding = new AuthoritativeCathedralItemContentBinding(definition.NativeItemIndex, definition.ItemId,
            definition.StableSymbol, definition.InventoryWidth, definition.InventoryHeight, definition.SpellSourceKind, definition.ItemActionKind);
        var state = runtime.ProjectNativeItem(0, 1, seed, 0, result.Item with { Identified = true },
            binding, profile.ContentInventoryDimensions).State;
        if (state.StableItemId != itemId) throw new InvalidDataException("Native test equipment changed its base item.");
        return new(slot, seed, state);
    }

    /** Validated cumulative character-level experience thresholds. */
    public AuthoritativeExperienceCatalog? Experience { get; }
}

/** Engine capability that validates content and creates one Diablo game state. */
public interface IDiabloContentBootstrap
{
    ContentSchemaIdentity Schema { get; }

    DiabloContentActivation Activate(
        ComposedContent content,
        uint randomSeed = 0,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloMonsterSpawnConfiguration? monsterSpawns = null,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal);
}

/** Additive, explicitly selected native-generation capability; legacy activation is unchanged. */
public interface IDiabloNativeGeneratedContentBootstrap
{
    DiabloContentActivation ActivateGenerated(
        ComposedContent content,
        uint randomSeed = 0,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloMonsterSpawnConfiguration? monsterSpawns = null,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal);
}

/** Separate opt-in ordinary Cathedral depths 1-4 contract; existing L1 profiles stay unchanged. */
public interface IDiabloCathedralDepthContentBootstrap
{
    DiabloContentActivation ActivateDepths(
        ComposedContent content,
        uint randomSeed = 0,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloMonsterSpawnConfiguration? monsterSpawns = null,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal);
}

/** First-party content activation kept entirely inside the Diablo module. */
/** Explicit mutable-door profile; no existing generation profile changes behavior. */
public interface IDiabloCathedralDoorContentBootstrap
{
    DiabloContentActivation ActivateDoors(
        ComposedContent content, uint randomSeed = 0,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloMonsterSpawnConfiguration? monsterSpawns = null,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal);
}

/** Explicit opt-in native-populated L1 route; legacy door/depth profiles are unchanged. */
public interface IDiabloCathedralNativePopulationBootstrap
{
    DiabloContentActivation ActivateNativePopulation(
        ComposedContent content, uint randomSeed = 0,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        DiabloMonsterSpawnConfiguration? monsterSpawns = null,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal);
}

public interface IDiabloCathedralNativeProgressionBootstrap
{
    DiabloContentActivation ActivateNativeProgression(ComposedContent content, uint randomSeed = 0);
}

public interface IDiabloCathedralNativeDepthProgressionBootstrap
{
    DiabloContentActivation ActivateNativeDepthProgression(ComposedContent content, uint randomSeed = 0);

    /** Activates one class of an all-class profile's depth content (compile-time validation). */
    DiabloContentActivation ActivateNativeDepthProgressionClass(ComposedContent content, uint classId, uint randomSeed = 0)
        => throw new NotSupportedException("This bootstrap does not activate all-class native profiles.");
}

/** Explicit Town backing and native depth progression; earlier profiles never opt in. */
public interface IDiabloCathedralNativeTownProgressionBootstrap
{
    DiabloContentActivation ActivateNativeTownProgression(ComposedContent content, uint randomSeed = 0);

    /** Class IDs an all-class Town profile can start, in table order. */
    IReadOnlyList<uint> GetNativeTownClassIds(ComposedContent content)
        => throw new NotSupportedException("This bootstrap does not activate all-class native profiles.");

    /** Activates one class of an all-class Town profile; class-bound profiles use ActivateNativeTownProgression. */
    DiabloContentActivation ActivateNativeTownClass(ComposedContent content, uint classId, uint randomSeed = 0)
        => throw new NotSupportedException("This bootstrap does not activate all-class native profiles.");

    /** As above in a game mode; multiplayer generates Cathedral L1-L4 with native multiplayer rules. */
    DiabloContentActivation ActivateNativeTownClass(ComposedContent content, uint classId, uint randomSeed, DiabloGameMode gameMode)
        => gameMode == DiabloGameMode.SinglePlayer
            ? ActivateNativeTownClass(content, classId, randomSeed)
            : throw new NotSupportedException("This bootstrap does not activate multiplayer native profiles.");

    DiabloContentActivation ActivateNativeTownClass(ComposedContent content, uint classId, uint randomSeed,
        DiabloGameMode gameMode, Devilution.Domain.NativeQuestMode? questMode)
        => questMode is null ? ActivateNativeTownClass(content, classId, randomSeed, gameMode)
            : throw new NotSupportedException("This bootstrap does not activate native quest campaigns.");
}

