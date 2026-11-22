extern alias ServerProtocol;

using Devilution.Domain;
using Devilution.Engine;
using ServerProtocol::Devilution.Protocol.V1;
using Devilution.Server.Gameplay;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;
using static Devilution.Diablo.AuthoritativeDiabloQuads;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignDiabloTests
{
    [Fact]
    public void NativeSwitchGroupsApplyOnlyTheirOwnQuadAndSurviveColdRestore()
    {
        var run = new Campaign();
        var owner = run.World.NativePopulationForLevel(Level)!;
        var quads = owner.DiabloQuads!;
        var groups = run.Seals().GroupBy(row => row.Group).OrderBy(group => group.Key).ToArray();
        Assert.Equal(new[] { 1, 2, 3 }, groups.Select(group => group.Key));
        foreach (var group in groups) {
            var closed = run.MapTiles.ToArray();
            var switches = group.ToArray();
            foreach (var (id, _) in switches[..^1]) {
                run.Operate(id);
                Assert.Equal(closed, run.MapTiles);
            }
            if (switches.Length > 1) run.Resume();
            run.Operate(switches[^1].Id);
            var opened = run.MapTiles.ToArray();
            var raw = owner.InitialState.ObjectSlots.First(value => value.Type == SkullSwitch && value.Var8 == group.Key);
            var expected = (ushort[])closed.Clone();
            var replacement = quads.Layout.ReplacementMegaTiles!;
            for (int y = raw.Var2; y <= raw.Var4; y++)
                for (int x = raw.Var1; x <= raw.Var3; x++)
                    expected[y * 40 + x] = replacement[y * 40 + x];
            Assert.NotEqual(closed, opened);
            Assert.Equal(expected, opened);
            run.Resume();
            Assert.Equal(opened, run.MapTiles);
            Assert.All(switches, row => Assert.True(run.World.Objects[row.Id].Activated));
        }
        Assert.Equal(3, run.World.NativePopulationForLevel(Level)!.OpenDiabloQuadRanges(run.World.Objects).Count());
    }

    [Fact]
    public void QuestDisabledL16RetainsItsOriginalSealsAndSnapshot()
    {
        var run = new Campaign(questMode: null);
        var seal = run.Seals().First(row => row.Group == 1);
        Assert.Null(run.World.NativePopulationForLevel(Level)!.DiabloQuads);
        var before = run.Snapshot();
        Assert.False(run.TryOperate(seal.Id).Succeeded);
        run.Resume();
        Assert.Equal(0UL, before.NativeDiabloEndingTick);
        Assert.All(run.Seals(), row => Assert.False(run.World.Objects[row.Id].Activated));
    }

    [Fact]
    public void ApocalypseHitsAtTheNativeSpecialFrameAndPublishesTheExistingDiabloArtAfterRestore()
    {
        var run = new Campaign();
        foreach (var seal in run.Seals()) run.Operate(seal.Id);
        foreach (var monster in run.World.CombatTargets.Values.Where(monster => monster != run.Diablo))
            monster.IsPetrified = true;
        var boss = run.Diablo;
        boss.CancelMovement();
        boss.RestoreNativeMeleeCursor(null);
        run.StandBy(boss.PositionX, boss.PositionY);
        run.World.Projectiles.Clear();
        DiabloCombatCommandProcessor.BeginNativeRangedAttack(boss, "DiabloApocalypse", BoomDamage, special: true);
        Assert.Empty(run.World.Projectiles);
        var native = boss.NativeInitialization!;
        var effectUpdate = (native.SpecialAttackEffectFrame - 1) * Math.Max(1, native.NativeSpecialAttackTicksPerFrame) + 1;
        for (var update = 1; update < effectUpdate; update++) {
            run.Advance(1);
            Assert.Empty(run.World.Projectiles);
        }
        run.Advance(1);
        var projectile = Assert.Single(run.World.Projectiles.Values);
        Assert.Equal((boss.EntityId, run.Hero.EntityId, run.Hero.PositionX, run.Hero.PositionY),
            (projectile.SourceEntityId, projectile.TargetEntityId, projectile.PositionX, projectile.PositionY));
        Assert.Equal((BoomDamage, AuthoritativeDamageType.Physical, (uint)(BoomLifetime - 1)),
            (projectile.Damage, projectile.DamageType, projectile.RemainingTicks));
        var wire = Assert.Single(run.Snapshot().Projectiles);
        Assert.Equal(string.Empty, wire.NativeMissileId);
        Assert.Equal((uint)NativeMissileGraphic.DiabloApocalypseBoom, wire.NativeAnimation.Graphic);
        run.Resume();
        Assert.Equal(wire.EntityId, Assert.Single(run.Snapshot().Projectiles).EntityId);
    }

    [Theory]
    [InlineData(DiabloGameMode.SinglePlayer)]
    [InlineData(DiabloGameMode.Multiplayer)]
    public void NativeVictoryFreezesCombatAndTheDownedBossRankAndEndingSurviveColdRestore(DiabloGameMode mode)
    {
        var run = new Campaign(mode);
        foreach (var seal in run.Seals()) run.Operate(seal.Id);
        var diablo = run.Diablo;
        var id = diablo.EntityId;
        diablo.RestoreHitPointsQ6(64, diablo.MaxHitPointsQ6);
        diablo.RestoreActiveForTicks(byte.MaxValue);
        run.StandBy(diablo.PositionX, diablo.PositionY);
        var peer = mode == DiabloGameMode.Multiplayer ? run.AddPeer() : null;
        var admittedSwings = 0;
        for (var attempt = 0; attempt < 16 && !run.World.VictoryTriggered; attempt++) {
            run.StandBy(diablo.PositionX, diablo.PositionY);
            var swing = run.Simulation.Execute(run.Hero, new DiabloAttackIntent(id), run.Tick, run.Participants);
            if (swing.Succeeded) admittedSwings++;
            else Assert.True(swing.Failure is DiabloRuleFailure.NotAllowed or DiabloRuleFailure.InvalidTarget, swing.Failure.ToString());
            for (var update = 0; update < 32 && !run.World.VictoryTriggered; update++)
                run.Advance(1);
        }
        Assert.True(run.World.VictoryTriggered, $"No Diablo kill after {admittedSwings} admitted swings. Hero: {run.Hero.Life}, {run.Hero.CombatMode}.");
        Assert.True(admittedSwings > 0);
        Assert.True(run.World.Quests[Quest].Completed);
        Assert.Equal(0, run.Diablo.HitPoints);
        Assert.DoesNotContain(run.World.Corpses.Values, corpse => corpse.EntityId == id);
        Assert.Equal(mode == DiabloGameMode.SinglePlayer ? 1U : 0U, run.Hero.DiabloKillLevel);
        var end = run.World.NativeDiabloEndingTick;
        Assert.Equal(run.Tick + DeathUpdates - 1, end);
        var initial = run.Snapshot();
        Assert.Equal(end, initial.NativeDiabloEndingTick);
        Assert.Equal(MonsterGraphic.Death, initial.Monsters.Single(monster => monster.EntityId == id).Animation.Graphic);
        if (peer is not null) Assert.Equal(0U, peer.DiabloKillLevel);

        run.Advance(5);
        Assert.NotEqual(initial.Monsters.Single(monster => monster.EntityId == id).Animation,
            run.Snapshot().Monsters.Single(monster => monster.EntityId == id).Animation);
        run.Resume();
        Assert.False(run.Simulation.Execute(run.Hero, new DiabloAttackIntent(id), run.Tick, run.Participants).Succeeded);
        run.Advance(end - run.Tick - 1);
        Assert.All(run.Participants, player => Assert.NotEqual(DiabloPlayerCombatMode.Quit, player.CombatMode));
        run.Advance(1);
        Assert.All(run.Participants, player => Assert.Equal((1U, DiabloPlayerCombatMode.Quit),
            (player.DiabloKillLevel, player.CombatMode)));
        run.Resume();
        Assert.True(run.World.Quests[Quest].Completed);
        Assert.True(run.Snapshot().VictoryTriggered);
        Assert.All(run.Participants, player => Assert.Equal(1U, player.DiabloKillLevel));
    }

    internal static void MaterializeFinalFloor(DiabloSimulation simulation, AuthoritativePlayerState hero)
    {
        // Exercise real L16 admission without invoking Q7's L15 trigger or marking Betrayer complete.
        var world = simulation.WorldState;
        hero.LevelId = Level - 1;
        var entry = world.PrepareNativeProgressionEntry(hero, Level, [], simulation.Items!, simulation.Spells)!.Value;
        world.CommitNativeProgressionEntry(entry.Admission, entry.Entry);
        hero.LevelId = Level;
        var position = world.World!.GetStartPosition(Level);
        hero.PositionX = position.X;
        hero.PositionY = position.Y;
    }

    private sealed class Campaign
    {
        private const string HeroId = "diablo-warrior", PeerId = "diablo-rogue";
        private readonly DiabloContentActivation activation;
        private AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime;
        private AuthoritativePlayerState? peer;
        internal DiabloSimulation Simulation { get; private set; }
        internal DiabloWorldState World => Simulation.WorldState;
        internal IReadOnlyList<ushort> MapTiles => World.CapturePresentationLevelGeometry()
            .Single(level => level.LevelId == Level).NativeAutomapTiles;
        internal AuthoritativePlayerState Hero => runtime.Read(HeroId, value => value);
        internal IReadOnlyList<AuthoritativePlayerState> Participants => peer is null ? [Hero] : [Hero, peer];
        internal AuthoritativeCombatTarget Diablo => World.CombatTargets.Values.Single(World.IsNativeDiablo);
        internal ulong Tick { get; private set; } = 1;

        internal Campaign(DiabloGameMode mode = DiabloGameMode.SinglePlayer, NativeQuestMode? questMode = NativeQuestMode.Full)
        {
            activation = NativeCampaignHellTests.Activate(0, questMode, gameMode: mode);
            Simulation = activation.Simulation;
            var start = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "tools/native-test-heroes/warrior-l16.json")));
            var template = activation.PlayerLoadouts.CreateTemplate(HeroId, 0, null, null, null,
                startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: start.ToTestStart(Simulation.Items!, activation));
            runtime = Simulation.CreateRuntime(template);
            Hero.EntityId = 0x70000001;
            MaterializeFinalFloor(Simulation, Hero);
            Advance(1);
        }

        internal AuthoritativePlayerState AddPeer()
        {
            var tile = (from dx in new[] { -1, 0, 1 } from dy in new[] { -1, 0, 1 }
                        let x = Hero.PositionX + dx let y = Hero.PositionY + dy
                        where World.IsWalkable(Level, x, y) && !World.IsOccupied(Level, x, y, Participants, excludedEntityId: 0)
                        select (X: x, Y: y)).First();
            peer = activation.PlayerLoadouts.CreateTemplate(PeerId, 1, null, null, null, Level,
                startingPositionX: tile.X, startingPositionY: tile.Y).CreatePlayer();
            peer.EntityId = 0x70000002;
            runtime.AddParticipant(PeerId, peer);
            return peer;
        }

        internal (uint Id, int Group)[] Seals()
        {
            var owner = World.NativePopulationForLevel(Level)!;
            return owner.InitialState.ObjectSlots.Where(raw => raw.Type == SkullSwitch)
                .Select(raw => (owner.ObjectEntityAt(raw.Position.X, raw.Position.Y)!.Value, raw.Var8)).ToArray();
        }

        internal void StandBy(int x, int y)
        {
            var offset = (from dx in new[] { 0, -1, 1 } from dy in new[] { -1, 1, 0 }
                where (dx != 0 || dy != 0) && World.IsWalkable(Level, x + dx, y + dy)
                    && !World.IsOccupied(Level, x + dx, y + dy, Participants, Hero.EntityId)
                select (dx, dy)).First();
            Hero.PositionX = x + offset.dx;
            Hero.PositionY = y + offset.dy;
        }

        internal DiabloWorldIntentResult TryOperate(uint id)
        {
            var seal = World.Objects[id];
            StandBy(seal.PositionX, seal.PositionY);
            return Simulation.Execute(Hero, new DiabloOperateObjectIntent(id), Tick, Participants);
        }

        internal void Operate(uint id)
        {
            var previous = Snapshot().Objects.Single(value => value.EntityId == id);
            Assert.Equal(Quest, previous.QuestId);
            Assert.False(previous.Activated);
            var result = TryOperate(id);
            Assert.True(result.Succeeded, result.Failure.ToString());
            var activated = Snapshot().Objects.Single(value => value.EntityId == id);
            Assert.True(activated.Activated);
            Assert.Equal(previous.AnimationFrame + 1, activated.AnimationFrame);
            Assert.False(TryOperate(id).Succeeded);
        }

        internal Snapshot Snapshot()
        {
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(Simulation.CapturePresentationSnapshot(Hero, Tick),
                spells: Simulation.Spells, items: Simulation.Items, levelGeometry: World.CapturePresentationLevelGeometry(),
                warpTargets: World.World!.WarpTargets);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            return snapshot;
        }

        internal void Advance(ulong count) => runtime.AdvanceTo(Tick += count);

        internal void Resume()
        {
            var codec = new DiabloCohortCodec();
            var bytes = codec.Serialize(Simulation.CaptureCohortState(runtime));
            var restored = activation.CohortCandidateFactory!(codec.Deserialize(bytes));
            runtime = restored.CreateRuntime();
            Simulation = restored.Simulation;
            if (peer is not null) peer = runtime.Read(PeerId, value => value);
            Assert.Equal(bytes, codec.Serialize(Simulation.CaptureCohortState(runtime)));
            _ = Snapshot();
        }
    }
}
