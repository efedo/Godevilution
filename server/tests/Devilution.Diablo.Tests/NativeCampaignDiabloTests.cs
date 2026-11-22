extern alias ServerProtocol;

using Devilution.Domain;
using Devilution.Engine;
using ServerProtocol::Devilution.Protocol.V1;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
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

    [Theory]
    [InlineData(0U, false)]
    [InlineData(7U, false)]
    [InlineData(8U, true)]
    public void ReplayRestoreKeepsTheRecordedL16SealAndBossRules(uint version, bool diabloEnabled)
    {
        var run = new Campaign();
        var seal = run.Seals().GroupBy(row => row.Group).First(group => group.Count() == 1).Single();
        var value = run.World.Objects[seal.Id];
        run.StandBy(value.PositionX, value.PositionY);
        var adapter = run.RestoreForReplay(version);
        var closed = adapter.CreateSnapshot(Campaign.HeroId, run.Hero.EntityId, run.Tick);
        var command = new Command { OperateObjectRequested = new() { ObjectEntityId = seal.Id } };
        var result = adapter.Execute(Campaign.HeroId, command, run.Tick);
        var next = adapter.CreateSnapshot(Campaign.HeroId, run.Hero.EntityId, run.Tick);
        var publishedSeal = next.Objects.Single(row => row.EntityId == seal.Id);
        Assert.Equal(diabloEnabled, result.Succeeded);
        Assert.Equal(diabloEnabled, publishedSeal.Activated);
        Assert.Equal(diabloEnabled ? Quest : 0U, publishedSeal.QuestId);
        if (!diabloEnabled) Assert.Equal(closed.LevelGeometry, next.LevelGeometry);
    }

    [Theory]
    [InlineData(7U, true)]
    [InlineData(8U, false)]
    public void NativeStoneCurseFumblesDiabloEvenWithoutAnImmunityFlag(uint version, bool petrifies)
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: NativeType);
        var target = fixture.Target;
        Assert.False(target.StoneCurseImmune);
        fixture.Simulation.UseSoundRandomForReplay(version);
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 6400, target.LevelId).CreatePlayer();
        player.EntityId = 7;
        player.PositionX = target.PositionX;
        player.PositionY = target.PositionY + 1;
        player.MemorizedSpells.Add(new(8, 1));
        var processor = new DiabloCombatCommandProcessor(fixture.Simulation.WorldState, fixture.NativeWorld.Spells,
            new(10, 1, 100), new DeterministicLegacyRandom(1));
        var cast = processor.Execute(player, new DiabloCastIntent(8, target.EntityId, target.PositionX, target.PositionY), 1);
        Assert.True(cast.Succeeded, $"Stone Curse cast failed before target selection: {cast.Failure}.");
        Assert.Equal(petrifies, target.IsPetrified);
    }

    [Fact]
    public void NativeDiabloPrefersTheSameRoomAndOnlyConsidersAdjacentActiveGolems()
    {
        var boss = new AuthoritativeCombatTarget(17, 4, 4, 300, levelId: Level);
        var near = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, Level).CreatePlayer();
        near.PositionX = 4; near.PositionY = 3;
        var inside = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, Level).CreatePlayer();
        inside.PositionX = 7; inside.PositionY = 4;
        var transparency = Enumerable.Repeat((ushort)1, 100).ToArray();
        transparency[34] = 2;
        var geometry = new AuthoritativeLevel(Level, 10, 10, nativeTransparency: transparency);
        var golem = new AuthoritativeCombatTarget(18, 5, 4, 20, levelId: Level, playerMinion: true);
        var distant = new AuthoritativeCombatTarget(19, 6, 4, 20, levelId: Level, playerMinion: true);
        var dead = new AuthoritativeCombatTarget(20, 4, 5, 20, levelId: Level, playerMinion: true);
        dead.RestoreHitPointsQ6(0, dead.MaxHitPointsQ6);
        var waiting = new AuthoritativeCombatTarget(21, 1, 0, 20, levelId: Level, playerMinion: true);
        Assert.Equal((inside, null), DiabloCombatCommandProcessor.SelectNativeDiabloEnemy(
            boss, [near, inside], [distant, dead, waiting], geometry, DiabloGameMode.Multiplayer));
        Assert.Equal((null, golem), DiabloCombatCommandProcessor.SelectNativeDiabloEnemy(
            boss, [near, inside], [distant, dead, waiting, golem], geometry, DiabloGameMode.Multiplayer));
    }

    [Fact]
    public void NativeDiablosMeleeResolvesAgainstTheChosenGolem()
    {
        var run = new Campaign();
        foreach (var seal in run.Seals()) run.Operate(seal.Id);
        var boss = run.Diablo;
        var geometry = run.World.FindLevelGeometry(Level)!;
        var cells = from y in Enumerable.Range(0, geometry.Height)
                    from x in Enumerable.Range(0, geometry.Width)
                    where run.World.IsWalkable(Level, x, y)
                        && geometry.IsSameTransparencyRegion(boss.PositionX, boss.PositionY, x, y)
                    let distance = DeterministicGridMetrics.ChebyshevDistance(boss.PositionX, boss.PositionY, x, y)
                    select (X: x, Y: y, Distance: distance);
        var position = cells.First(cell => cell.Distance == 1);
        var player = cells.First(cell => cell.Distance >= 2);
        run.Hero.PositionX = player.X;
        run.Hero.PositionY = player.Y;
        foreach (var monster in run.World.CombatTargets.Values.Where(monster => monster != boss))
            monster.IsPetrified = true;
        var golem = new AuthoritativeCombatTarget(7900, position.X, position.Y, 300, levelId: Level,
            playerMinion: true, nativeAi: "Golem", petrified: true);
        run.World.CombatTargets.Add(golem.EntityId, golem);
        boss.CancelMovement();
        boss.RestoreNativeAiVars(null);
        DiabloCombatCommandProcessor.BeginNativeMelee(boss);

        var native = boss.NativeInitialization!;
        for (var i = 0; i < native.NativeAttackFrameCount * Math.Max(1, native.NativeAttackTicksPerFrame)
            && golem.HitPoints == 300; i++)
            run.Advance(1);
        Assert.True(golem.HitPoints < 300, "Diablo did not resolve the attack against the adjacent Golem.");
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
        var id = run.Diablo.EntityId;
        run.StandBy(run.Diablo.PositionX, run.Diablo.PositionY);
        var peer = mode == DiabloGameMode.Multiplayer ? run.AddPeer() : null;
        run.DefeatDiablo();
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

    [Fact]
    public void NativeVictoryCancelsTheL16BowQueueWhileTownPeersFinishTheirWalkAndCast()
    {
        var run = new Campaign(DiabloGameMode.Multiplayer) { UseCommandTicks = true };
        foreach (var seal in run.Seals()) run.Operate(seal.Id);
        var archer = run.AddPeer();
        foreach (var monster in run.World.CombatTargets.Values.Where(monster => monster != run.Diablo))
            monster.IsPetrified = true;
        var geometry = run.World.FindLevelGeometry(Level)!;
        var bowStart = (from y in Enumerable.Range(1, geometry.Height - 2)
                        from x in Enumerable.Range(1, geometry.Width - 2)
                        where DeterministicGridMetrics.ChebyshevDistance(x, y, run.Diablo.PositionX, run.Diablo.PositionY) > 8
                            && run.World.IsWalkable(Level, x, y) && run.World.IsWalkable(Level, x - 1, y)
                            && !run.World.IsOccupied(Level, x, y, run.Participants, archer.EntityId)
                            && !run.World.IsOccupied(Level, x - 1, y, run.Participants, archer.EntityId)
                        select (X: x, Y: y)).First();
        var walker = run.AddPeer(0);
        var caster = run.AddPeer(0);
        caster.MemorizedSpells.Add(new(2, 1));
        caster.Life -= 64;
        (int X, int Y) destination = default;
        run.DefeatDiablo(() => {
            // Start the three actions again on each swing attempt so none can
            // naturally finish before the winning hit.
            foreach (var peer in new[] { archer, walker, caster }) {
                DiabloPlayerActionLifecycle.Cancel(peer);
                peer.CombatMode = DiabloPlayerCombatMode.Stand;
                peer.CombatModeEndTick = 0;
            }
            archer.PositionX = bowStart.X;
            archer.PositionY = bowStart.Y;
            run.Move(archer);
            var aim = new DiabloAttackAtIntent(bowStart.X - 1, bowStart.Y) { QueueDuringMove = true };
            var queued = run.Simulation.Execute(archer, aim, run.Tick, run.Participants);
            Assert.True(queued.Succeeded, queued.Failure.ToString());
            Assert.NotNull(archer.NativeQueuedRangedAttack);
            destination = run.Move(walker);
            var cast = run.Simulation.Execute(caster, new DiabloCastIntent(2, caster.EntityId, caster.PositionX, caster.PositionY),
                run.Tick, run.Participants);
            Assert.True(cast.Succeeded, cast.Failure.ToString());
        });

        Assert.Null(archer.NativeQueuedRangedAttack);
        Assert.Null(archer.CurrentAction);
        Assert.NotNull(walker.CurrentAction);
        Assert.NotNull(caster.CurrentAction);
        _ = run.Snapshot(archer);
        run.Resume();

        var retainedWalker = run.Participants.Single(player => player.EntityId == walker.EntityId);
        var retainedCaster = run.Participants.Single(player => player.EntityId == caster.EntityId);
        var actionEnd = Math.Max(retainedWalker.CurrentAction!.EndTick, retainedCaster.CurrentAction!.EndTick);
        run.Advance(actionEnd - run.Tick + 1);
        Assert.Null(retainedWalker.CurrentAction);
        Assert.Null(retainedCaster.CurrentAction);
        Assert.Equal(destination, (retainedWalker.PositionX, retainedWalker.PositionY));
        _ = run.Snapshot(retainedWalker);
        _ = run.Snapshot(retainedCaster);

        run.Advance(run.World.NativeDiabloEndingTick - run.Tick);
        Assert.Equal(DiabloPlayerCombatMode.Quit, run.Hero.CombatMode);
        Assert.Equal(DiabloPlayerCombatMode.Stand, retainedWalker.CombatMode);
        Assert.Equal(0U, retainedCaster.DiabloKillLevel);
        run.Move(retainedWalker); // Town remains playable after the credits boundary.
    }

    private sealed class Campaign
    {
        internal const string HeroId = "diablo-warrior";
        private readonly DiabloContentActivation activation;
        private readonly DiabloPlayerTemplate template;
        private AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime;
        private readonly Dictionary<string, AuthoritativePlayerState> peers = [];
        internal DiabloSimulation Simulation { get; private set; }
        internal DiabloWorldState World => Simulation.WorldState;
        internal IReadOnlyList<ushort> MapTiles => World.CapturePresentationLevelGeometry()
            .Single(level => level.LevelId == Level).NativeAutomapTiles;
        internal AuthoritativePlayerState Hero => runtime.Read(HeroId, value => value);
        internal IReadOnlyList<AuthoritativePlayerState> Participants => [Hero, .. peers.Values];
        internal AuthoritativeCombatTarget Diablo => World.CombatTargets.Values.Single(World.IsNativeDiablo);
        internal ulong Tick { get; private set; } = 1;
        internal bool UseCommandTicks { get; init; }

        internal Campaign(DiabloGameMode mode = DiabloGameMode.SinglePlayer, NativeQuestMode? questMode = NativeQuestMode.Full)
        {
            activation = NativeHellCampaignTestFixture.Activate(0, questMode, gameMode: mode);
            Simulation = activation.Simulation;
            var start = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "tools/native-test-heroes/warrior-l16.json")));
            template = activation.PlayerLoadouts.CreateTemplate(HeroId, 0, null, null, null,
                startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: start.ToTestStart(Simulation.Items!, activation));
            runtime = Simulation.CreateRuntime(template);
            Hero.EntityId = 0x70000001;
            NativeHellCampaignTestFixture.MaterializeFinalFloor(Simulation, Hero);
            Advance(1);
        }

        internal AuthoritativePlayerState AddPeer(uint levelId = Level)
        {
            var origin = levelId == Level ? (Hero.PositionX, Hero.PositionY) : (24, 31);
            var tile = AdjacentWalkableTile(levelId, origin.Item1, origin.Item2);
            var peerId = $"diablo-rogue-{peers.Count}";
            var peer = activation.PlayerLoadouts.CreateTemplate(peerId, 1, null, null, null, levelId,
                startingPositionX: tile.X, startingPositionY: tile.Y).CreatePlayer();
            peer.EntityId = 0x70000002 + (uint)peers.Count;
            runtime.AddParticipant(peerId, peer);
            peers.Add(peerId, peer);
            return peer;
        }

        private (int X, int Y) AdjacentWalkableTile(uint levelId, int x, int y)
            => (from dx in new[] { 0, -1, 1 } from dy in new[] { -1, 1, 0 }
                where (dx != 0 || dy != 0) && World.IsWalkable(levelId, x + dx, y + dy)
                    && !World.IsOccupied(levelId, x + dx, y + dy, Participants, excludedEntityId: 0)
                select (x + dx, y + dy)).First();

        internal (int X, int Y) Move(AuthoritativePlayerState player)
        {
            var tile = AdjacentWalkableTile(player.LevelId, player.PositionX, player.PositionY);
            var result = Simulation.Execute(player, new DiabloMoveIntent(tile.X - player.PositionX, tile.Y - player.PositionY),
                Tick, Participants);
            Assert.True(result.Succeeded, result.Failure.ToString());
            return tile;
        }

        internal void DefeatDiablo(Action? beforeSwingEffect = null)
        {
            var boss = Diablo;
            boss.RestoreHitPointsQ6(64, boss.MaxHitPointsQ6);
            boss.RestoreActiveForTicks(byte.MaxValue);
            var admittedSwings = 0;
            for (var attempt = 0; attempt < 16 && !World.VictoryTriggered; attempt++) {
                StandBy(boss.PositionX, boss.PositionY);
                var swing = Simulation.Execute(Hero, new DiabloAttackIntent(boss.EntityId), Tick, Participants);
                if (swing.Succeeded) admittedSwings++;
                else Assert.True(swing.Failure is DiabloRuleFailure.NotAllowed or DiabloRuleFailure.InvalidTarget, swing.Failure.ToString());
                for (var update = 0; update < 32 && !World.VictoryTriggered; update++) {
                    if (Hero.CurrentAction is { Kind: DiabloPlayerActionKind.Attack } action && action.EffectTick == Tick + 1)
                        beforeSwingEffect?.Invoke();
                    Advance(1);
                }
            }
            Assert.True(World.VictoryTriggered, $"No Diablo kill after {admittedSwings} admitted swings. Hero: {Hero.Life}, {Hero.CombatMode}.");
            Assert.True(admittedSwings > 0);
        }

        internal StoreSimulationExecutor RestoreForReplay(uint version)
        {
            var state = Simulation.CaptureCohortState(runtime);
            var adapter = new StoreSimulationExecutor(activation, template);
            var checkpoint = new AuthoritativeModuleCohortState(adapter.CohortModuleId, adapter.CohortFormatVersion, state.Tick,
                state.Participants.Select(participant => new AuthoritativeModuleCohortParticipant(participant.SessionId, participant.EntityId)).ToArray(),
                new DiabloCohortCodec().Serialize(state));
            using var restored = adapter.PrepareCohortRestoreForReplay(checkpoint, version);
            adapter.CommitCohortRestore(restored);
            return adapter;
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

        internal Snapshot Snapshot(AuthoritativePlayerState? player = null)
        {
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(Simulation.CapturePresentationSnapshot(player ?? Hero, Tick),
                spells: Simulation.Spells, items: Simulation.Items, levelGeometry: World.CapturePresentationLevelGeometry(),
                warpTargets: World.World!.WarpTargets);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            return snapshot;
        }

        internal void Advance(ulong count)
        {
            if (UseCommandTicks) {
                for (ulong update = 0; update < count; update++) runtime.ExecuteTick<int>(++Tick, []);
            } else {
                runtime.AdvanceTo(Tick += count);
            }
        }

        internal void Resume()
        {
            var codec = new DiabloCohortCodec();
            var bytes = codec.Serialize(Simulation.CaptureCohortState(runtime));
            var restored = activation.CohortCandidateFactory!(codec.Deserialize(bytes));
            runtime = restored.CreateRuntime();
            Simulation = restored.Simulation;
            foreach (var id in peers.Keys.ToArray()) peers[id] = runtime.Read(id, value => value);
            Assert.Equal(bytes, codec.Serialize(Simulation.CaptureCohortState(runtime)));
            _ = Snapshot();
        }
    }
}
