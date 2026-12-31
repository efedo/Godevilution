using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Host;
using Devilution.Server.Stores;

namespace Devilution.Server.Gameplay;

/** Server-side Diablo bridge kept outside Domain, Data, Engine, and the module. */
public sealed class DiabloAuthoritativeGameHostAdapterFactory
    : IAuthoritativeGameHostAdapterFactory
{
    public const string NativeGeneratedId = "devilution.diablo.cathedral-l1.v1";
    public const string CathedralDepthId = "devilution.diablo.cathedral-depths.v1";
    public const string CathedralDoorId = "devilution.diablo.cathedral-doors.v1";
    public const string CathedralNativePopulationId = "devilution.diablo.cathedral-native-population.v1";
    public const string CathedralNativeProgressionId = "devilution.diablo.cathedral-native-progression.v1";
    public const string CathedralNativeDepthProgressionId = "devilution.diablo.cathedral-native-depth-progression.v1";
    public const string CathedralNativeClassProgressionId = "devilution.diablo.cathedral-native-class-progression.v1";
    public const string CathedralNativeTownProgressionId = "devilution.diablo.cathedral-native-town-progression.v1";
    /** One native Town profile for Warrior, Rogue and Sorcerer; the first participant's class selects the run. */
    public const string CathedralNativeAllClassTownId = "devilution.diablo.cathedral-native-all-class-town.v1";
    private static readonly uint[] AllClassTownClassIds = [0, 1, 2];
    private readonly string adapterId;

    public DiabloAuthoritativeGameHostAdapterFactory() : this(false) { }

    public DiabloAuthoritativeGameHostAdapterFactory(bool nativeGenerated)
        : this(nativeGenerated ? NativeGeneratedId : "devilution.diablo") { }

    /** Explicit profile selection; the bool constructor retains its original L1 meaning. */
    public DiabloAuthoritativeGameHostAdapterFactory(string adapterId)
    {
        if (adapterId is not ("devilution.diablo" or NativeGeneratedId or CathedralDepthId or CathedralDoorId
            or CathedralNativePopulationId or CathedralNativeProgressionId or CathedralNativeDepthProgressionId
            or CathedralNativeClassProgressionId or CathedralNativeTownProgressionId or CathedralNativeAllClassTownId))
            throw new ArgumentException("Unsupported built-in Diablo adapter profile.", nameof(adapterId));
        this.adapterId = adapterId;
    }

    public string Id => adapterId;

    public IReadOnlyList<IGameplayModule> CreateBuiltInModules()
    {
        return [new DiabloModule()];
    }

    public bool CanActivate(GameplayModuleRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return adapterId switch {
            CathedralNativeTownProgressionId or CathedralNativeAllClassTownId
                => registry.TryGetCapability<IDiabloCathedralNativeTownProgressionBootstrap>(out _),
            NativeGeneratedId => registry.TryGetCapability<IDiabloNativeGeneratedContentBootstrap>(out _),
            CathedralDepthId => registry.TryGetCapability<IDiabloCathedralDepthContentBootstrap>(out _),
            CathedralDoorId => registry.TryGetCapability<IDiabloCathedralDoorContentBootstrap>(out _),
            CathedralNativePopulationId => registry.TryGetCapability<IDiabloCathedralNativePopulationBootstrap>(out _),
            CathedralNativeProgressionId => registry.TryGetCapability<IDiabloCathedralNativeProgressionBootstrap>(out _),
            CathedralNativeDepthProgressionId or CathedralNativeClassProgressionId
                => registry.TryGetCapability<IDiabloCathedralNativeDepthProgressionBootstrap>(out _),
            _ => registry.TryGetCapability<IDiabloContentBootstrap>(out _),
        };
    }

    public IAuthoritativeGameHostAdapter Activate(
        GameplayModuleRegistry registry,
        ComposedContent content,
        AuthoritativePlayerStartConfiguration playerStart)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(playerStart);
        if (playerStart.QuestMode is not null && adapterId != CathedralNativeAllClassTownId)
            throw new NotSupportedException("Native quest campaigns require the all-class Town profile.");
        if ((adapterId is CathedralNativePopulationId or CathedralNativeProgressionId
                or CathedralNativeDepthProgressionId or CathedralNativeClassProgressionId or CathedralNativeTownProgressionId
                or CathedralNativeAllClassTownId)
            // The default all-class profile also hosts native multiplayer (batch 1.5a).
            && ((playerStart.GameMode != AuthoritativeGameMode.SinglePlayer
                    && !(adapterId == CathedralNativeAllClassTownId && playerStart.GameMode == AuthoritativeGameMode.Multiplayer))
                || playerStart.Difficulty != AuthoritativeGameDifficulty.Normal
                || playerStart.ProceduralMonsterLimit is not null
                || playerStart.ProceduralMonsterLevelId is not null
                || playerStart.StartingLevelId is not (null or 0 or 1)
                || playerStart.StatPoints is not (null or 0)))
            throw new NotSupportedException(
                "The native-populated Cathedral profile requires a Normal start at Town or L1 without procedural overrides; only the all-class profile hosts multiplayer.");
        var gameMode = playerStart.GameMode switch {
            AuthoritativeGameMode.SinglePlayer => DiabloGameMode.SinglePlayer,
            AuthoritativeGameMode.Multiplayer => DiabloGameMode.Multiplayer,
            _ => throw new ArgumentOutOfRangeException(nameof(playerStart)),
        };
        var monsterSpawns = playerStart.ProceduralMonsterLimit is int maximumMonsters
            ? new DiabloMonsterSpawnConfiguration(maximumMonsters, playerStart.ProceduralMonsterLevelId)
            : null;
        var difficulty = playerStart.Difficulty switch {
            AuthoritativeGameDifficulty.Normal => DiabloDifficulty.Normal,
            AuthoritativeGameDifficulty.Nightmare => DiabloDifficulty.Nightmare,
            AuthoritativeGameDifficulty.Hell => DiabloDifficulty.Hell,
            _ => throw new ArgumentOutOfRangeException(nameof(playerStart)),
        };
        if (adapterId == CathedralNativeAllClassTownId) {
            NativeQuestMode? questMode = playerStart.QuestMode switch {
                null => null,
                AuthoritativeQuestMode.Pooled => NativeQuestMode.Pooled,
                AuthoritativeQuestMode.Full => NativeQuestMode.Full,
                AuthoritativeQuestMode.Multiplayer => NativeQuestMode.Multiplayer,
                _ => throw new ArgumentOutOfRangeException(nameof(playerStart)),
            };
            var town = registry.GetRequiredCapability<IDiabloCathedralNativeTownProgressionBootstrap>();
            if (!town.GetNativeTownClassIds(content).Order().SequenceEqual(AllClassTownClassIds))
                throw new InvalidDataException("The all-class native Town profile must start Warrior, Rogue and Sorcerer.");
            // Each class is its own native run; activate all of them and keep the one the player picks.
            // A test participant belongs to the run of its own class only. In multiplayer the first
            // participant's class generates the levels and later participants may pick any class.
            var testClass = playerStart.TestParticipantDefinition is { } definition
                ? NativeTestParticipant.Parse(definition).ClassSymbol : null;
            string[] classSymbols = ["warrior", "rogue", "sorcerer"];
            return new NativeClassSelectingGameHostAdapter(AllClassTownClassIds.ToDictionary(classId => classId,
                classId => CreateExecutor(town.ActivateNativeTownClass(content, classId, playerStart.RandomSeed, gameMode, questMode),
                    testClass is null || testClass == classSymbols[classId] ? playerStart : playerStart with { TestParticipantDefinition = null },
                    nativePopulation: true, classBound: true, nativeProtocol: true, allClass: true,
                    multiplayerClasses: gameMode == DiabloGameMode.Multiplayer ? AllClassTownClassIds : null)));
        }
        var activatedContent = adapterId switch {
            CathedralNativeTownProgressionId => registry.GetRequiredCapability<IDiabloCathedralNativeTownProgressionBootstrap>()
                .ActivateNativeTownProgression(content, playerStart.RandomSeed),
            CathedralDoorId => registry.GetRequiredCapability<IDiabloCathedralDoorContentBootstrap>()
                .ActivateDoors(content, playerStart.RandomSeed, gameMode, monsterSpawns, difficulty),
            CathedralNativePopulationId => registry.GetRequiredCapability<IDiabloCathedralNativePopulationBootstrap>()
                .ActivateNativePopulation(content, playerStart.RandomSeed, gameMode, monsterSpawns, difficulty),
            CathedralNativeProgressionId => registry.GetRequiredCapability<IDiabloCathedralNativeProgressionBootstrap>()
                .ActivateNativeProgression(content, playerStart.RandomSeed),
            CathedralNativeDepthProgressionId or CathedralNativeClassProgressionId
                => registry.GetRequiredCapability<IDiabloCathedralNativeDepthProgressionBootstrap>()
                .ActivateNativeDepthProgression(content, playerStart.RandomSeed),
            NativeGeneratedId => registry.GetRequiredCapability<IDiabloNativeGeneratedContentBootstrap>()
                .ActivateGenerated(content, playerStart.RandomSeed, gameMode, monsterSpawns, difficulty),
            CathedralDepthId => registry.GetRequiredCapability<IDiabloCathedralDepthContentBootstrap>()
                .ActivateDepths(content, playerStart.RandomSeed, gameMode, monsterSpawns, difficulty),
            _ => registry.GetRequiredCapability<IDiabloContentBootstrap>()
                .Activate(content, playerStart.RandomSeed, gameMode, monsterSpawns, difficulty),
        };
        return CreateExecutor(activatedContent, playerStart,
            nativePopulation: adapterId is CathedralNativePopulationId or CathedralNativeProgressionId
                or CathedralNativeDepthProgressionId or CathedralNativeClassProgressionId or CathedralNativeTownProgressionId,
            classBound: adapterId is CathedralNativeClassProgressionId or CathedralNativeTownProgressionId,
            nativeProtocol: adapterId is CathedralNativeDepthProgressionId or CathedralNativeClassProgressionId or CathedralNativeTownProgressionId);
    }

    private static StoreSimulationExecutor CreateExecutor(DiabloContentActivation activatedContent,
        AuthoritativePlayerStartConfiguration playerStart, bool nativePopulation, bool classBound, bool nativeProtocol,
        bool allClass = false, IReadOnlyCollection<uint>? multiplayerClasses = null)
    {
        var startingLevelId = playerStart.StartingLevelId
            ?? activatedContent.DefaultStartingLevelId;
        if (activatedContent.Simulation.WorldState.World is not { } world
            || !world.ContainsLevel(startingLevelId))
            throw new InvalidDataException(
                $"Starting level {startingLevelId} is not defined by the active content world.");
        var isNativePopulationProfile = nativePopulation;
        var isClassBoundNativeProfile = classBound;
        var characterStart = activatedContent.NativeCharacterStart;
        if (isClassBoundNativeProfile) {
            if (characterStart is not { HasCompiledTable: true, ClassId: 0 or 2 } && !(allClass && characterStart is { HasCompiledTable: true, ClassId: 1 }))
                throw new NotSupportedException(
                    "The class-bound native Cathedral progression requires an explicit Warrior or Sorcerer character-start table.");
        } else if (characterStart?.HasCompiledTable == true) {
            throw new NotSupportedException(
                "An explicit class-bound native character-start table requires the class-progression adapter profile.");
        }
        if (isNativePopulationProfile
            && startingLevelId is not (0 or 1))
            throw new NotSupportedException(
                "The native-populated Cathedral profile supports only Town and Cathedral L1 participant starts.");
        var startingPosition = world.GetStartPosition(startingLevelId);
        var testParticipant = playerStart.TestParticipantDefinition is { } definition
            ? NativeTestParticipant.Parse(definition) : null;
        if (testParticipant is not null && !isNativePopulationProfile)
            throw new NotSupportedException("A test participant is supported only on native-populated profiles.");
        var testStart = testParticipant?.ToTestStart(activatedContent.Simulation.Items
            ?? throw new InvalidDataException("A test participant requires the active item catalog."), activatedContent);
        if (testParticipant is not null && (activatedContent.Simulation.WorldState.HasNativeTown
            || testParticipant.TownWarpUnlocks != Devilution.Diablo.AuthoritativeTownWarpUnlocks.None))
            activatedContent.Simulation.WorldState.RestoreNativeHeroTownWarpUnlocks(testParticipant.TownWarpUnlocks);
        return new StoreSimulationExecutor(
            activatedContent,
            (sessionId, requestedClassId) => {
                var playerClass = isClassBoundNativeProfile
                    ? requestedClassId is { } joiningClassId && multiplayerClasses?.Contains(joiningClassId) == true
                        ? activatedContent.PlayerClasses.GetRequired(joiningClassId)
                    : requestedClassId.HasValue && requestedClassId.Value != characterStart!.ClassId
                        ? throw new NotSupportedException(
                            $"The class-bound native profile requires its compiled {characterStart!.ClassSymbol} class.")
                        : activatedContent.PlayerClasses.GetRequired(characterStart!.ClassId)
                    : requestedClassId.HasValue
                    ? activatedContent.PlayerClasses.TryGet(
                        requestedClassId.Value,
                        out var selected)
                        ? selected
                        : throw new InvalidDataException(
                            $"Requested player class ID {requestedClassId.Value} is not defined by active content.")
                    : isNativePopulationProfile
                        ? activatedContent.PlayerClasses.Definitions.Single(definition =>
                            string.Equals(definition.Symbol, "rogue", StringComparison.Ordinal))
                        : activatedContent.PlayerClasses.Default;
                if (isNativePopulationProfile && !isClassBoundNativeProfile
                    && !string.Equals(playerClass.Symbol, "rogue", StringComparison.Ordinal))
                    throw new NotSupportedException(
                        "The native-populated Cathedral profile is generated for the canonical Rogue class.");
                if (testParticipant is not null && !string.Equals(playerClass.Symbol, testParticipant.ClassSymbol, StringComparison.Ordinal))
                    throw new NotSupportedException($"The test participant is a {testParticipant.ClassSymbol}, not a {playerClass.Symbol}.");
                if (isNativePopulationProfile && testParticipant is null) {
                    var canonical = activatedContent.PlayerLoadouts.CreateTemplate(
                        "native-cathedral-population-profile",
                        playerClass.ClassId,
                        goldOverride: null,
                        lifeOverride: null,
                        manaOverride: null,
                        startingLevelId,
                        startingPositionX: startingPosition.X,
                        startingPositionY: startingPosition.Y);
                    if (playerStart.Gold is uint gold && gold != canonical.Gold
                        || playerStart.Life is int life && life != canonical.Life
                        || playerStart.Mana is int mana && mana != canonical.Mana)
                        throw new NotSupportedException(
                            $"The native-populated Cathedral profile requires canonical fresh {playerClass.Symbol} resources.");
                }
                return activatedContent.PlayerLoadouts.CreateTemplate(
                    sessionId,
                    playerClass.ClassId,
                    playerStart.Gold,
                    playerStart.Life,
                    playerStart.Mana,
                    startingLevelId,
                    playerStart.StatPoints,
                    startingPosition.X,
                    startingPosition.Y,
                    testStart);
            },
            saveCodec: null,
            supportedProtocolFeatures: nativeProtocol
                ? AuthoritativeProtocolFeatures.TargetCellPathing
                    | AuthoritativeProtocolFeatures.QueuedRangedAttacks
                    | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots
                    | AuthoritativeProtocolFeatures.CursorPickup
                    | AuthoritativeProtocolFeatures.MonsterKillCounts
                    | (playerStart.RunAllowed ? AuthoritativeProtocolFeatures.Running : AuthoritativeProtocolFeatures.None)
                : AuthoritativeProtocolFeatures.None);
    }
}

