using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePanelRulesTests
{
    [Fact]
    public void CharacterValuesAreInsetInsideTheNativeCharCelFieldRims()
    {
        Assert.Equal(new(14, 17, 140, 18), NativeCharacterPanelLayout.ValueArea(new(9, 14, 150, 24)));
        Assert.Equal(new(258, 166, 47, 18), NativeCharacterPanelLayout.ValueArea(new(253, 163, 57, 24)));
        Assert.Equal(new(140, 315, 35, 18), NativeCharacterPanelLayout.ValueArea(new(135, 312, 45, 24)));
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
        Assert.Equal(new(58, 37, 246, 16), NativeSpellbookDetails.Row(0).Detail);
        Assert.Equal(new(160, 320, 76, 29), NativeSpellbookDetails.Tab(2));
        Assert.Equal("Firebolt", NativeSpellbookDetails.Title(spell));
        Assert.Equal(("Mana: 7", "Level 3", "Damage: 4 - 13"), NativeSpellbookDetails.Describe(spell, rogue, data));
        Assert.Equal(480, NativeSpellbookDetails.ManaCost(spell, rogue, data));
        Assert.Equal(NativeSpellColor.Spell, NativeSpellIconPresentation.Color(spell, rogue, data));
        rogue.NativeMana--;
        Assert.Equal(NativeSpellColor.Invalid, NativeSpellIconPresentation.Color(spell, rogue, data));
        Assert.Equal(("Skill", "", ""), NativeSpellbookDetails.Describe(spell with { Kind = CastSourceKind.Ability }, rogue, data));
        Assert.Equal("Item Repair", NativeSpellbookDetails.Title(spell with { Kind = CastSourceKind.Ability, SpellId = 26 }));
    }

    [Fact]
    public void EnchantedLearnedSpellStaysVisibleAtZeroAndEquipmentCanRestoreIt()
    {
        var spell = new PlayerSpellLevelSnapshot { SpellId = 1, DisplayName = "Firebolt", Level = 1 };
        var player = new PlayerSnapshot { LevelId = 1, NativeMana = 6400, MemorizedSpells = { spell } };
        var snapshot = new Snapshot { Players = { player } };
        var data = new NativeUiSpellInfo(false, 12, 2, 1);

        var castSources = AuthoritativeSpellSourceSelector.GetSources(snapshot);
        var castSource = Assert.Single(castSources);
        Assert.Same(castSource, AuthoritativeSpellSourceSelector.GetSpellbookSource(player, castSources, 1));

        player.MemorizedSpells.Clear();
        spell.Level = 0;
        player.ZeroLevelMemorizedSpells.Add(spell);
        castSources = AuthoritativeSpellSourceSelector.GetSources(snapshot);
        Assert.Empty(castSources);
        var row = Assert.IsType<AuthoritativeSpellSource>(AuthoritativeSpellSourceSelector.GetSpellbookSource(player, castSources, 1));
        Assert.Equal("Firebolt", NativeSpellbookDetails.Title(row));
        Assert.Equal(("Mana: 12", "Level 0", "Unusable"), NativeSpellbookDetails.Describe(row, player, data));
        Assert.Equal(NativeSpellColor.Invalid, NativeSpellIconPresentation.Color(row, player, data, spellbook: true));
        Assert.Null(AuthoritativeSpellSourceSelector.GetSpellbookSource(player, castSources, 2));

        var bonus = new EquippedItemSnapshot { State = new() { StatFlag = true, SpellLevelAdd = 1 } };
        player.Equipment.Add(bonus);
        castSources = AuthoritativeSpellSourceSelector.GetSources(snapshot);
        castSource = Assert.Single(castSources);
        Assert.Same(castSource, AuthoritativeSpellSourceSelector.GetSpellbookSource(player, castSources, 1));
        Assert.Equal("Level 1", NativeSpellbookDetails.Describe(castSource, player, data).Level);

        bonus.State.SpellLevelAdd = -1;
        Assert.Equal("Level 0", NativeSpellbookDetails.Describe(row, player, data).Level);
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

    [Fact]
    public void SpellbookDisplaysNativeHealingDamageAndSpecialCasesWithoutRolling()
    {
        var player = new PlayerSnapshot { CharacterClassId = 0, CharacterLevel = 10,
            Attributes = new() { Magic = new() { Current = 40 } } };
        Assert.Equal("Heals: 25 - 123", NativeSpellbookDetails.Power(2, player, 2));
        Assert.Equal("Damage: 30 - 75", NativeSpellbookDetails.Power(12, player, 2));
        Assert.Equal("Damage: 1 - 11", NativeSpellbookDetails.Power(30, player, 2));
        Assert.Equal("Dmg: 1/3 target hp", NativeSpellbookDetails.Power(36, player, 2));
        Assert.Equal("", NativeSpellbookDetails.Power(7, player, 2));
        Assert.Equal("Unusable", NativeSpellbookDetails.Power(1, player, 0));
    }

    [Fact]
    public void ReconnectReopensAHiddenNativeShopEvenWithTheSameActiveStore()
    {
        Assert.False(NativeTownStorePresentation.ShowAdmittedStore(false, 2, 2, false, false));
        Assert.True(NativeTownStorePresentation.ShowAdmittedStore(true, 2, 2, false, false));
        Assert.False(NativeTownStorePresentation.ShowAdmittedStore(true, 2, 2, true, false));
        Assert.True(NativeTownStorePresentation.ShowAdmittedStore(true, 1, 2, true, false));
        Assert.False(NativeTownStorePresentation.ShowAdmittedStore(true, 2, 2, false, true));
        Assert.False(NativeTownStorePresentation.ShowAdmittedStore(true, 0, 2, false, false));
    }

    [Fact]
    public void SellMatchesTheWireQuoteByItemIdentityAndUsesAOneShotConfirmation()
    {
        var reference = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 1, StableItemId = 200 };
        var item = new ItemStateSnapshot { ItemType = 1, Value = 110, Identified = true, Magical = 1, IdentifiedValue = 180 };
        var stock = new StoreSnapshot { StoreId = 1 };
        Assert.Equal(45U, NativeTownStorePresentation.SalePrice(stock, reference, item));
        stock.Quotes = new() { Items = { new StoreItemServiceQuotes { Item = reference, Sell = new() { Price = 37 } } } };
        stock = StoreSnapshot.Parser.ParseFrom(stock.ToByteArray());
        Assert.NotSame(reference, stock.Quotes.Items[0].Item);
        Assert.Equal(37U, NativeTownStorePresentation.SalePrice(stock, reference, item));
        Assert.Null(NativeTownStorePresentation.SalePrice(stock, new PlayerItemReference(reference) { Slot = 2 }, item));
        Assert.Null(NativeTownStorePresentation.SalePrice(stock, new PlayerItemReference(reference) { StableItemId = 201 }, item));
        Assert.Null(NativeTownStorePresentation.SalePrice(stock, new PlayerItemReference(reference) { Location = PlayerItemLocation.Belt }, item));
        Assert.Null(NativeTownStorePresentation.SalePrice(stock, new PlayerItemReference(reference) { Page = 1 }, item));
        stock.Quotes.Items[0].Sell.RejectReason = CommandRejectReason.NotAllowed;
        Assert.Null(NativeTownStorePresentation.SalePrice(stock, reference, item));
        Assert.Equal(new(431, 74, 86, 33), NativeTownStorePresentation.PriceColumn(new(0, 74, 537, 33), 12));

        var confirm = new NativeSaleConfirmation();
        var offer = new NativeSaleOffer(1, PlayerItemLocation.Inventory, 1, 101, 200, 31, 3, 37);
        Assert.False(confirm.TryConfirm(offer));
        confirm.Open(offer);
        Assert.Equal(offer, confirm.Offer);
        Assert.False(confirm.TryConfirm(offer with { Seed = 102 }));
        confirm.Open(offer);
        Assert.False(confirm.TryConfirm(offer with { Price = 40 }));
        confirm.Open(offer);
        confirm.Cancel();
        Assert.False(confirm.TryConfirm(offer));
        confirm.Open(offer);
        Assert.True(confirm.TryConfirm(offer));
        Assert.False(confirm.TryConfirm(offer));
    }

    [Fact]
    public void TalkUsesNativeGossipAndOnlyLoggedActiveQuestTopicsForTheResident()
    {
        var rock = new QuestSnapshot { QuestId = 3001, Logged = true };
        var king = new QuestSnapshot { QuestId = 3013, Logged = true, Initial = true };
        var veil = new QuestSnapshot { QuestId = 3005, Logged = true, Completed = true };
        var butcher = new QuestSnapshot { QuestId = 3007 };
        var talk = NativeTownDialogue.Topics(4, [king, veil, butcher, rock], 1);
        Assert.Equal("Gossip", talk[0].Caption);
        Assert.True(talk[0].Speech.Scroll);
        Assert.NotEqual("TEXT_STORY1", talk[0].Speech.Symbol);
        Assert.Equal(talk[0], NativeTownDialogue.Topics(4, [], 1)[0]);
        Assert.False(NativeTownDialogue.Speech(150)!.Scroll);
        Assert.Equal("TEXT_INFRA1", talk[1].Speech.Symbol);
        Assert.Equal("The Magic Rock", talk[1].Caption);
        Assert.Equal(2, talk.Count);

        var mushroom = new QuestSnapshot { QuestId = 3002, Logged = true, Variable1 = 5 };
        Assert.Equal("TEXT_MUSH3", NativeTownDialogue.Topics(1, [mushroom], 1)[1].Speech.Symbol);
        Assert.Single(NativeTownDialogue.Topics(6, [mushroom], 1));
        mushroom.Variable1 = 7;
        Assert.Single(NativeTownDialogue.Topics(1, [mushroom], 1));
    }

    [Fact]
    public void TownGossipRollsInNativeOrderAndSupportsEveryGriswoldAdriaPair()
    {
        int[] limits = [11, 9, 8, 9, 11, 11, 8, 10];
        var pairings = new HashSet<(int Griswold, int Adria)>();
        for (var griswold = 0; griswold < 11; griswold++) {
            for (var adria = 0; adria < 11; adria++) {
                var draw = 0;
                var choices = NativeTownDialogue.RollGossipChoices(count => {
                    Assert.Equal(limits[draw], count);
                    return draw++ switch { 0 => griswold, 5 => adria, _ => 0 };
                });
                Assert.Equal(limits.Length, draw);
                var smithTopic = Assert.Single(NativeTownDialogue.Topics(0, [], choices[0]));
                var witchTopic = Assert.Single(NativeTownDialogue.Topics(6, [], choices[6]));
                pairings.Add((smithTopic.Speech.MessageId, witchTopic.Speech.MessageId));
            }
        }
        Assert.Equal(121, pairings.Count);
    }

    [Fact]
    public void QuestTextStopsOnAPressOfEitherButtonIncludingOnTheTextBox()
    {
        // MouseButton.Left = 1, Right = 2, Middle = 3; wheel and side buttons do not stop the text.
        Assert.True(NativeQuestTextScroll.ClickStops(1, pressed: true));
        Assert.True(NativeQuestTextScroll.ClickStops(2, pressed: true));
        Assert.False(NativeQuestTextScroll.ClickStops(1, pressed: false));
        foreach (var other in new[] { 3, 4, 5, 8, 9 })
            Assert.False(NativeQuestTextScroll.ClickStops(other, pressed: true));
    }

    [Fact]
    public void QuestTextScrollsThroughAClippedNativeInset()
    {
        Assert.Equal(new(24, 22, 543, 260), NativeQuestTextScroll.TextArea);
        const int lines = 3;
        var delay = NativeQuestTextScroll.MillisecondsPerPixel(lines, durationSeconds: 6.08);
        Assert.Equal(20, delay);
        Assert.False(NativeQuestTextScroll.HasVisibleText(NativeQuestTextScroll.Top(0, delay), lines));
        var visible = NativeQuestTextScroll.Top(38 * delay, delay);
        Assert.True(NativeQuestTextScroll.HasVisibleText(visible, lines));
        Assert.False(NativeQuestTextScroll.Finished(-113, lines));
        Assert.True(NativeQuestTextScroll.Finished(-114, lines));
        Assert.True(NativeQuestTextScroll.MillisecondsPerPixel(lines, null) > 0);
    }
}
