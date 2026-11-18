using Devilution.Server.Commands;
using Devilution.Server.Replay;
using Devilution.Server.Stores;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Server.Tests;

/** Executes a replay against the checked-in base store catalog. */
public sealed partial class BaseContentReplayTests
{
    [Fact]
    public void MonkSearchAbilityUsesBaseContentAndMatchesNativeAdditiveTimeline()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-search-resolution.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingLevelId: initial.LevelId,
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingAbilitySpellId: initial.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingPlayerClasses: classes);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Accepted],
            result.Results.Select(command => command.Status));
        Assert.Equal(960, player.Mana);
        Assert.Empty(player.StatusEffects);
        Assert.True(
            fixture.Checkpoints
                .Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void TeleportUsesBaseContentAndMatchesNativeCrawlTimeline()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-teleport-resolution.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv(
            "class_animations.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "class_animations.tsv")),
            classes);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingObjects: [new AuthoritativeWorldObject(
                initial.ObjectEntityId,
                initial.ObjectId,
                initial.LevelId,
                initial.ObjectPositionX,
                initial.ObjectPositionY,
                questId: initial.ObjectQuestId)],
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingPlayerClasses: classes,
            startingPlayerAnimations: animations,
            useNativePlayerActionTiming: true);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        Assert.Equal(
            [1U, fixture.InitialState.SecondaryPlayer!.EntityId],
            result.FinalSnapshot.Players.Select(player => player.EntityId));
        var player = result.FinalSnapshot.Players[0];

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((9, 10), (player.PositionX, player.PositionY));
        Assert.Equal(1592, player.Mana);
        Assert.Equal(PlayerCombatMode.Stand, player.CombatMode);
        Assert.Null(player.CurrentAction);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.True(
            fixture.Checkpoints
                .Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void PhasingUsesBaseContentAndMatchesNativeRandomMovementTimeline()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-phasing-resolution.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv(
            "class_animations.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "class_animations.tsv")),
            classes);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingPlayerClasses: classes,
            startingPlayerAnimations: animations,
            useNativePlayerActionTiming: true,
            startingFacingDirection: initial.FacingDirection);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((24, 15), (player.PositionX, player.PositionY));
        Assert.Equal(9488, player.Mana);
        Assert.Equal(PlayerDirection.East, player.FacingDirection);
        Assert.Equal(PlayerCombatMode.Stand, player.CombatMode);
        Assert.Null(player.CurrentAction);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(0x955E76D9U, result.FinalSnapshot.RandomState);
        Assert.True(
            fixture.Checkpoints
                .Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void ResurrectionUsesBaseContentAndMatchesNativeMultiplayerTimeline()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-resurrection-resolution.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv(
            "class_animations.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "class_animations.tsv")),
            classes);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingPlayerClasses: classes,
            startingPlayerAnimations: animations,
            useNativePlayerActionTiming: true);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, 8U], result.FinalSnapshot.Players.Select(player => player.EntityId));
        var caster = result.FinalSnapshot.Players[0];
        var target = result.FinalSnapshot.Players[1];
        Assert.Equal(1720, caster.Mana);
        Assert.Equal(PlayerCombatMode.Stand, caster.CombatMode);
        Assert.Equal((640, 0), (target.Life, target.Mana));
        Assert.Equal((10, 10), (target.PositionX, target.PositionY));
        Assert.Equal(PlayerCombatMode.Stand, target.CombatMode);
        Assert.Null(target.CurrentAction);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.True(
            fixture.Checkpoints
                .Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void HealOtherUsesBaseContentAndMatchesNativeMultiplayerTimeline()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-heal-other-resolution.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv(
            "class_animations.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "class_animations.tsv")),
            classes);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingPlayerClasses: classes,
            startingPlayerAnimations: animations,
            useNativePlayerActionTiming: true,
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, 8U], result.FinalSnapshot.Players.Select(player => player.EntityId));
        var caster = result.FinalSnapshot.Players[0];
        var target = result.FinalSnapshot.Players[1];
        Assert.Equal((1000, 2552), (caster.Life, caster.Mana));
        Assert.Equal(8488, target.Life);
        Assert.Equal(PlayerCombatMode.Stand, caster.CombatMode);
        Assert.Null(caster.CurrentAction);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(0xCB5679F1U, result.FinalSnapshot.RandomState);
        Assert.True(
            fixture.Checkpoints
                .Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void PortalUseCreatesOneTickNewLevelBarrier()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-player-level-transition.json")));
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv(
            "class_animations.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "class_animations.tsv")),
            classes);

        StoreSimulationExecutor CreateExecutor()
        {
            return new StoreSimulationExecutor(
                new StoreCatalog(),
                fixture.InitialState.Gold,
                fixture.InitialState.Experience,
                fixture.InitialState.Life,
                fixture.InitialState.Mana,
                startingManaMaximum: fixture.InitialState.ManaMaximum,
                startingPositionX: fixture.InitialState.PositionX,
                startingPositionY: fixture.InitialState.PositionY,
                startingLifeMaximum: fixture.InitialState.Life,
                startingCharacterLevel: fixture.InitialState.CharacterLevel,
                startingLevelId: fixture.InitialState.LevelId,
                startingPortals: [new AuthoritativePortal(5, 1, 0, 0, 2, 3, 4)],
                startingCharacterClassId: checked((uint)fixture.InitialState.CharacterClass),
                startingRandomSeed: checked((uint)fixture.RngSeed),
                startingPlayerClasses: classes,
                startingPlayerAnimations: animations,
                useNativePlayerActionTiming: true);
        }

        var probeExecutor = CreateExecutor();
        var probeServer = new AuthoritativeCommandServer(probeExecutor);
        var portalResult = probeServer.Process(
            fixture.InitialState.Player,
            new Command {
                ClientSequence = 1,
                RequestedTick = 1,
                UsePortalRequested = new UsePortalRequested { PortalId = 5 },
            },
            1);
        Assert.Equal(CommandStatus.Accepted, portalResult.Status);
        probeServer.AdvanceTo(1);
        var transition = Assert.Single(
            probeExecutor.CreateSnapshot(fixture.InitialState.Player, 1, 1).Players);
        Assert.Equal((2U, 3, 4), (
            transition.LevelId,
            transition.PositionX,
            transition.PositionY));
        Assert.Equal(PlayerCombatMode.NewLevel, transition.CombatMode);
        Assert.Equal(2UL, transition.CombatModeEndTick);
        Assert.Equal(
            PlayerActionKind.LevelTransition,
            transition.CurrentAction!.Kind);
        Assert.True(transition.CurrentAction.EffectApplied);
        Assert.Equal(5U, transition.CurrentAction.TargetEntityId);

        var executor = CreateExecutor();
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal((2U, 3, 4), (
            player.LevelId,
            player.PositionX,
            player.PositionY));
        Assert.Equal(PlayerCombatMode.Stand, player.CombatMode);
        Assert.Equal(0UL, player.CombatModeEndTick);
        Assert.Null(player.CurrentAction);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    private static ReplayExecutionResult ExecuteRangedClassFixture(
        ReplayFixture fixture,
        string contentRoot)
    {
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        return ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static void AssertUsesBaseContentManifest(
        ReplayFixture fixture,
        string contentRoot)
    {
        var identity = Assert.IsType<ReplayContentManifest>(fixture.ContentManifest);
        var manifest = new ContentManifest(
            identity.Id,
            identity.Version,
            [ContentPackLoader.LoadDirectory(
                identity.Id,
                identity.Version,
                contentRoot)]);
        Assert.True(
            string.Equals(manifest.Sha256, identity.Sha256, StringComparison.Ordinal),
            $"Expected base content manifest {manifest.Sha256}, fixture contains {identity.Sha256}.");
    }

    private static void AssertUsesContentManifest(
        ReplayFixture fixture,
        ContentManifest manifest)
    {
        var identity = Assert.IsType<ReplayContentManifest>(fixture.ContentManifest);
        Assert.Equal(manifest.Id, identity.Id);
        Assert.Equal(manifest.Version, identity.Version);
        Assert.True(
            string.Equals(manifest.Sha256, identity.Sha256, StringComparison.Ordinal),
            $"Expected content manifest {manifest.Sha256}, fixture contains {identity.Sha256}.");
    }

    private static string FindRepositoryRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("GODEVILUTION_REPOSITORY_ROOT");
        var searchRoots = string.IsNullOrWhiteSpace(configuredRoot)
            ? new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }
            : new[] { configuredRoot!, Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (var start in searchRoots) {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent) {
                if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                    return directory.FullName;
            }
        }
        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
