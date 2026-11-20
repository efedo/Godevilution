using System.Text.Json.Nodes;
using System.Reflection;
using Devilution.Engine;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

/** Real owners on an installed synthetic floor; native L9-L12 AI depth/rates are compared by the separate archive-free lanes. */
public sealed class NativeCavesMonsterPublicationTests
{
    public static IEnumerable<object[]> Families => new[] { 64, 76, 77, 78, 79, 85, 86, 87, 88, 89, 90, 91, 92, 101, 102, 103, 104 }
        .Select(type => new object[] { type, null! }).Concat(new[] {
            new object[] { 44, 47 },
            new object[] { 46, 42 },
        });

    [Fact]
    public void NativeEntityMeleeSwingPublishesWithoutLosingItsAuthoritativeAimOnResume()
    {
        const ulong tick = 20319;
        var f = new NativeMonsterAnimationFixture(5, nativeType: 41, combatStats: true, nativeMovement: true);
        (f.Player.PositionX, f.Player.PositionY) = (55, 55);
        f.Target.ApplyKnockback(54, 57);
        f.Target.BeginMovement(55, 56);
        f.Target.RestoreNativeWalkCursor(new(-1, 0));
        Assert.True(f.Simulation.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), tick, [f.Player]).Succeeded);

        var source = f.Capture(tick);
        var action = Assert.IsType<AuthoritativePlayerActionState>(source.Player.CurrentAction);
        Assert.False(action.EffectApplied);
        Assert.Equal((55, 56), (action.TargetX, action.TargetY));
        var wire = Snapshot.Parser.ParseFrom(DiabloProtocolMapper.ToProtocolSnapshot(source).ToByteArray());
        AuthoritativeSnapshotValidator.Validate(wire);
        var model = new AuthoritativeClientModel();
        model.Apply(new AuthoritativeClientMessage(Snapshot: wire));
        var published = Assert.Single(model.Snapshot!.Players).CurrentAction;
        Assert.Equal((PlayerActionKind.Attack, f.Target.EntityId, 0, 0, false),
            (published.Kind, published.TargetEntityId, published.TargetX, published.TargetY, published.TargetCell));

        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5);
        checkpoint = checkpoint with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            Participants = [checkpoint.Participants[0] with { PlayerClassBound = false, ItemCatalogBound = false }],
        };
        var codec = new DiabloCohortCodec();
        var fresh = new NativeMonsterAnimationFixture(5, nativeType: 41, combatStats: true, nativeMovement: true);
        var restored = RestoreIntoFreshOwner(fresh, codec.Deserialize(codec.Serialize(checkpoint)));
        Assert.Equal(action, restored.CurrentAction);
    }

    [Theory]
    [MemberData(nameof(Families))]
    [Trait("Category", "Slow")]
    public void EveryTickPublishesAndAdmitsWhileEachNewMissileAndHeldCursorUsesTheRealCohortRestoreConstructors(int type, int? uniqueId)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, nativeUniqueId: uniqueId);
        f.Player.PositionX = type == 64 ? 55 : uniqueId is not null ? 50 : type is >= 89 and <= 92 ? 42 : 45;
        f.Player.PositionY = 40;
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        var model = new AuthoritativeClientModel();
        var checkpointed = new HashSet<(AuthoritativeNativeMonsterMissileKind, AuthoritativeProjectilePhase)>();
        var heldRestored = false;
        var aimRestored = false;
        (NativeMonsterAnimationFixture Fixture, AuthoritativePlayerState Player)? continuation = null;
        for (ulong tick = 1; tick <= 300; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            var source = f.Capture(tick);
            if (continuation is { } pending) {
                pending.Fixture.Simulation.AdvanceTick(tick, [pending.Player]);
                var resumed = pending.Fixture.Simulation.CapturePresentationSnapshot(pending.Player, tick);
                Assert.Equal(source.RandomState, resumed.RandomState);
                Assert.Equal(source.Player.Life, resumed.Player.Life);
                Assert.Equal(source.Monsters.Select(m => m with { Animation = null }), resumed.Monsters.Select(m => m with { Animation = null }));
                Assert.Equal(source.Projectiles.Select(p => p with { NativeAnimation = null, NativeDrawFlag = null }),
                    resumed.Projectiles.Select(p => p with { NativeAnimation = null, NativeDrawFlag = null }));
                continuation = null;
            }
            var wire = DiabloProtocolMapper.ToProtocolSnapshot(source);
            AuthoritativeSnapshotValidator.Validate(wire);
            wire = Snapshot.Parser.ParseFrom(wire.ToByteArray());
            AuthoritativeSnapshotValidator.Validate(wire);
            model.Apply(new AuthoritativeClientMessage(Snapshot: wire));
            Assert.Equal(tick, model.Snapshot!.Tick);
            var holding = f.Target.NativeMeleeCursor?.SpecialHoldTicks is > 0 and < 15;
            var aiming = f.Target.NativeMeleeCursor?.RangedAim is not null;
            if (!source.Projectiles.Any(p => checkpointed.Add((p.NativeMonsterMissile!.Kind, p.Phase)))
                && (heldRestored || !holding) && (aimRestored || !aiming)) continue;
            heldRestored |= holding;
            aimRestored |= aiming;
            var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5) with {
                CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
                Corpses = source.Corpses, RandomState = source.RandomState,
                Participants = [NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5).Participants[0]
                    with { PlayerClassBound = false, ItemCatalogBound = false }],
            };
            checkpoint = checkpoint with { Allocators = checkpoint.Allocators with { CombatCommand = Combat(f.Simulation).CaptureCohortAllocators() } };
            var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(checkpoint);
            var decoded = codec.Deserialize(bytes);
            Assert.Equal(bytes, codec.Serialize(decoded));
            var fresh = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, nativeUniqueId: uniqueId);
            var restoredPlayer = RestoreIntoFreshOwner(fresh, decoded);
            var restored = fresh.Simulation.CapturePresentationSnapshot(restoredPlayer, tick);
            Assert.Equal(source.Projectiles.Select(p => p with { NativeAnimation = null, NativeDrawFlag = null }),
                restored.Projectiles.Select(p => p with { NativeAnimation = null, NativeDrawFlag = null }));
            Assert.Equal(source.Monsters.Single().NativeMeleeCursor, restored.Monsters.Single().NativeMeleeCursor);
            Assert.Equal(source.Monsters.Single().NativeAiVars, restored.Monsters.Single().NativeAiVars);
            var resumedWire = DiabloProtocolMapper.ToProtocolSnapshot(restored);
            AuthoritativeSnapshotValidator.Validate(resumedWire);
            new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(resumedWire.ToByteArray())));
            // Compare the next real update with the uninterrupted owner, including its exact RNG, damage and allocator.
            continuation = (fresh, restoredPlayer);
        }
        Assert.NotEmpty(checkpointed);
        if (type is >= 85 and <= 88) Assert.True(heldRestored);
        if (uniqueId == 42) Assert.True(aimRestored);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    public void GargoyleRetreatAndHealingResumeThroughTheCodecAndFreshOwner(int phase)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 83);
        var world = f.Simulation.WorldState;
        Assert.True(world.TryWakeNativeCatacombsGargoyle(f.Target));
        for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
        // The recorded wounded Blood Claw regenerated above half life before its
        // retreat finished. Native still starts Heal; the old controller stopped it.
        f.Target.RestoreHitPointsQ6(3600, 6400);
        f.Target.RestoreNativeAiVars(new(1, 0, false, 2, 0, 0));
        f.Player.PositionX = 44;
        f.Player.PositionY = 40;
        if (phase == 3)
            ((DeterministicLegacyRandom)typeof(DiabloCombatCommandProcessor).GetField("random", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(Combat(f.Simulation))!).Restore(1457187811); // Native GenerateRnd(5) == -3.
        bool Reached() => phase switch {
            1 => f.Target.NativeMeleeCursor is { Healing: true, FrameIndex: 0 } && f.Target.GargoyleSpecialActive,
            2 => f.Target.NativeMeleeCursor is { UsesSpecialAttack: true },
            _ => f.Target.NativeMeleeCursor is { Healing: true, FrameIndex: > 0 },
        };
        ulong tick = 0;
        do { f.Simulation.AdvanceTick(++tick, [f.Player]); } while (!Reached() && tick < 128);
        Assert.True(Reached(), $"Native Gargoyle did not reach healing phase {phase}.");
        if (phase == 3) Assert.Equal(400, f.Target.NativeAiVars!.Var1);
        var source = f.Capture(tick);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(source);
        AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
        var animation = Assert.Single(wire.Monsters).Animation;
        Assert.Equal(MonsterGraphic.Special, animation.Graphic);
        Assert.Equal(phase != 2, animation.Reverse);
        Assert.Equal(phase == 1 ? 0U : 1U, animation.TicksPerFrame);
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5);
        checkpoint = checkpoint with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            RandomState = source.RandomState,
            NativeCatacombs = checkpoint.NativeCatacombs! with { MonsterPhases = world.CaptureNativeMonsterPhases() },
            Participants = [checkpoint.Participants[0] with { PlayerClassBound = false, ItemCatalogBound = false }],
            Allocators = checkpoint.Allocators with { CombatCommand = Combat(f.Simulation).CaptureCohortAllocators() },
        };
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(checkpoint);
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(decoded));
        var fresh = new NativeMonsterAnimationFixture(nativeType: 83, restoredPhases: decoded.NativeCatacombs!.MonsterPhases);
        var player = RestoreIntoFreshOwner(fresh, decoded);
        for (var step = 0; step < 50; step++) {
            var resumed = fresh.Simulation.CapturePresentationSnapshot(player, tick);
            Assert.Equal(f.Capture(tick).Monsters.Single(), resumed.Monsters.Single());
            Assert.Equal(f.Capture(tick).RandomState, resumed.RandomState);
            f.Simulation.AdvanceTick(++tick, [f.Player]);
            fresh.Simulation.AdvanceTick(tick, [player]);
        }
    }

    [Theory] [InlineData(39)] [InlineData(83)]
    public void LastSeenEnemySurvivesTheRealCodecAndFreshOwnerWhileOlderMembersStayOmitted(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, nativeVision: true);
        if (type == 83) {
            Assert.True(f.Simulation.WorldState.TryWakeNativeCatacombsGargoyle(f.Target));
            for (var step = 0; step < 128 && f.Simulation.WorldState.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
        }
        f.Player.PositionX = 44; f.Player.PositionY = 40;
        if (type == 39) f.Target.RestoreBatMovementState(1, 0);
        f.Simulation.AdvanceTick(1, [f.Player]);
        f.Player.PositionX = 80; f.Player.PositionY = 80; f.Simulation.AdvanceTick(2, [f.Player]);
        var source = f.Capture(2);
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5) with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            RandomState = source.RandomState,
            NativeCatacombs = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5).NativeCatacombs!
                with { MonsterPhases = f.Simulation.WorldState.CaptureNativeMonsterPhases() },
            Participants = [NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5).Participants[0]
                with { PlayerClassBound = false, ItemCatalogBound = false }],
        };
        checkpoint = checkpoint with { Allocators = checkpoint.Allocators with { CombatCommand = Combat(f.Simulation).CaptureCohortAllocators() } };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(checkpoint);
        var decoded = codec.Deserialize(bytes); Assert.Equal(bytes, codec.Serialize(decoded));
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 40), decoded.CombatTargets.Single().Monster.NativeAiVars!.LastSeenEnemy);
        var fresh = new NativeMonsterAnimationFixture(nativeType: type, nativeVision: true,
            restoredPhases: decoded.NativeCatacombs!.MonsterPhases);
        var restoredPlayer = RestoreIntoFreshOwner(fresh, decoded);
        var restored = fresh.Simulation.CapturePresentationSnapshot(restoredPlayer, 2);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(restored); AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
        Assert.Equal(SnapshotStateHasher.Compute(DiabloProtocolMapper.ToProtocolSnapshot(source)), SnapshotStateHasher.Compute(wire));
        f.Simulation.AdvanceTick(3, [f.Player]); fresh.Simulation.AdvanceTick(3, [restoredPlayer]);
        var next = fresh.Simulation.CapturePresentationSnapshot(restoredPlayer, 3);
        Assert.Equal(f.Capture(3).RandomState, next.RandomState); Assert.Equal(7, Assert.Single(next.Monsters).Direction);
        var old = checkpoint with { CombatTargets = checkpoint.CombatTargets.Select(value => value with {
            Monster = value.Monster with { NativeAiVars = value.Monster.NativeAiVars! with { LastSeenEnemy = null } },
        }).ToArray() };
        var oldBytes = codec.Serialize(old); Assert.DoesNotContain("LastSeenEnemy", oldBytes);
        Assert.Null(codec.Deserialize(oldBytes).CombatTargets.Single().Monster.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(oldBytes, codec.Serialize(codec.Deserialize(oldBytes)));
    }

    [Fact]
    public void DefaultedCavesSupplementsKeepOldCohortBytesAndMissingMembersStillLoad()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 46);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0));
        DiabloCombatCommandProcessor.BeginNativeRangedAttack(f.Target, "Acid", 0, true);
        var source = f.Capture(0);
        var state = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5) with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            Projectiles = [new(1000, f.Target.EntityId, f.Player.EntityId, 3, 5, 40, 40, 45, 40, 1, AuthoritativeDamageType.Acid, 0, 20) {
                Behavior = AuthoritativeProjectileBehavior.Acid, NativeMissileId = "Acid",
                NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Acid, f.Target),
            }],
        };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(state);
        foreach (var field in new[] { "SpecialHoldTicks", "Charging", "SourceNativeTypeId", "NativeSpriteOffset" }) Assert.DoesNotContain(field, bytes);
        Assert.Null(JsonNode.Parse(bytes)!["CombatTargets"]![0]!["Monster"]!["NativeMeleeCursor"]!["Healing"]);
        Assert.Null(JsonNode.Parse(bytes)!["CombatTargets"]![0]!["Monster"]!["NativeAiVars"]!["GoalVar3"]);
        Assert.Equal(bytes, codec.Serialize(codec.Deserialize(bytes)));
        // Removing the additions' omission/read defaults breaks this exact pre-Caves payload.
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(0, decoded.CombatTargets.Single().Monster.NativeMeleeCursor!.SpecialHoldTicks);
        Assert.False(decoded.CombatTargets.Single().Monster.NativeMeleeCursor!.Healing);
        Assert.False(decoded.CombatTargets.Single().Monster.NativeAiVars!.Charging);
        Assert.Null(decoded.Projectiles.Single().NativeSpriteOffset);
    }

    [Theory]
    [InlineData(76)] [InlineData(85)] [InlineData(89)] [InlineData(101)]
    public void HostAndClientRefuseForgedCavesIdentityBehaviorPhaseAndDamagePairs(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true);
        f.Player.PositionX = type == 89 ? 42 : 45; f.Player.PositionY = 40;
        DiabloSimulationSnapshot source = f.Capture();
        for (ulong tick = 1; source.Projectiles.Count == 0 && tick <= 200; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]); source = f.Capture(tick);
        }
        Assert.NotEmpty(source.Projectiles);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(source);
        AuthoritativeSnapshotValidator.Validate(wire);
        foreach (var fault in new[] { "id", "phase", "damage", "visual" }) {
            var forged = wire.Clone(); var p = forged.Projectiles[0];
            switch (fault) {
            case "id": p.NativeMissileId = "NotANativeMissile"; break;
            case "phase": p.Phase = 1; break;
            case "damage": p.DamageType = type == 89 ? 1 : 0; break;
            case "visual": p.NativeVisual = NativeProjectileVisual.MonsterMagmaBall; break;
            }
            forged.StateSha256 = SnapshotStateHasher.Compute(forged);
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(forged));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: forged)));
        }
    }

    [Theory]
    [InlineData("damage")]
    [InlineData("type")]
    [InlineData("velocity")]
    [InlineData("spell-state")]
    public void CorruptNativeMissilesAreRefusedBeforeRestore(string defect)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 76, combatStats: true);
        f.Player.PositionX = 45; f.Player.PositionY = 40;
        DiabloSimulationSnapshot snapshot = f.Capture();
        for (ulong tick = 1; snapshot.Projectiles.Count == 0 && tick <= 200; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]); snapshot = f.Capture(tick);
        }
        var missile = snapshot.Projectiles.First();
        var invalid = defect switch {
            "damage" => missile with { Damage = -1 },
            "type" => missile with { NativeMonsterMissile = missile.NativeMonsterMissile! with { SourceNativeTypeId = 138 } },
            "velocity" => missile with { VelocityX = missile.VelocityX + 1 },
            _ => missile with { EffectiveSpellLevel = 1 },
        };
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, snapshot, 5) with {
            Projectiles = [invalid], CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
        };
        Assert.Throws<InvalidDataException>(() => new DiabloCohortCodec().Serialize(checkpoint));
        Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.ToProtocolSnapshot(snapshot with { Projectiles = [invalid] }));
    }
    // Caves generation is intentionally unavailable. Exercise exactly the native cohort constructors/validators
    // in a fresh real synthetic owner, without weakening the profile fence or routing through legacy restore.
    private static readonly Func<DiabloCohortCombatTargetState, AuthoritativeCombatTarget> RestoreActor = CohortMethod("CreateCombatTarget")
        .CreateDelegate<Func<DiabloCohortCombatTargetState, AuthoritativeCombatTarget>>();
    private static readonly Func<DiabloProjectileState, AuthoritativeProjectile> RestoreMissile = CohortMethod("CreateProjectile")
        .CreateDelegate<Func<DiabloProjectileState, AuthoritativeProjectile>>();
    private static readonly Func<DiabloSimulationOptions, AuthoritativeWorld?, ulong, DiabloCohortParticipantState, AuthoritativePlayerState> RestorePlayer = CohortMethod("CreatePlayer")
        .CreateDelegate<Func<DiabloSimulationOptions, AuthoritativeWorld?, ulong, DiabloCohortParticipantState, AuthoritativePlayerState>>();
    private static readonly FieldInfo CombatField = typeof(DiabloSimulation).GetField("combatCommands", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static DiabloCombatCommandProcessor Combat(DiabloSimulation simulation) => (DiabloCombatCommandProcessor)CombatField.GetValue(simulation)!;
    private static MethodInfo CohortMethod(string name) => typeof(DiabloSimulation).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    private static AuthoritativePlayerState RestoreIntoFreshOwner(NativeMonsterAnimationFixture fresh, DiabloCohortState decoded)
    {
        var options = new DiabloSimulationOptions(new StoreCatalog(), DiabloModule.Instance.Rules) {
            World = fresh.Simulation.WorldState.World, Items = fresh.NativeWorld.Items, Spells = fresh.NativeWorld.Spells,
        };
        var world = fresh.Simulation.WorldState;
        var player = RestorePlayer(options, world.World, decoded.Tick, decoded.Participants.Single());
        world.CombatTargets.Clear();
        foreach (var actor in decoded.CombatTargets) {
            var target = RestoreActor(actor); world.CombatTargets.Add(target.EntityId, target);
        }
        world.Projectiles.Clear();
        foreach (var missile in decoded.Projectiles) {
            var restored = RestoreMissile(missile); world.Projectiles.Add(restored.EntityId, restored);
        }
        ((DeterministicLegacyRandom)typeof(DiabloSimulation).GetField("random", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(fresh.Simulation)!).Restore(decoded.RandomState);
        Combat(fresh.Simulation).RestoreCohortAllocators(decoded.Allocators.CombatCommand);
        world.ValidateNativePopulationState([player]);
        return player;
    }

}