/** Explicit list of built-in host adapters; no filesystem scanning occurs. */
public static class BuiltInAuthoritativeGameHostAdapters
{
    public static IReadOnlyList<IAuthoritativeGameHostAdapterFactory> CreateFactories()
        => CreateFactories(null);

    /** Only explicit selection exposes the opt-in profile; default discovery stays unambiguous. */
    public static IReadOnlyList<IAuthoritativeGameHostAdapterFactory> CreateFactories(string? selectedFactoryId)
    {
        return [selectedFactoryId is DiabloAuthoritativeGameHostAdapterFactory.CathedralDepthId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralDoorId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativePopulationId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeProgressionId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeDepthProgressionId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeClassProgressionId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeTownProgressionId
                or DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeAllClassTownId
            ? new DiabloAuthoritativeGameHostAdapterFactory(selectedFactoryId)
            : new DiabloAuthoritativeGameHostAdapterFactory(selectedFactoryId == DiabloAuthoritativeGameHostAdapterFactory.NativeGeneratedId)];
    }

    /** Checkpoint Load uses its retained world. New Game imports the hero against its old manifest. */
    public static (ContentManifest World, ContentManifest? ImportedHero) SelectSessionContent(
        ContentManifest ordinary, string? questRoot, AuthoritativeQuestMode? questMode, string? savedWorldHash, string? importedHeroHash)
        => SelectSessionContent(ordinary, questRoot, questMode, savedWorldHash, importedHeroHash, out _);

