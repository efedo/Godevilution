using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class SignedCrownPublicationTests
{
    [Theory]
    [InlineData(64, false, 0)]
    [InlineData(120, true, 68)]
    public void CrownAppliesTheSignedDrawBeforeFixedStealAndPublishesLifeBeforeProcessPlayers(
        int startingLife, bool fixedSteal, int publishedLife)
    {
        var fixture = new NativeMonsterAnimationFixture(11, nativeType: 85);
        var player = fixture.Player;
        player.Life = startingLife;
        player.EnableNativeResourceBases();
        player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 24, MaxDamage = 24, StatFlag = true,
        }));
        player.Equipment.Add(new(0, 2, AuthoritativeItemState.Empty with {
            ItemType = 7, ItemClass = 2, Magical = 2, Identified = true, StatFlag = true,
            Flags = AuthoritativeEquipmentAttackEffectRules.RandomStealLifeFlag,
        }));
        if (fixedSteal)
            player.Equipment.Add(new(1, 3, AuthoritativeItemState.Empty with {
                ItemType = 12, Magical = 1, Identified = true, StatFlag = true,
                Flags = AuthoritativeEquipmentAttackEffectRules.StealLife5Flag,
            }));
        fixture.Target.ArmorClass = 0;
        // PlrHitMonst: hit 0, a fixed 24 HP, critical 34, then
        // GenerateRnd(1536 / 8) = -128 at INT_MIN. Fixed 5% then adds 76.
        var random = new DeterministicLegacyRandom(2557708932);
        var processor = new DiabloCombatCommandProcessor(fixture.Simulation.WorldState, fixture.NativeWorld.Spells,
            new(10, 1, 100), random, playerClasses: fixture.NativeWorld.Classes);
        var result = processor.Execute(player, new DiabloAttackIntent(fixture.Target.EntityId), 2, [player]);
        Assert.True(result.Succeeded);
        Assert.Equal(76 * 64, fixture.Target.HitPointsQ6);
        Assert.Equal(2147483649U, random.State); // The same stream proceeds to the monster's hit sound.

        var snapshot = Snapshot.Parser.ParseFrom(DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(2)).ToByteArray());
        AuthoritativeSnapshotValidator.Validate(snapshot);
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: snapshot));
        Assert.Equal(publishedLife, Assert.Single(model.Snapshot!.Players).Life);
        Assert.NotEqual(DiabloPlayerCombatMode.Death, player.CombatMode);

        processor.AdvanceTick(3, [player]);
        Assert.Equal(publishedLife == 0, player.CombatMode == DiabloPlayerCombatMode.Death);
        Assert.Contains(player.Equipment, entry => entry.Slot == 0 && entry.ItemSeed == 2);
    }
}
