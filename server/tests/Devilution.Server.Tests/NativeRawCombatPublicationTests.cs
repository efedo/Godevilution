using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Server.Snapshots;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeRawCombatPublicationTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task NativeNegativeDamageCanPublishAndRestoreAboveTheInitialMaximum(bool jester)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 85, combatStats: true);
        var random = new DeterministicLegacyRandom(jester ? 2557708932U : 4203210069U);
        var rules = new AuthoritativeCombatRules(10, 1, 100, gameVariant: jester ? DiabloGameVariant.Hellfire : DiabloGameVariant.Diablo);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        if (jester) {
            f.Target.ArmorClass = 0;
            f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
            f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
                ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
                HellfireDamageArmorFlags = AuthoritativeEquipmentIncomingDamageRules.JestersFlag,
            }));
            Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1, [f.Player]).Succeeded);
        } else {
            f.Target.MinDamage = f.Target.MaxDamage = 1;
            f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
            f.Player.Equipment.Add(new(0, 1, AuthoritativeItemState.Empty with {
                StatFlag = true, Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
            }));
            processor.AdvanceTick(1, [f.Player]);
        }
        var expected = jester ? 6432 : 6464;
        Assert.Equal(expected, f.Target.HitPointsQ6);
        var source = f.Capture(1);
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(source with { Tick = tick });
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(1, Build, _ => { });
        await host.ConnectAsync();
        var wire = Snapshot.Parser.ParseFrom(host.Model.Snapshot!.ToByteArray());
        AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire));
        Assert.Equal((expected, 6400), (Assert.Single(wire.Monsters).HitPointsQ6, wire.Monsters[0].MaxHitPointsQ6));
        Assert.Equal(expected, Assert.Single(DiabloProtocolMapper.FromProtocolSnapshot(wire).Monsters).HitPointsQ6);
        var withoutCosmetics = wire.Clone();
        withoutCosmetics.Monsters[0].ClearNativeMonsterType();
        withoutCosmetics.Monsters[0].ClearNativeUniqueType();
        withoutCosmetics.Monsters[0].Animation = null;
        Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(withoutCosmetics));
        AuthoritativeSnapshotValidator.Validate(withoutCosmetics);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: withoutCosmetics));
        var zeroMaximum = withoutCosmetics.Clone();
        zeroMaximum.Monsters[0].MaxHitPoints = 0;
        zeroMaximum.Monsters[0].MaxHitPointsQ6 = 0;
        zeroMaximum.StateSha256 = SnapshotStateHasher.Compute(zeroMaximum);
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(zeroMaximum));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: zeroMaximum)));
        var authored = withoutCosmetics.Clone();
        authored.Monsters[0].NativeInitializationPresent = false;
        authored.StateSha256 = SnapshotStateHasher.Compute(authored);
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(authored));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: authored)));
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5) with {
            CombatTargets = [new(f.Target.CaptureCohortState(), null, false) { NativeInitialization = f.Target.NativeInitialization }],
            Corpses = source.Corpses, RandomState = random.State,
            Participants = [NativeShrineHostPublicationTests.Checkpoint(f.NativeWorld, f.Player, source, 5).Participants[0]
                with { PlayerClassBound = false, ItemCatalogBound = false }],
        };
        checkpoint = checkpoint with { Allocators = checkpoint.Allocators with { CombatCommand = processor.CaptureCohortAllocators() } };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(checkpoint);
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(bytes, codec.Serialize(decoded));
        var fresh = new NativeMonsterAnimationFixture(5, nativeType: 85, combatStats: true);
        var restoredPlayer = NativeHellMonsterPublicationTests.RestoreIntoFreshOwner(fresh, decoded);
        var resumed = fresh.Simulation.CapturePresentationSnapshot(restoredPlayer, 1);
        Assert.Equal((expected, 6400), (Assert.Single(resumed.Monsters).HitPointsQ6, resumed.Monsters[0].MaxHitPointsQ6));
        AuthoritativeSnapshotValidator.Validate(DiabloProtocolMapper.ToProtocolSnapshot(resumed));
    }
}
