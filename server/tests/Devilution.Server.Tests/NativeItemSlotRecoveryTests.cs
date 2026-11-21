using Devilution.Client.Acceptance;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeItemSlotRecoveryTests
{
    [Fact]
    public async Task PickedUpGoldStaysGoneWhenItsNativeSlotAndEntityPublishAnIdentifyScroll()
    {
        const uint entity = 1073741825, oldSeed = 231948336, newSeed = 251598481;
        const uint goldId = 25, identifyId = 2134;
        const int depth = 5, goldAmount = 48;
        var source = new NativeShrineTestFixture(depth, 0, productionItemBindings: true);
        var hero = Hero(source);
        var gold = source.Items.Generate(goldId, oldSeed) with { Value = goldAmount, IdentifiedValue = goldAmount, StatFlag = true };
        source.World.AddWorldItem(new(entity, depth, 49, 51, oldSeed, goldAmount, gold));
        var pool = source.World.CaptureCathedralItems()!.Levels.Single();
        var slot = Assert.Single(pool.SlotEntityBindings, value => value.EntityId == entity).Slot;
        Assert.Equal(oldSeed, pool.Items[slot].Seed);
        Assert.True(NativePickedUpItemIdentity.IsOnFloor(Build(source, hero, 0), oldSeed, goldId));

        var pickup = source.Simulation.Execute(hero, new DiabloPickupWorldItemIntent(entity), 1, [hero]);
        Assert.True(pickup.Succeeded, pickup.Failure?.ToString());
        Assert.Equal((uint)goldAmount, hero.Gold);
        Assert.DoesNotContain(entity, source.World.WorldItems.Keys);
        var codec = new DiabloCohortCodec();
        var emptySlot = codec.Deserialize(codec.Serialize(NativeShrineHostPublicationTests.Checkpoint(source, hero,
            source.Simulation.CaptureSnapshot(hero, 1), depth))).CathedralItems!.Levels.Single(value => value.LevelId == depth);
        Assert.DoesNotContain(slot, emptySlot.ActiveItemIds.Take(emptySlot.ActiveItemCount));
        Assert.Equal(0U, emptySlot.SlotEntityBindings[slot].EntityId);
        Assert.Equal((oldSeed, 11), (emptySlot.Items[slot].Seed, emptySlot.Items[slot].ItemType));

        // A different native item is allowed to reuse an inactive slot and the
        // projected entity ID. The pickup identity is the seed and stable item ID.
        var identify = source.Items.Generate(identifyId, newSeed);
        source.World.AddWorldItem(new(entity, depth, 49, 51, newSeed, (uint)identify.IdentifiedValue, identify));
        var saved = source.Simulation.CaptureSnapshot(hero, 1);
        var bytes = codec.Serialize(NativeShrineHostPublicationTests.Checkpoint(source, hero, saved, depth));
        var decoded = codec.Deserialize(bytes);
        var replacement = Assert.Single(decoded.WorldItems);
        Assert.Equal((entity, newSeed, identifyId, 0), (replacement.EntityId, replacement.ItemSeed,
            replacement.State.StableItemId, replacement.State.SpellId));
        var retainedPool = decoded.CathedralItems!.Levels.Single(value => value.LevelId == depth);
        Assert.Equal(entity, retainedPool.SlotEntityBindings[slot].EntityId);
        Assert.Equal((newSeed, 5), (retainedPool.Items[slot].Seed, retainedPool.Items[slot].SpellId));

        var fresh = new NativeShrineTestFixture(depth, 0, productionItemBindings: true,
            restoredItems: decoded.CathedralItems with { Levels = [retainedPool] });
        var restoredHero = Hero(fresh);
        fresh.Simulation.RestoreSnapshot(restoredHero, saved with {
            Player = Assert.Single(decoded.Participants).Player, WorldItems = decoded.WorldItems,
        });
        var runtime = fresh.Simulation.CreateRuntime(DiabloPlayerTemplate.CreateDefault(0, 6400, 0, depth));
        runtime.AddParticipant("slot-recovery", restoredHero);
        restoredHero.LastAppliedTick = Assert.Single(decoded.Participants).LastAppliedTick;
        Assert.Equal(bytes, codec.Serialize(NativeShrineHostPublicationTests.Checkpoint(fresh, restoredHero,
            fresh.Simulation.CaptureSnapshot(restoredHero, 1), depth)));

        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(1,
            tick => Build(fresh, restoredHero, tick), runtime.AdvanceTo);
        await host.ConnectAsync();
        foreach (var published in new[] { host.Model.Snapshot!, await host.PollAsync(21) }) {
            var item = Assert.Single(published.WorldItems, value => value.EntityId == entity);
            Assert.Equal(ItemActionKind.Identify, item.State.ItemActionKind);
            Assert.Equal(0, item.State.SpellId);
            Assert.True(NativePickedUpItemIdentity.IsOnFloor(published, newSeed, identifyId));
            Assert.False(NativePickedUpItemIdentity.IsOnFloor(published, oldSeed, goldId));
        }
        Assert.Equal(21UL, host.Model.Snapshot!.Tick);
        Assert.Null(host.Server.LastClientFailure);
    }

    private static AuthoritativePlayerState Hero(NativeShrineTestFixture fixture)
        => new(0, 0, 6400, 0, 0, PlayerAttributesState.Zero, [], Enumerable.Repeat(-1, 40).ToArray(),
            [], 50, 51, 6400, 1, 5, 0, playerClass: fixture.Classes.GetRequired(0), items: fixture.Items) { EntityId = 1 };

    private static Snapshot Build(NativeShrineTestFixture fixture, AuthoritativePlayerState hero, ulong tick)
        => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Simulation.CapturePresentationSnapshot(hero, tick),
            items: fixture.Items, spells: fixture.Spells);
}
