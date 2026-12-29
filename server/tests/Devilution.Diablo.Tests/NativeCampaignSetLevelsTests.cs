using System.Buffers.Binary;
using System.Reflection;
using Devilution.Engine;
using Devilution.Data;
using Devilution.Domain;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Godevilution.Tools.Archive;
using Xunit;
using static Devilution.Diablo.Tests.NativeCampaignCatacombsTests;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignSetLevelsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void EnterResumeResolveAndReturnToTheNativeParentTile(int id)
    {
        using var fixture = new FloorAssetFixture();
        WriteSetLevelAssets(fixture.ProfileDirectory);
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0);
        var run = Start(content, combatHero: true);
        var sim = run.Simulation;
        var world = sim.WorldState;
        var player = run.Player;
        var rule = NativeSetLevelRule.Rules.Single(value => value.Id == id);
        for (uint depth = 2; depth <= rule.ParentDepth; depth++) Stair(sim, player, depth);
        if (id == 2)
            Operate(sim, player, Assert.Single(world.Objects.Values, value => value.NativeObjectId == 41), 1);
        var route = world.World!.WarpTargets.Single(value => value.TargetLevelId == rule.LevelId);
        Stair(sim, player, rule.LevelId);
        Assert.Equal(rule.Entry, new AuthoritativeCathedralPoint(player.PositionX, player.PositionY));
        Assert.Equal((uint?)rule.RenderDepth, world.FindLevelGeometry(rule.LevelId)!.NativeRenderDepth);
        NativeCampaignCathedralTests.ValidatePublication(sim, player, run.Runtime.LastAdvancedTick);

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(sim.CaptureCohortState(run.Runtime));
        var resumed = Activate(content, 0, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(bytes));
        sim = resumed.Simulation;
        var runtime = resumed.CreateRuntime();
        player = runtime.Read("catacombs-quests", value => value);
        world = sim.WorldState;
        Assert.Equal(bytes, codec.Serialize(sim.CaptureCohortState(runtime)));
        Assert.Equal(rule.LevelId, player.LevelId);
        var tick = runtime.LastAdvancedTick;
        uint? ordinaryDropSeed = null;

        if (id == 1) {
            var leoric = Assert.Single(world.CombatTargets.Values, monster => monster.LevelId == rule.LevelId
                && monster.NativeInitialization?.Binding.NativeUniqueId == 1);
            Assert.True(world.Quests[3013].Active);
            // monsters.cpp PlaceQuestMonsters places the tomb's king with a pack size of zero.
            Assert.Single(world.CombatTargets.Values, monster => monster.LevelId == rule.LevelId
                && monster.NativeInitialization?.Binding.NativeTypeId == 50);
            var hidden = Assert.Single(world.CombatTargets.Values,
                actor => actor.LevelId == rule.LevelId && (actor.PositionX, actor.PositionY) == (56, 30));
            var hiddenChest = Assert.Single(world.Objects.Values, value => value.LevelId == rule.LevelId
                && (value.PositionX, value.PositionY) == (56, 31) && value.NativeObjectId == 5);
            Assert.False(world.IsWalkable(rule.LevelId, hidden.PositionX, hidden.PositionY));
            Assert.False(world.IsWalkable(rule.LevelId, hiddenChest.PositionX, hiddenChest.PositionY));
            Operate(sim, player, Assert.Single(world.Objects.Values,
                value => value.LevelId == rule.LevelId && value.NativeObjectId == 4), tick);
            Assert.True(world.IsWalkable(rule.LevelId, hidden.PositionX, hidden.PositionY));
            Assert.True(world.IsWalkable(rule.LevelId, hiddenChest.PositionX, hiddenChest.PositionY));
            // Isolate Leoric's AI tick from the placed pack's rolls and tile reservations.
            var pack = world.CombatTargets.Values.Where(value => value.LevelId == rule.LevelId && value != leoric).ToArray();
            foreach (var member in pack) member.IsPetrified = true;
            leoric.ApplyKnockback(73, 45);
            player.PositionX = 76;
            player.PositionY = 45;
            Assert.False(world.IsOccupied(rule.LevelId, 74, 45, [player]));
            var random = new DiabloRandom(0);
            Assert.InRange(random.GenerateRnd(100), 0, 34);
            Assert.False(random.FlipCoin(4));
            leoric.RestoreActiveForTicks(200);
            leoric.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { LastSeenEnemy = new(player.PositionX, player.PositionY) });
            var rng = (DeterministicLegacyRandom)typeof(DiabloSimulation).GetField("random",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sim)!;
            rng.Restore(0);
            runtime.AdvanceTo(++tick);
            foreach (var member in pack) member.IsPetrified = false;
            var summoned = Assert.Single(world.CombatTargets.Values, value => value.LevelId == rule.LevelId
                && value != leoric && !pack.Contains(value));
            Assert.Equal((74, 45), (summoned.PositionX, summoned.PositionY));
            Assert.True(summoned.NativeMeleeCursor is { SpecialStand: true });
            Assert.True(leoric.NativeMeleeCursor is { SpecialStand: true });
            NativeCampaignCathedralTests.ValidatePublication(sim, player, tick);
            var summoning = codec.Serialize(sim.CaptureCohortState(runtime));
            var cold = Activate(content, 0, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(summoning));
            Assert.Equal(summoning, codec.Serialize(cold.Simulation.CaptureCohortState(cold.CreateRuntime())));
            // Older saves still hold eight ordinary type 50 copies; killing one must neither fail nor drop a crown.
            var copyData = summoned.NativeInitialization!;
            var initialization = typeof(AuthoritativeCombatTarget).GetProperty(nameof(AuthoritativeCombatTarget.NativeInitialization))!;
            initialization.SetValue(summoned, copyData with { Binding = copyData.Binding with { NativeTypeId = 50 } });
            Assert.Empty(world.PrepareSetLevelDeath(world.NativeSetLevel(rule.LevelId)!, summoned, [player],
                new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum), false).Drops);
            initialization.SetValue(summoned, copyData);
            NativeCampaignCathedralTests.Defeat(sim, runtime, player, leoric, ref tick);
            Assert.True(world.Quests[3013].Completed);
            var crown = Assert.Single(world.WorldItems.Values, value => value.LevelId == rule.LevelId
                && value.State.ItemIndex == AuthoritativeCathedralQuestItems.Crown);
            Assert.Equal(1, crown.State.UniqueId);
            Assert.True(crown.State.NativeCursorGraphic.HasValue);
        } else if (id == 2) {
            var levers = world.Objects.Values.Where(value => value.LevelId == rule.LevelId && value.NativeObjectId == 28).ToArray();
            Assert.Equal(2, levers.Length);
            var before = world.FindLevelGeometry(rule.LevelId)!.NativePieceLayer.ToArray();
            Operate(sim, player, levers[0], tick);
            var changed = world.FindLevelGeometry(rule.LevelId)!.NativePieceLayer.ToArray();
            Assert.NotEqual(before, changed);
            Operate(sim, player, levers[1], tick);
            Assert.NotEqual(changed, world.FindLevelGeometry(rule.LevelId)!.NativePieceLayer.ToArray());
            var book = Assert.Single(world.Objects.Values, value => value.LevelId == rule.LevelId && value.NativeObjectId == 25);
            Operate(sim, player, book, tick);
            Assert.True(world.Quests[3015].Completed);
            Assert.Contains(player.MemorizedSpells, spell => spell.SpellId == 7 && spell.Level == 1);
            Assert.Contains(world.Projectiles.Values, value => value.LevelId == rule.LevelId && value.SpellId == 7);
            var chest = Assert.Single(world.Objects.Values, value => value.LevelId == rule.LevelId && value.NativeObjectId == 5);
            Operate(sim, player, chest, tick);
            Assert.Contains(world.WorldItems.Values, value => value.LevelId == rule.LevelId && value.State.NativeCursorGraphic.HasValue);
        } else {
            Assert.Equal(1U, world.FindLevelGeometry(rule.LevelId)!.NativePaletteVariant);
            var enemy = Assert.Single(world.CombatTargets.Values, value => value.LevelId == rule.LevelId);
            var rules = world.NativeItemRuntime!.Profile.ItemCatalog.Rules;
            enemy.MonsterItemSeed = Enumerable.Range(0, 100).Select(seed => (uint)seed).First(seed => {
                var drops = new DiabloRandom(seed);
                return drops.GenerateRnd(100) < 100 - rules.NoDropPercent
                    && drops.GenerateRnd(100) < rules.GoldPercent;
            });
            NativeCampaignCathedralTests.Defeat(sim, runtime, player, enemy, ref tick);
            var ordinaryDrop = Assert.Single(world.WorldItems.Values, item => item.LevelId == rule.LevelId);
            Assert.Equal(0, ordinaryDrop.State.ItemIndex);
            Assert.True(ordinaryDrop.State.NativeCursorGraphic.HasValue);
            ordinaryDropSeed = ordinaryDrop.ItemSeed;
            runtime.AdvanceTo(++tick);
            Assert.True(world.Quests[AuthoritativeNativeCampaign.PoisonedWater].Completed);
            Assert.Equal(2U, world.FindLevelGeometry(rule.LevelId)!.NativePaletteVariant);
            Assert.Contains(AuthoritativeNativeTownMutation.CleanFountain, world.CaptureNativeTown()!.Mutations);
        }

        var finished = codec.Serialize(sim.CaptureCohortState(runtime));
        var coldFinish = Activate(content, 0, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(finished));
        var coldRuntime = coldFinish.CreateRuntime();
        Assert.Equal(finished, codec.Serialize(coldFinish.Simulation.CaptureCohortState(coldRuntime)));
        // The map is not saved: it is rebuilt from the operated levers, doors and quest.
        var liveMap = world.FindLevelGeometry(rule.LevelId)!;
        var coldMap = coldFinish.Simulation.WorldState.FindLevelGeometry(rule.LevelId)!;
        Assert.Equal(liveMap.NativePieceLayer, coldMap.NativePieceLayer);
        Assert.Equal(liveMap.NativeSpecialLayer, coldMap.NativeSpecialLayer);
        Assert.Equal(liveMap.NativePaletteVariant, coldMap.NativePaletteVariant);
        var coldHero = coldRuntime.Read("catacombs-quests", value => value);
        Assert.Equal((player.LevelId, player.PositionX, player.PositionY), (coldHero.LevelId, coldHero.PositionX, coldHero.PositionY));
        if (ordinaryDropSeed is { } retainedSeed)
            Assert.Contains(coldFinish.Simulation.WorldState.WorldItems.Values,
                item => item.LevelId == rule.LevelId && item.ItemSeed == retainedSeed && item.State.ItemIndex == 0);
        NativeCampaignCathedralTests.ValidatePublication(sim, player, tick);
        if (id == 1) {
            var crown = Assert.Single(world.WorldItems.Values, item => item.LevelId == rule.LevelId
                && item.State.ItemIndex == AuthoritativeCathedralQuestItems.Crown);
            player.PositionX = crown.PositionX;
            player.PositionY = crown.PositionY;
            Assert.True(sim.Execute(player, new DiabloPickupWorldItemIntent(crown.EntityId), tick, [player]).Succeeded);
            var fresh = Start(content, mode: null, startingInTown: true);
            fresh.Simulation.RestoreNewGameHero(fresh.Player, sim.CapturePlayerState(player));
            Stair(fresh.Simulation, fresh.Player, 1);
            Stair(fresh.Simulation, fresh.Player, 2);
            var carried = Assert.Single(fresh.Player.Inventory, item => item.ItemSeed == crown.ItemSeed
                && item.State.ItemIndex == AuthoritativeCathedralQuestItems.Crown);
            Assert.Equal((crown.State.StableItemId, crown.State.UniqueId, crown.State.Flags, crown.State.ArmorClass),
                (carried.State.StableItemId, carried.State.UniqueId, carried.State.Flags, carried.State.ArmorClass));
        }
        Stair(sim, player, rule.ParentDepth);
        Assert.Equal((route.TriggerX + rule.ReturnOffset.X, route.TriggerY + rule.ReturnOffset.Y), (player.PositionX, player.PositionY));
        if (id != 4) return;
        Stair(sim, player, 1);
        Stair(sim, player, 0);
        var pepin = world.NativeTownCatalog!.Roster.Residents.Single(value => value.TownerId == 1);
        player.PositionX = pepin.PositionX - 1;
        player.PositionY = pepin.PositionY;
        player.CurrentAction = null;
        player.CombatMode = DiabloPlayerCombatMode.Stand;
        player.CombatModeEndTick = 0;
        var reward = sim.Execute(player, new DiabloTalkToTownerIntent(1), tick, [player]).Events;
        Assert.Contains(reward, value => value.MessageId == 41 && value.QuestId == AuthoritativeNativeCampaign.PoisonedWater);
        // towners.cpp TalkToHealer: InitQTextMsg(TEXT_POISON5) shows the native line, not a numeric placeholder.
        var published = Assert.Single(DiabloProtocolMapper.ToProtocolEventBatch(reward, player.EntityId, tick,
            sim.DialogueMessages)!.Events, value => value.Dialogue?.MessageId == 41).Dialogue;
        Assert.True(sim.DialogueMessages!.TryGet(41, out var poison));
        Assert.Equal("TEXT_POISON5", poison.Symbol);
        Assert.StartsWith("What's that you say - the mere presence of the demons", published.Text, StringComparison.Ordinal);
        Assert.Single(world.WorldItems.Values, value => value.LevelId == 0 && value.State.ItemIndex == 11);
        _ = sim.Execute(player, new DiabloTalkToTownerIntent(1), tick, [player]);
        Assert.Single(world.WorldItems.Values, value => value.LevelId == 0 && value.State.ItemIndex == 11);
    }

    [Fact]
    public void APreSetLevelCampaignResumesUnchangedWithNewSetupAssets()
    {
        using var fixture = new FloorAssetFixture();
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0);
        var run = Start(content);
        Stair(run.Simulation, run.Player, 2);
        var codec = new DiabloCohortCodec();
        var before = codec.Serialize(run.Simulation.CaptureCohortState(run.Runtime));

        WriteSetLevelAssets(fixture.ProfileDirectory);
        var current = Activate(content, 0, NativeQuestMode.Full);
        Assert.Contains(current.Simulation.WorldState.World!.WarpTargets, warp =>
            warp.TargetLevelId == NativeSetLevelPresentation.PoisonedWaterLevelId);
        var resumed = current.CohortCandidateFactory!(codec.Deserialize(before));
        Assert.Equal(before, codec.Serialize(resumed.Simulation.CaptureCohortState(resumed.CreateRuntime())));
        Assert.DoesNotContain(resumed.Simulation.WorldState.World!.WarpTargets,
            warp => NativeSetLevelPresentation.IsSetLevel(warp.TargetLevelId));
    }

    [Fact]
    public void MultiplayerLeoricUsesTheNativeLevelThreeEncounter()
    {
        using var fixture = new FloorAssetFixture();
        WriteSetLevelAssets(fixture.ProfileDirectory);
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0);
        var multiplayer = DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap
            .ActivateNativeTownClass(content, 0, 0, DiabloGameMode.Multiplayer, NativeQuestMode.Multiplayer);
        var run = Start(content, activation: multiplayer);
        Stair(run.Simulation, run.Player, 2);
        Stair(run.Simulation, run.Player, 3);
        var world = run.Simulation.WorldState;
        var king = Assert.Single(world.CombatTargets.Values, value => value.LevelId == 3
            && value.NativeInitialization?.Binding is { NativeTypeId: 50, NativeUniqueId: 1 });
        Assert.Equal("SkeletonKing", king.NativeAi);
        Assert.DoesNotContain(world.World!.WarpTargets, warp => warp.TargetLevelId == NativeSetLevelRule.Rules[0].LevelId);
        NativeCampaignCathedralTests.ValidatePublication(run.Simulation, run.Player, run.Runtime.LastAdvancedTick);
    }

    [Fact(Explicit = true)]
    public void SetMapImportsAcceptStockArchiveGeometryAndPlacements()
    {
        var file = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_SOURCE_ARCHIVE");
        Assert.False(string.IsNullOrWhiteSpace(file), "Set GODEVILUTION_NATIVE_SOURCE_ARCHIVE to DIABDAT.MPQ.");
        using var archive = MpqArchive.Open(file);
        var source = new NativeArchiveSource(archive, Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "assets"));
        using var fixture = new FloorAssetFixture();
        var directory = Directory.CreateDirectory(Path.Combine(fixture.ProfileDirectory, AuthoritativeSetLevelAssets.DirectoryName)).FullName;
        foreach (var path in AuthoritativeSetLevelAssets.Paths)
            File.WriteAllBytes(Path.Combine(directory, Path.GetFileName(path)), source.ReadBounded(path, 65_536, "Quest set-level input"));
        var assets = AuthoritativeSetLevelAssets.LoadDirectory(directory);
        Assert.Contains((50, 1), assets.MonsterArt());
        Assert.All(NativeSetLevelRule.Rules, rule => {
            var map = assets.Load(rule, 123);
            Assert.NotEmpty(map.Monsters);
            Assert.True(map.Geometry.IsWalkable(rule.Entry.X, rule.Entry.Y));
            Assert.True(map.Geometry.IsWalkable(rule.Exit.X, rule.Exit.Y));
            Assert.All(map.Links().SelectMany(link => link.Triggers),
                trigger => Assert.Contains(map.Objects, row => row.Tile.X == trigger.X && row.Tile.Y == trigger.Y));
        });
        var run = Start(fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0),
            combatHero: true, startingInTown: true);
        var world = run.Simulation.WorldState;
        foreach (var rule in NativeSetLevelRule.Rules.OrderBy(value => value.ParentDepth)) {
            Assert.NotNull(world.NativeSetLevel(rule.LevelId));
            Assert.Contains(world.CombatTargets.Values, actor => actor.LevelId == rule.LevelId);
            while (run.Player.LevelId < rule.ParentDepth)
                Stair(run.Simulation, run.Player, run.Player.LevelId + 1);
            if (rule.Id == 2)
                Operate(run.Simulation, run.Player, Assert.Single(world.Objects.Values,
                    value => value.LevelId == rule.ParentDepth && value.NativeObjectId == 41), run.Runtime.LastAdvancedTick);
            var route = world.World!.WarpTargets.Single(warp => warp.WarpId == rule.EnterWarpId);
            Stair(run.Simulation, run.Player, rule.LevelId);
            Assert.Equal((rule.Entry.X, rule.Entry.Y), (run.Player.PositionX, run.Player.PositionY));
            NativeCampaignCathedralTests.ValidatePublication(run.Simulation, run.Player, run.Runtime.LastAdvancedTick);
            if (rule.Id == 1) VerifyLeoricGate(run.Simulation, run.Player, run.Runtime.LastAdvancedTick);
            Stair(run.Simulation, run.Player, rule.ParentDepth);
            Assert.Equal((route.TriggerX + rule.ReturnOffset.X, route.TriggerY + rule.ReturnOffset.Y),
                (run.Player.PositionX, run.Player.PositionY));
        }
    }

    /** Stock sklkng2.dun seals the entrance hall: only the lever behind its south door opens the way to Leoric. */
    private static void VerifyLeoricGate(DiabloSimulation sim, AuthoritativePlayerState hero, ulong tick)
    {
        var world = sim.WorldState;
        var level = hero.LevelId;
        var king = Assert.Single(world.CombatTargets.Values, value => value.LevelId == level
            && value.NativeInitialization?.Binding.NativeUniqueId == 1);
        Assert.Equal((35, 47), (king.PositionX, king.PositionY));
        var door = At(65, 54);
        var lever = At(64, 59);
        Assert.False(Reaches(door.PositionX, door.PositionY + 1));
        Assert.False(Reaches(king.PositionX, king.PositionY));
        Operate(sim, hero, door, tick);
        Assert.True(door is { Activated: true, MissilePassable: true });
        Assert.True(Reaches(lever.PositionX + 1, lever.PositionY));
        Assert.False(Reaches(king.PositionX, king.PositionY));
        Operate(sim, hero, lever, tick);
        Assert.True(Reaches(king.PositionX, king.PositionY));

        AuthoritativeWorldObject At(int x, int y) => Assert.Single(world.Objects.Values,
            value => value.LevelId == level && (value.PositionX, value.PositionY) == (x, y));
        bool Reaches(int x, int y)
        {
            var entry = NativeSetLevelRule.Rules.Single(rule => rule.LevelId == level).Entry;
            var seen = new HashSet<(int X, int Y)> { (entry.X, entry.Y) };
            var open = new Queue<(int X, int Y)>(seen);
            while (open.TryDequeue(out var cell)) {
                if (cell == (x, y)) return true;
                foreach (var next in new (int X, int Y)[] { (cell.X - 1, cell.Y), (cell.X + 1, cell.Y), (cell.X, cell.Y - 1), (cell.X, cell.Y + 1) })
                    if (world.IsWalkable(level, next.X, next.Y) && seen.Add(next)) open.Enqueue(next);
            }
            return false;
        }
    }

    internal static string WriteSetLevelAssets(string profile, bool includeBetrayer = false)
    {
        var root = Directory.CreateDirectory(Path.Combine(profile, AuthoritativeSetLevelAssets.DirectoryName)).FullName;
        foreach (var path in AuthoritativeSetLevelAssets.Paths) {
            var name = Path.GetFileName(path);
            var rule = NativeSetLevelRule.Rules.First(value => value.Inputs().Contains(path));
            byte[] bytes;
            if (path == rule.Tiles) {
                bytes = new byte[206 * 8];
                for (var cell = 0; cell < bytes.Length / 2; cell++)
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(cell * 2),
                        cell / 4 == 5 && rule.Id == 1 ? (ushort)6 : (ushort)(cell / 4 % 4));
            } else if (path == rule.TileFlags) {
                bytes = new byte[400];
                if (rule.Id == 1) bytes[6] = 7;
            } else {
                const int coarse = 40;
                const int fine = coarse * 2;
                bytes = new byte[2 * (2 + coarse * coarse + 4 * fine * fine)];
                Put(0, coarse);
                Put(1, coarse);
                for (var cell = 0; cell < coarse * coarse; cell++) Put(2 + cell, name == rule.Replacement ? (ushort)2 : (ushort)1);
                if (name == rule.Map && rule.Id == 1) {
                    Place(31, 47, 11, 1);
                    // A second skeleton waits inside Leoric's small secret room.
                    Put(2 + 7 * coarse + 20, 6);
                    Place(56, 30, 11, 1);
                    Place(56, 31, (ushort)Array.IndexOf(AuthoritativeHellPopulationLayout.ObjTypeConv, 5), 2);
                    Place(64, 34, 1, 2);
                }
                if (name == rule.Map && rule.Id == 4)
                    Place(32, 81, 11, 1);
                if (name == rule.Map && rule.Id == 2) {
                    Place(37, 30, 51, 2);
                    Place(37, 46, 51, 2);
                    Place(55, 36, 14, 2);
                    Place(60, 40, (ushort)Array.IndexOf(AuthoritativeHellPopulationLayout.ObjTypeConv, 5), 2);
                    Place(60, 42, 11, 1);
                }
                if (name == rule.Transparency || rule.Id == 4)
                    for (var cell = 0; cell < fine * fine; cell++) Put(2 + coarse * coarse + fine * fine * 3 + cell, 1);

                void Place(int x, int y, ushort value, int layer)
                    => Put(2 + coarse * coarse + fine * fine * layer + (y - 16) * fine + x - 16, value);

                void Put(int word, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(word * 2), value);
            }
            File.WriteAllBytes(Path.Combine(root, name), bytes);
        }
        if (includeBetrayer) NativeCampaignBetrayerTests.WriteLairInputs(profile);
        return AuthoritativeSetLevelAssets.LoadDirectory(root).Fingerprint;
    }

    private static void Operate(DiabloSimulation sim, AuthoritativePlayerState hero, AuthoritativeWorldObject target, ulong tick)
    {
        hero.CurrentAction = null;
        hero.CombatMode = DiabloPlayerCombatMode.Stand;
        hero.CombatModeEndTick = 0;
        hero.PositionX = target.PositionX - 1;
        hero.PositionY = target.PositionY;
        var result = sim.Execute(hero, new DiabloOperateObjectIntent(target.EntityId), tick, [hero]);
        Assert.True(result.Succeeded, $"Operate native set object {target.NativeObjectId}: {result.Failure}");
    }
}
