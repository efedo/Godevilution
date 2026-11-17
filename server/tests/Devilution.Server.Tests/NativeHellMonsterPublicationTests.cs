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

/** Real owners on an installed synthetic floor; native L13-L16 AI depth/rates are compared by the separate archive-free lanes. */
public sealed class NativeHellMonsterPublicationTests
{
    public static IEnumerable<object[]> Families => new[] { 105, 106, 107, 108 }
        .SelectMany(type => new[] { "far", "adjacent", "wounded" }.Select(phase => new object[] { type, null!, phase }))
        .Concat(new[] { new object[] { 106, 89, "far" }, new object[] { 107, 93, "far" } });

    [Theory]
    [MemberData(nameof(Families))]
    [Trait("Category", "Slow")]
    public void HellActionsAndMissilesCrossProjectionWireClientAndFreshOwnedCohortRestore(int type, int? uniqueId, string phase)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, nativeUniqueId: uniqueId, exactNativeStats: true);
        f.Player.PositionX = phase == "far" ? 45 : 41; f.Player.PositionY = 40;
        if (phase == "wounded") f.Target.RestoreHitPointsQ6(f.Target.MaxHitPointsQ6 / 4, f.Target.MaxHitPointsQ6);
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        var model = new AuthoritativeClientModel();
        var checkpointed = new HashSet<(AuthoritativeNativeMonsterMissileKind, AuthoritativeProjectilePhase)>();
        var actions = new HashSet<(AuthoritativeNativeFade, int)>();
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
            var newMissile = source.Projectiles.Any(p => checkpointed.Add((p.NativeMonsterMissile!.Kind, p.Phase)));
            var newAction = actions.Add((f.Target.NativeMeleeCursor?.Fade ?? AuthoritativeNativeFade.None, f.Target.NativeAiVars?.Goal ?? 1));
            if (!newMissile && !newAction) continue;
            var withoutCosmeticCursors = wire.Clone();
            foreach (var monster in withoutCosmeticCursors.Monsters) monster.Animation = null;
            foreach (var missile in withoutCosmeticCursors.Projectiles) missile.NativeAnimation = null;
            Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(withoutCosmeticCursors));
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
            var fresh = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, nativeUniqueId: uniqueId, exactNativeStats: true);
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
        if (phase == "adjacent") {
            Assert.Contains((AuthoritativeNativeMonsterMissileKind.FlashBottom, AuthoritativeProjectilePhase.Travel), checkpointed);
            Assert.Contains((AuthoritativeNativeMonsterMissileKind.FlashTop, AuthoritativeProjectilePhase.Travel), checkpointed);
        }
        if (phase == "wounded") {
            Assert.Contains((AuthoritativeNativeFade.Out, 2), actions);
            Assert.Contains((AuthoritativeNativeFade.In, 1), actions);
        }
    }

    [Fact]
    public void RememberedEnemyTileIsAnOptionalAdditiveSaveMember()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 105, combatStats: true, exactNativeStats: true);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0));
        var state = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, f.Capture(0), 5) with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
        };
        var codec = new DiabloCohortCodec(); var oldBytes = codec.Serialize(state);
        Assert.DoesNotContain("LastSeenEnemy", oldBytes);
        var old = codec.Deserialize(oldBytes);
        Assert.Null(old.CombatTargets.Single().Monster.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(oldBytes, codec.Serialize(old));
        f.Target.RestoreNativeAiVars(f.Target.NativeAiVars! with { LastSeenEnemy = new(60, 50) });
        var remembered = state with { CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }] };
        var bytes = codec.Serialize(remembered); var decoded = codec.Deserialize(bytes);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(60, 50), decoded.CombatTargets.Single().Monster.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(bytes, codec.Serialize(decoded));
        Assert.Equal(oldBytes, codec.Serialize(decoded with { CombatTargets = old.CombatTargets }));
    }

    [Theory] [InlineData(105)] [InlineData(106)] [InlineData(107)] [InlineData(108)]
    public void HellMissileForgeriesAndProjectionOnlyRestoreRemainRejected(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, exactNativeStats: true);
        f.Player.PositionX = 45; f.Player.PositionY = 40;
        DiabloSimulationSnapshot snapshot = f.Capture();
        for (ulong tick = 1; snapshot.Projectiles.Count == 0 && tick <= 300; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]); snapshot = f.Capture(tick);
        }
        var missile = snapshot.Projectiles.First();
        var invalid = missile with { NativeMonsterMissile = missile.NativeMonsterMissile! with { SourceNativeTypeId = 104 } };
        Assert.Throws<InvalidDataException>(() => invalid.NativeMonsterMissile!.ValidateShape(invalid));
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, snapshot, 5) with {
            Projectiles = [invalid], CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
        };
        Assert.Throws<InvalidDataException>(() => new DiabloCohortCodec().Serialize(checkpoint));
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(snapshot);
        foreach (var fault in new[] { "identity", "element", "visual" }) {
            var corrupt = wire.Clone(); var p = corrupt.Projectiles[0];
            if (fault == "identity") p.NativeMissileId = "NotANativeMissile";
            else if (fault == "element") p.DamageType = 0;
            else p.NativeVisual = NativeProjectileVisual.MonsterMagmaBall;
            corrupt.StateSha256 = SnapshotStateHasher.Compute(corrupt);
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(corrupt));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: corrupt)));
        }
        var memory = f.Target.NativeAiVars;
        Assert.Throws<InvalidDataException>(() => f.Simulation.RestoreSnapshot(f.Player, snapshot));
        Assert.Equal(memory, f.Target.NativeAiVars); // Native actors still require the complete, owned cohort path.
    }

    [Theory] [InlineData(106, 0, 0)] [InlineData(108, -27, -61)]
    public void ImpactSpriteOffsetsCrossPublicationAndColdResumeWithoutChangingGameplayIdentity(int type, int offsetX, int offsetY)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, exactNativeStats: true);
        f.Player.PositionX = 60; f.Player.PositionY = 40;
        var charged = type == 106;
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
            40, 40, 45, 40, charged ? 15 : 10, charged ? AuthoritativeDamageType.Lightning : AuthoritativeDamageType.Fire,
            0, charged ? 8U : 14U) {
            Phase = AuthoritativeProjectilePhase.Impact,
            Behavior = charged ? AuthoritativeProjectileBehavior.MonsterChargedBolt : AuthoritativeProjectileBehavior.Fireball,
            NativeMissileId = charged ? "ChargedBolt" : "Fireball", Speed = charged ? 8 : 16, ImpactLifetime = 0,
            PositionX = charged ? 42 : 44, PositionY = charged ? 40 : 41,
            TraveledX = (charged ? 60 : 101) << 16, TraveledY = (charged ? 28 : 51) << 16,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(charged
                ? AuthoritativeNativeMonsterMissileKind.ChargedBolt : AuthoritativeNativeMonsterMissileKind.Fireball, f.Target),
            NativeSpriteOffset = new(offsetX, offsetY),
        };
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var snapshot = f.Capture(0);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(snapshot);
        AuthoritativeSnapshotValidator.Validate(wire);
        var decodedWire = Snapshot.Parser.ParseFrom(wire.ToByteArray());
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: decodedWire));
        var visual = AuthoritativeProjectilePositionProjection.ResolvePresentation(decodedWire.Projectiles.Single(), 0, 1);
        var expected = charged ? new ClientPresentationPosition(42, 40) : new ClientPresentationPosition(41.671875, 39.515625);
        Assert.Equal(expected, visual);
        var withoutCursor = wire.Clone(); withoutCursor.Projectiles.Single().NativeAnimation = null;
        Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(withoutCursor));
        var state = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, snapshot, 5) with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            Corpses = snapshot.Corpses, RandomState = snapshot.RandomState,
            Participants = [NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, snapshot, 5).Participants[0]
                with { PlayerClassBound = false, ItemCatalogBound = false }],
        };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(state); var decoded = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(decoded));
        Assert.Equal(p.NativeSpriteOffset, decoded.Projectiles.Single().NativeSpriteOffset);
        var fresh = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, exactNativeStats: true);
        var player = RestoreIntoFreshOwner(fresh, decoded);
        var resumed = DiabloProtocolMapper.ToProtocolSnapshot(fresh.Simulation.CapturePresentationSnapshot(player, 0));
        AuthoritativeSnapshotValidator.Validate(resumed);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(resumed.ToByteArray())));
        Assert.Equal(expected, AuthoritativeProjectilePositionProjection.ResolvePresentation(resumed.Projectiles.Single(), 0, 1));
        Assert.Equal((p.TraveledX, p.TraveledY), (resumed.Projectiles.Single().TraveledX, resumed.Projectiles.Single().TraveledY));
        var oldState = state with { Projectiles = state.Projectiles.Select(value => value with { NativeSpriteOffset = null }).ToArray() };
        var oldBytes = codec.Serialize(oldState);
        Assert.DoesNotContain("NativeSpriteOffset", oldBytes);
        Assert.Equal(oldBytes, codec.Serialize(codec.Deserialize(oldBytes)));
        Assert.Equal(state.Projectiles, oldState.Projectiles); // Cosmetic offsets are outside gameplay record identity.
        foreach (var fault in new[] { "x", "y", "partial", "phase" }) {
            var corrupt = wire.Clone(); var projectile = corrupt.Projectiles.Single();
            if (fault == "x") projectile.NativeAnimation.SpriteOffsetX = 128;
            else if (fault == "y") projectile.NativeAnimation.SpriteOffsetY = -129;
            else if (fault == "partial") projectile.NativeAnimation.ClearSpriteOffsetY();
            else projectile.Phase = 0;
            corrupt.StateSha256 = SnapshotStateHasher.Compute(corrupt);
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(corrupt));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: corrupt)));
        }
        var invalidSaved = decoded with { Projectiles = decoded.Projectiles.Select(value => value with { NativeSpriteOffset = new(128, 0) }).ToArray() };
        Assert.Throws<InvalidDataException>(() => codec.Serialize(invalidSaved));
    }

    private static readonly Func<DiabloCohortCombatTargetState, AuthoritativeCombatTarget> RestoreActor = CohortMethod("CreateCombatTarget")
        .CreateDelegate<Func<DiabloCohortCombatTargetState, AuthoritativeCombatTarget>>();
    private static readonly Func<DiabloProjectileState, AuthoritativeProjectile> RestoreMissile = CohortMethod("CreateProjectile")
        .CreateDelegate<Func<DiabloProjectileState, AuthoritativeProjectile>>();
    private static readonly Func<DiabloSimulationOptions, AuthoritativeWorld?, ulong, DiabloCohortParticipantState, AuthoritativePlayerState> RestorePlayer = CohortMethod("CreatePlayer")
        .CreateDelegate<Func<DiabloSimulationOptions, AuthoritativeWorld?, ulong, DiabloCohortParticipantState, AuthoritativePlayerState>>();
    private static readonly FieldInfo CombatField = typeof(DiabloSimulation).GetField("combatCommands", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static DiabloCombatCommandProcessor Combat(DiabloSimulation simulation) => (DiabloCombatCommandProcessor)CombatField.GetValue(simulation)!;
    private static MethodInfo CohortMethod(string name) => typeof(DiabloSimulation).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    internal static AuthoritativePlayerState RestoreIntoFreshOwner(NativeMonsterAnimationFixture fresh, DiabloCohortState decoded)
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
