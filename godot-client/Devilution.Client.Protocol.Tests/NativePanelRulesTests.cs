using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePanelRulesTests
{
    [Fact]
    public void CharacterCaptionsOccupyTheNativeLeftAndRightLabelFields()
    {
        var captions = NativeCharacterPanelLayout.Captions.ToDictionary(caption => caption.Text);
        Assert.Equal(new(182, 163, 68, 24), captions["Armor class"].Bounds);
        Assert.Equal(new(182, 191, 68, 24), captions["Chance To Hit"].Bounds);
        Assert.Equal(new(182, 313, 68, 24), captions["Resist lightning"].Bounds);
        Assert.Equal(new(9, 248, 76, 24), captions["Points to distribute"].Bounds);
        Assert.Equal(new(10, 80, 198, 24), captions["Next level"].Bounds);
        Assert.All(captions.Values, caption => {
            Assert.InRange(caption.Bounds.X, 0, NativeHudGeometry.SideWidth);
            Assert.InRange(caption.Bounds.Right, 0, NativeHudGeometry.SideWidth);
            Assert.InRange(caption.Bounds.Bottom, 0, NativeHudGeometry.SideHeight);
        });
        Assert.Equal(4, NativeHudGeometry.StatButtons.Length);
        for (var i = 0; i < 4; i++)
            Assert.True(NativeHudGeometry.StatButtons[i].Contains(157, NativeCharacterPanelLayout.AttributeRows[i] + 12));
    }

    [Theory]
    [InlineData(0, "data/inv/inv")]
    [InlineData(1, "data/inv/inv_rog")]
    [InlineData(2, "data/inv/inv_sor")]
    [InlineData(3, "data/inv/inv_sor")]
    [InlineData(4, "data/inv/inv_rog")]
    [InlineData(5, "data/inv/inv")]
    public void InventoryUsesTheNativeClassVariantAndFortyTiles(uint heroClass, string art)
    {
        Assert.Equal(art, NativeHudGeometry.InventorySheet(heroClass));
        Assert.Equal(new(17, 222, 29, 29), NativeHudGeometry.InventoryCell(0));
        Assert.Equal(new(278, 309, 29, 29), NativeHudGeometry.InventoryCell(39));
        Assert.All(NativeHudGeometry.Equipment, slot => Assert.True(slot.Bottom < NativeHudGeometry.InventoryCell(0).Y));
    }

    [Fact]
    public void DragKeepsExactOwnedIdentityUntilTheDestinationIsChosen()
    {
        var sword = new ItemStateSnapshot { StableItemId = 71, ItemIndex = 23, CreateInfo = 8 };
        var player = new PlayerSnapshot { EntityId = 6, LevelId = 1, Life = 64 };
        player.Inventory.Add(new ItemSnapshot { ItemSeed = 177, State = sword });
        var drag = Assert.IsType<NativeInventoryDrag>(NativeInventoryDrag.Begin(player, PlayerItemLocation.Inventory, 0));
        Assert.Equal(new PlayerItemReference { Location = PlayerItemLocation.Inventory, StableItemId = 71 }, drag.Source());
        Assert.True(drag.CanDrop(player, PlayerItemLocation.Equipment, 4, 14));
        Assert.False(drag.CanDrop(player, PlayerItemLocation.Inventory, 14, 14));
        Assert.True(drag.CanDrop(player, PlayerItemLocation.Inventory, 15, 14));
        Assert.False(drag.CanDrop(player, PlayerItemLocation.Inventory, 40, 14));
        Assert.False(drag.CanDrop(player, PlayerItemLocation.Equipment, 7, 14));

        // A later snapshot reused the list index for a sword of the same kind.
        player.Inventory[0].ItemSeed++;
        Assert.False(drag.CanDrop(player, PlayerItemLocation.Equipment, 4, 14));
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 4, ItemSeed = 177, State = sword });
        var equipped = Assert.IsType<NativeInventoryDrag>(NativeInventoryDrag.Begin(player, PlayerItemLocation.Equipment, 4));
        Assert.True(equipped.CanDrop(player, PlayerItemLocation.Inventory, 1, -1));
        Assert.False(equipped.CanDrop(player, PlayerItemLocation.Equipment, 4, -1));
        player.LevelId++;
        Assert.False(equipped.CanDrop(player, PlayerItemLocation.Inventory, 1, -1));
        player.Life = 0;
        Assert.Null(NativeInventoryDrag.Begin(player, PlayerItemLocation.Equipment, 4));
    }

    [Fact]
    public void SpellbookUsesEffectiveLevelAndTheSameNativeCostAsItsIcon()
    {
        var spell = new AuthoritativeSpellSource("firebolt", "Firebolt (level 2)", 1, 2, CastSourceKind.MemorizedSpell, null);
        var data = new NativeUiSpellInfo(false, 12, 2, 1);
        var rogue = new PlayerSnapshot { LevelId = 1, CharacterClassId = 1, NativeMana = 480 };
        rogue.Equipment.Add(new EquippedItemSnapshot { State = new() { SpellLevelAdd = 1, StatFlag = true } });
        rogue.Equipment.Add(new EquippedItemSnapshot { State = new() { SpellLevelAdd = 2, StatFlag = true, Magical = 1 } });

        Assert.Equal(new(11, 18, 37, 38), NativeSpellbookDetails.Row(0).Icon);
        Assert.Equal(new(50, 37, 251, 16), NativeSpellbookDetails.Row(0).Detail);
        Assert.Equal(new(160, 320, 76, 29), NativeSpellbookDetails.Tab(2));
        Assert.Equal("Firebolt", NativeSpellbookDetails.Title(spell));
        Assert.Equal("Level 3   Mana 7", NativeSpellbookDetails.Describe(spell, rogue, data));
        Assert.Equal(480, NativeSpellbookDetails.ManaCost(spell, rogue, data));
        Assert.Equal(NativeSpellColor.Spell, NativeSpellIconPresentation.Color(spell, rogue, data));
        rogue.NativeMana--;
        Assert.Equal(NativeSpellColor.Invalid, NativeSpellIconPresentation.Color(spell, rogue, data));
        Assert.Equal("Skill", NativeSpellbookDetails.Describe(spell with { Kind = CastSourceKind.Ability }, rogue, data));
    }

    [Fact]
    public void TownGreetingOpensTheRightMenuForTheLocalAdjacentResident()
    {
        var scene = new Snapshot();
        scene.TownerGreetings.Add(new TownerGreetingSnapshot { TownerId = 4, MessageId = 150, PositionX = 62, PositionY = 71 });
        var player = new PlayerSnapshot { EntityId = 3, PositionX = 61, PositionY = 70 };
        var greeting = new DialogueEvent { SourceEntityId = 3, MessageId = 150 };

        Assert.Equal(NativeTownStorePresentation.ForResident(4), NativeTownStorePresentation.ForGreeting(scene, player, greeting));
        greeting.QuestId = 1;
        Assert.Null(NativeTownStorePresentation.ForGreeting(scene, player, greeting));
        greeting.QuestId = 0;
        greeting.SourceEntityId = 4;
        Assert.Null(NativeTownStorePresentation.ForGreeting(scene, player, greeting));
        greeting.SourceEntityId = 3;
        player.PositionX--;
        Assert.Null(NativeTownStorePresentation.ForGreeting(scene, player, greeting));
    }

    [Fact]
    public void StoreMenusUseNativeRolesAndPreferPublishedServiceCapabilities()
    {
        static NativeStoreAction[] Menu(int towner, StoreServicesSnapshot? services)
        {
            var resident = NativeTownStorePresentation.ForResident(towner)!.Value;
            return NativeTownStorePresentation.Actions(resident, resident.StoreId,
                services is null ? null : new StoreSnapshot { StoreId = resident.StoreId, Services = services }).ToArray();
        }

        Assert.Equal([NativeStoreAction.Talk, NativeStoreAction.Buy, NativeStoreAction.Sell, NativeStoreAction.Repair], Menu(0, null));
        Assert.Equal([NativeStoreAction.Talk, NativeStoreAction.Buy], Menu(1, new()));
        Assert.Equal([NativeStoreAction.Talk, NativeStoreAction.Identify], Menu(4, new() { Identify = true }));
        Assert.Equal([NativeStoreAction.Talk, NativeStoreAction.Buy, NativeStoreAction.Sell, NativeStoreAction.Recharge],
            Menu(6, new() { Recharge = true }));
        Assert.Equal([NativeStoreAction.Talk, NativeStoreAction.Stash], Menu(7, null));
        Assert.Equal(new(344, 24, 271, 303), NativeTownStorePresentation.Place(640, 352, list: false));
        Assert.Equal(new(25, 24, 591, 303), NativeTownStorePresentation.Place(640, 352, list: true));
    }
}