    public static (ContentManifest World, ContentManifest? ImportedHero) SelectSessionContent(
        ContentManifest ordinary, string? questRoot, AuthoritativeQuestMode? questMode, string? savedWorldHash,
        string? importedHeroHash, out string? newCampaignHash)
    {
        var campaign = LoadCampaignContent(ordinary, questRoot, questMode, savedWorldHash);
        newCampaignHash = savedWorldHash is null && questMode is not null ? campaign?.Sha256 : null;
        var world = campaign is not null
            && (savedWorldHash is null && questMode is not null || savedWorldHash == campaign.Sha256)
            ? campaign : ordinary;
        if (importedHeroHash is null)
            return (world, null);
        if (importedHeroHash == ordinary.Sha256)
            return (world, ordinary);
        var hero = importedHeroHash == campaign?.Sha256 ? campaign
            : LoadCampaignContent(ordinary, questRoot, null, importedHeroHash);
        return (world, hero?.Sha256 == importedHeroHash ? hero : null);
    }

    /** Resolves the private campaign pack and the earlier manifest retained by a saved game. */
    public static ContentManifest? LoadCampaignContent(ContentManifest ordinaryContent,
        string? questRoot, AuthoritativeQuestMode? questMode, string? savedContentHash)
    {
        if (questRoot is null || questMode is null
            && (savedContentHash is null || savedContentHash == ordinaryContent.Sha256))
            return null;

        var questPack = ContentPackLoader.LoadManifestDirectory(questRoot);
        if (questPack.Id != AuthoritativeCathedralQuestPieces.PackId
            || questPack.Tables.Any(table => table.SourcePath is not (AuthoritativeCathedralQuestPieces.SpeechTable
                or NativeCampaignContent.HellSpeechTable)))
            throw new InvalidDataException("The Cathedral quest content must be the private setup pack.");
        var questContent = new ContentManifest(ordinaryContent.Id, ordinaryContent.Version, [.. ordinaryContent.Packs, questPack]);
        if (savedContentHash is not null && savedContentHash != questContent.Sha256)
            foreach (var earlierPack in NativeCampaignContent.RetainedQuestPacks(questPack)) {
                var retained = new ContentManifest(ordinaryContent.Id, ordinaryContent.Version,
                    [.. ordinaryContent.Packs, earlierPack]);
                if (retained.Sha256 == savedContentHash)
                    return retained;
            }
        return questContent;
    }

    public static AuthoritativeGameHostAdapterCatalog Create(
        string? selectedFactoryId = null)
    {
        return new AuthoritativeGameHostAdapterCatalog(CreateFactories(selectedFactoryId), selectedFactoryId);
    }
}
