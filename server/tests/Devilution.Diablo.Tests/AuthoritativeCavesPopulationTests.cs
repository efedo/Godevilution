using Devilution.Domain;
using Devilution.Data;
using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesPopulationTests
{
    private static readonly Lazy<AuthoritativeCavesPopulationMetadata> Inputs = new(() =>
        CavesMetadataTestFixture.Load(CavesMetadataTestFixture.CreateTables(population: true)));
    internal static AuthoritativeCavesPopulationMetadata Metadata => Inputs.Value;

    [Theory]
    [InlineData(9, 262005438U)] [InlineData(10, 1630062353U)]
    [InlineData(11, 384626536U)] [InlineData(12, 2104541047U)]
    [Trait("Category", "Slow")]
    public void NativePhasesPopulateAllCavesDepthsWithoutEnablingRoutes(int depth, uint seed)
    {
        var result = AuthoritativeCavesPopulationGenerator.Generate(Metadata, depth, seed, 0x13579BDF,
            new(11776, 1664, 10, 10, new(30, 31), true));
        Assert.False(NativeDungeonFamilies.Caves.Available);
        Assert.Equal(8, NativeDungeonFamilies.MaximumAvailableDepth);
        Assert.InRange(result.Bestiary.Entries.Count, 2, 24);
        Assert.InRange(result.State.ActiveMonsterCount, 5, 200);
        Assert.InRange(result.State.ActiveObjectCount, 1, 127);
        Assert.InRange(result.InitialItems.ActiveItemCount, 3, 5);
        Assert.DoesNotContain(result.Themes.Themes, t => t.ThemeType is 1 or 3 or 5 or 12);
        Assert.All(result.State.ActiveObjectIds.Take(result.State.ActiveObjectCount), slot => {
            var raw = result.State.ObjectSlots[slot];
            Assert.Equal(raw.Type is 74 or 75, raw.DoorFlag);
            if (raw.Type is >= 68 and <= 70) Assert.InRange(raw.Var4, 0, 2);
        });
        Assert.Equal(depth == 9 ? 3 : 2, result.Geometry.Triggers.Count);
        Assert.Equal(depth == 12 ? 1 : 0, result.Objects.Objects.Count(o => o.Type == 86));
        var ready = AuthoritativeCavesPopulationGenerator.Prepare(result,
            new(0, false, false, false, 11776, new(0, 0), new(0, 0), true));
        Assert.Equal(result.FinalRandomState, ready.FinalRandomState);
        Assert.Equal(result.State.ActiveObjectCount, ready.State.ActiveObjectCount);
        Assert.Equal(1600, ready.AutomapExploration.Count);
    }
    [Theory] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    [Trait("Category", "Slow")]
    public void GeneratedCavesUsesTheProductionFamilyOwnerAndDoorRegistry(int depth)
        => CheckBoundFloor(Metadata, depth, 2588);

    [Theory(Explicit = true)] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    [Trait("Category", "Slow")]
    public void StockArchiveCompiledInputsPopulateAndRestoreWithoutOpeningAnArchive(int depth)
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CAVES_POPULATION_METADATA_DIRECTORY")
            ?? throw new InvalidDataException("Select the compiled private Caves metadata sidecar.");
        var metadata = AuthoritativeCavesPopulationMetadata.FromProfileSidecar(ContentPackLoader.LoadManifestDirectory(path));
        CheckBoundFloor(metadata, depth, 2588);
    }

    [Fact] [Trait("Category", "Slow")]
    public void GeneratedNovaChestOpensThroughOwnedLootAndRealObjectCommand()
        => CheckBoundFloor(Metadata, 9, 1, openNova: true);

    [Theory] [InlineData(10, 1630062353U, 64)] [InlineData(12, 2U, 74)] [InlineData(12, 2104541047U, 74)]
    [Trait("Category", "Slow")]
    public void NativeUniqueGargoylesRetainTheirFrozenPhaseAndLeashedPack(int depth, uint seed, int unique)
        => CheckBoundFloor(Metadata, depth, seed, expectedUnique: unique);

    private static void CheckBoundFloor(AuthoritativeCavesPopulationMetadata metadata, int depth, uint seed,
        bool openNova = false, int? expectedUnique = null)
    {
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "server/content/base"));
        var activation = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var itemContent = NativeShrineTestFixture.CreateProductionItemContent(true);
        var template = activation.PlayerLoadouts.CreateTemplate("caves-test", 0, null, null, null, 1, 57, 40);
        var characterTable = TsvTable.Parse(AuthoritativeCathedralNativeCharacterStart.TableName,
            "class_id\tclass_symbol\thero_base_life_maximum\thero_base_mana_maximum\thero_light_radius\thero_idle_frames\n"
            + $"0\twarrior\t{template.BaseLifeMaximum}\t{template.BaseManaMaximum}\t{template.CreatePlayer().LightRadius}\t10\n");
        var character = AuthoritativeCathedralNativeCharacterStart.Resolve(characterTable, activation.PlayerClasses,
            activation.PlayerAnimations, activation.PlayerLoadouts);
        var runtime = AuthoritativeCathedralMonsterRuntimeCatalog.LoadTable(TsvTable.Parse(AuthoritativeCathedralMonsterRuntimeCatalog.TableName,
            File.ReadAllText(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "test/fixtures/native-open-metadata", AuthoritativeCathedralMonsterRuntimeCatalog.TableName))));
        var pipeline = AuthoritativeCavesNativePopulationBuilder.CreatePipeline(metadata, seed, 0x13579BDF,
            character, runtime, activation.PlayerClasses, activation.TrustedOptions!.MonsterTypes!, itemContent.Items,
            activation.Simulation.Spells!, [], itemContent.Sidecars);
        Assert.Equal(NativeDungeonFamilies.Caves, pipeline.Descriptor);
        var hero = character.Hero;
        var build = pipeline.Build(new((uint)depth, hero, [], new('A', 64)) { CurrentLifeQ6 = hero.MaximumLifeBase });
        var world = DiabloWorldState.CreateNativeDungeonFloor(build, itemContent.Items, activation.Simulation.Spells!, activation.MonsterMissiles!);
        Assert.Equal(AuthoritativeNativePopulationFamily.Caves, build.Owner.Family);
        Assert.Equal(build.Objects.Count, world.Objects.Count);
        Assert.NotEmpty(world.CombatTargets);
        if (expectedUnique is { } unique) {
            var target = Assert.Single(world.CombatTargets.Values, t => t.NativeInitialization!.Binding.NativeUniqueId == unique);
            var phase = Assert.Single(world.CaptureNativeMonsterPhases(), p => p.EntityId == target.EntityId);
            Assert.Equal(AuthoritativeNativeMonsterPhaseState.Frozen, phase.State);
            Assert.Equal(7, target.NativeInitialization!.InitialState.Mode);
            Assert.Equal(12, target.NativeInitialization.InitialState.Ai);
            Assert.Contains(world.CombatTargets.Values, t => t.LeaderEntityId == target.EntityId);
        }
        Assert.NotNull(world.CaptureCathedralItems());
        build.Owner.ValidateWorld(world);
        var floor = Assert.Single(world.CaptureNativeCatacombsDoorStates());
        Assert.All(floor.Doors, d => Assert.Contains(d.NativeObjectId, new uint[] { 74, 75 }));
        Assert.NotEmpty(floor.Doors);
        foreach (var door in floor.Doors.GroupBy(d => d.Kind).Select(g => g.First())) {
            var special = floor.EffectiveGeometry.NativeSpecialLayer.ToArray();
            special[door.PositionY * 112 + door.PositionX] = 11;
            var decorated = AuthoritativeCathedralDoors.CopyLevel(floor.EffectiveGeometry, special: special);
            var doorCatalog = AuthoritativeCatacombsDoorCatalog.LoadCaves(metadata);
            var nativeOpen = AuthoritativeCatacombsDoors.Operate(decorated, (uint)depth, doorCatalog, door, false);
            Assert.Equal((ushort)11, nativeOpen.Level.NativeSpecialLayer[door.PositionY * 112 + door.PositionX]);
            var nativeClose = AuthoritativeCatacombsDoors.Operate(nativeOpen.Level, (uint)depth, doorCatalog, nativeOpen.Door, false);
            Assert.Equal(special, nativeClose.Level.NativeSpecialLayer);
            var opener = template.CreatePlayer(); opener.EntityId = 0xF1000002;
            opener.LevelId = (uint)depth; opener.PositionX = door.PositionX + 1; opener.PositionY = door.PositionY;
            var commands = new DiabloWorldCommandProcessor(world, items: itemContent.Items, spells: activation.Simulation.Spells!);
            var operated = commands.Execute(opener, new DiabloOperateObjectIntent(door.EntityId), 0, [opener]);
            Assert.True(operated.Succeeded, operated.Failure.ToString());
            Assert.True(world.TryGetNativeCatacombsDoorState(door.EntityId, out var opened));
            Assert.Equal(AuthoritativeCatacombsDoorStatus.Open, opened.Status);
            Assert.Equal(door.AnimationFrame + 2, opened.AnimationFrame);
            var geometry = Assert.Single(world.CaptureNativeCatacombsDoorStates()).EffectiveGeometry;
            var cell = door.PositionY * 112 + door.PositionX;
            Assert.Equal(door.NativeObjectId == 74 ? 537 : 540, geometry.NativePieceLayer[cell]);
            Assert.Equal((ushort)0, geometry.NativeSpecialLayer[cell]);
            var player = template.CreatePlayer(); player.EntityId = 0xF1000001;
            player.LevelId = (uint)depth; player.PositionX = door.PositionX; player.PositionY = door.PositionY;
            Assert.True(world.TryOperateNativeCatacombsDoor(door.EntityId, [player]));
            Assert.True(world.TryGetNativeCatacombsDoorState(door.EntityId, out var blocked));
            Assert.Equal(AuthoritativeCatacombsDoorStatus.Blocked, blocked.Status);
            Assert.Equal(opened.AnimationFrame, blocked.AnimationFrame);
            Assert.True(world.TryOperateNativeCatacombsDoor(door.EntityId, []));
            Assert.True(world.TryGetNativeCatacombsDoorState(door.EntityId, out var closed));
            Assert.Equal(AuthoritativeCatacombsDoorStatus.Closed, closed.Status);
            Assert.Equal(door.AnimationFrame, closed.AnimationFrame);
            Assert.True(world.TryOperateNativeCatacombsDoor(door.EntityId, []));
        }
        // The existing item checkpoint retains the complete native pools, RNG and floor geometry identity.
        var saved = world.CaptureCathedralItems()!;
        var encoded = JsonSerializer.SerializeToUtf8Bytes(saved);
        var checkpoint = JsonSerializer.Deserialize<DiabloCathedralItemCheckpoint>(encoded)!;
        var restoredItems = new AuthoritativeCathedralItemRuntime(build.Items, checkpoint, null,
            new Dictionary<uint, AuthoritativeNativeDungeonFamilyContext> { [(uint)depth] = build.Owner.ItemFamilyContext });
        Assert.Equal(encoded, JsonSerializer.SerializeToUtf8Bytes(restoredItems.CaptureCheckpoint()));
        var savedDoors = JsonSerializer.Deserialize<AuthoritativeCatacombsDoorState[]>(JsonSerializer.SerializeToUtf8Bytes(
            Assert.Single(world.CaptureNativeCatacombsDoorStates()).Doors))!;
        var freshBuild = pipeline.Build(new((uint)depth, hero, [], new('A', 64)) { CurrentLifeQ6 = hero.MaximumLifeBase });
        var restoredWorld = DiabloWorldState.CreateNativeDungeonFloor(freshBuild, itemContent.Items, activation.Simulation.Spells!,
            activation.MonsterMissiles!, savedDoors: savedDoors, savedItems: checkpoint);
        Assert.Equal(savedDoors, Assert.Single(restoredWorld.CaptureNativeCatacombsDoorStates()).Doors);
        Assert.Equal(world.Objects.Values.Select(DiabloSimulation.CaptureObject), restoredWorld.Objects.Values.Select(DiabloSimulation.CaptureObject));
        Assert.Equal(encoded, JsonSerializer.SerializeToUtf8Bytes(restoredWorld.CaptureCathedralItems()));
        freshBuild.Owner.ValidateWorld(restoredWorld);
        Console.WriteLine($"Caves L{depth}: {world.CombatTargets.Count} live monsters, {world.Objects.Count} objects, {savedDoors.Length} doors, {world.WorldItems.Count} items; AI="
            + string.Join(",", world.CombatTargets.Values.GroupBy(m => m.NativeAi).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
        if (openNova) {
            var chest = restoredWorld.Objects.Values.First(o => freshBuild.Owner.TryGetNativeChestFacts(o, out var facts)
                && o.NativeObjectId is >= 68 and <= 70 && facts!.Var4 == 2);
            var player = template.CreatePlayer(); player.EntityId = 0xF1000001;
            player.LevelId = (uint)depth; player.PositionX = chest.PositionX + 1; player.PositionY = chest.PositionY;
            var random = new DeterministicLegacyRandom(1234);
            var rules = new DiabloWorldCommandProcessor(restoredWorld, random: random,
                items: itemContent.Items, spells: activation.Simulation.Spells!);
            var opened = rules.Execute(player, new DiabloOperateObjectIntent(chest.EntityId), 0, [player]);
            Assert.True(opened.Succeeded, opened.Failure.ToString());
            Assert.True(chest.Activated); Assert.False(chest.TrapArmed);
            var controller = Assert.Single(restoredWorld.Projectiles.Values);
            Assert.Equal(42, controller.NativeTrapArrow!.MissileTypeId);
            controller.NativeTrapArrow.ValidateShape(AuthoritativeCavesTrapNovaTests.Capture(controller));
            Assert.Equal((uint)depth, restoredWorld.RequireNativeTrapMissileOwner(controller));
            var missiles = new DiabloCombatCommandProcessor(restoredWorld, activation.Simulation.Spells!, new(10, 1, 100), random);
            missiles.ProcessTrapNova(controller);
            Assert.Equal(36, restoredWorld.Projectiles.Count);
            for (ulong tick = 1; tick <= 4; tick++) foreach (var ball in restoredWorld.Projectiles.Values.ToArray()) {
                Assert.Equal((uint)depth, restoredWorld.RequireNativeTrapMissileOwner(ball));
                missiles.ProcessObjectTrapMissile(tick, ball, depth, [player], []);
                if (restoredWorld.Projectiles.ContainsKey(ball.EntityId))
                    ball.NativeTrapArrow!.ValidateShape(AuthoritativeCavesTrapNovaTests.Capture(ball));
            }
            Assert.False(restoredWorld.CanOperateNativeChest(chest));
        }
        Assert.False(NativeDungeonFamilies.IsAvailable(depth));
    }
}
