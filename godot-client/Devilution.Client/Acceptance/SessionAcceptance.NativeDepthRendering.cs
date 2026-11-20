using Devilution.Protocol;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

/** Per-floor native draw checks for the Warrior depth journey, with PNG captures when windowed. */
public partial class SessionAcceptance
{
    private sealed record NativeWarriorFloorDraw(uint LevelId, string? Location, int FloorDraws, int ContentDraws,
        int ActorDraws, bool NativePlayer, int NativeResidents, int NativeObjects, string? Capture);

    private int nativeWarriorCaptureCount;
    private int nativeWarriorCatacombsDoorDraws;
    private int nativeWarriorCatacombsOperatedObjectDraws;
    private static readonly uint[] NativeCatacombsObjectIds = [5, 6, 7, 42, 43, 53, 54, 57, 58, 59, 60, 68, 69, 70];

    private static bool NativeWarriorVisible => DisplayServer.GetName() != "headless";

    /** The draw-check inputs when the check times out, for the failure message. */
    private static string DescribeNativeWarriorDraw(Main main, bool playerArt)
    {
        var draw = main.ObservedNativeSceneDrawing;
        var player = main.ObservedNativePlayerDrawing;
        return $"settled {Settled(main)}, player L{main.ObservedSnapshot?.Players.Single().LevelId}, scene "
            + (draw is null ? "none" : $"active {draw.NativeSceneActive} L{draw.LevelId} floor {draw.FloorRasterDrawCount} "
                + $"content {draw.ContentRasterDrawCount} actors {draw.ActorDrawCount} missing {draw.MissingAtlasPaths.Count} "
                + $"pack {draw.PackId} matched {draw.IdentityMatched} diagnostic '{draw.Diagnostic}'")
            + (playerArt ? $", player art loaded {player?.IsLoaded} fallback {player?.UsedFallback}" : "");
    }

    private void StartNativeWarriorDrawCapture(Main main)
    {
        StartNativePlayerArtCapture(main);
        StartNativeSceneArtCapture(main);
        StartNativeTownerCapture(main);
        StartNativeObjectCapture(main);
    }

    /**
     * Waits until the current floor draws native scene layers and the native player, then saves
     * a capture when the client has a window. Residents visible from there are counted.
     */
    private async Task<NativeWarriorFloorDraw> VerifyNativeWarriorFloorDrawAsync(Main main, string directory, uint levelId)
    {
        using var timed = NativeWarriorStep("checks", $"L{levelId} draw");
        var playerArt = !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_PLAYER_PACK"));
        var failure = $"L{levelId} did not draw its native scene layers and player.";
        try {
            await Until(() => Settled(main) && main.ObservedSnapshot!.Players.Single().LevelId == levelId
                && main.ObservedNativeSceneDrawing is { NativeSceneActive: true } draw && draw.LevelId == levelId
                && draw.FloorRasterDrawCount > 0 && draw.ContentRasterDrawCount > 0 && draw.ActorDrawCount > 0
                && draw.MissingAtlasPaths.Count == 0
                && (!playerArt || main.ObservedNativePlayerDrawing is { IsLoaded: true, UsedFallback: false })
                && (levelId < NativeWarriorTownWarpDepth || DungeonDrawReady(main, levelId)),
                failure, 15);
        } catch (InvalidOperationException exception) when (exception.Message == failure) {
            throw new InvalidOperationException($"{failure} State: {DescribeNativeWarriorDraw(main, playerArt)}.", exception);
        }
        var scene = main.ObservedNativeSceneDrawing!;
        if (levelId >= NativeWarriorTownWarpDepth)
            Require(!main.ObservedNativeObjectDrawing.Any(item => item.LevelId == levelId && item.GenericFallback
                    && (NativeCavesArtEvidence.RequiresCompleteArt(levelId) || NativeCatacombsObjectIds.Contains(item.NativeObjectId))),
                $"L{levelId} drew a supported dungeon object without native art.");
        var residents = main.ObservedNativeTownerDrawing.Count(resident => resident.NativeArt);
        string? capture = null;
        if (NativeWarriorVisible) {
            capture = $"native-depth-{++nativeWarriorCaptureCount:D2}-L{levelId}.png";
            await Capture(System.IO.Path.Combine(directory, capture));
        }
        var result = new NativeWarriorFloorDraw(levelId, scene.Location, scene.FloorRasterDrawCount,
            scene.ContentRasterDrawCount, scene.ActorDrawCount, main.ObservedNativePlayerDrawing is { UsedFallback: false },
            residents,
            main.ObservedNativeObjectDrawing.Count(item => item.NativeArt && item.LevelId == levelId), capture);
        GD.Print($"Native Warrior L{levelId} drew natively: {result}");
        return result;
    }

    /** Arrival views can contain no objects. The operated object must actually draw after its state changes. */
    private async Task ObserveNativeWarriorOperatedObjectDrawAsync(Main main, ObjectSnapshot value)
    {
        var tick = main.ObservedSnapshot!.Tick;
        await Until(() => main.ObservedNativeObjectDrawing.Any(draw => draw.EntityId == value.EntityId
                && draw.LevelId == value.LevelId && draw.SnapshotTick >= tick && draw.Activated == value.Activated
                && draw.NativeArt && !draw.GenericFallback && draw.AnchorInsideViewport),
            $"Operated native object {value.EntityId} (type {value.NativeObjectId}) on L{value.LevelId} did not draw with native art; "
                + "regenerate the native object pack if it predates theme objects.", 10);
        if (NativeDungeonFamilies.Catacombs.Contains(value.LevelId)) nativeWarriorCatacombsOperatedObjectDraws++;
        var observed = main.ObservedNativeObjectDrawing.Last(draw => draw.EntityId == value.EntityId && draw.NativeArt);
        GD.Print($"Operated native object {value.EntityId} (type {value.NativeObjectId}) on L{value.LevelId} drew natively: "
            + $"tick {observed.SnapshotTick}, frame {observed.NativeFrame}, atlas {observed.AtlasPath}.");
    }

    /** Each dungeon family requires its own bound scene and object atlases before floor evidence is sampled. */
    private static bool DungeonDrawReady(Main main, uint levelId)
        => NativeCavesArtEvidence.MatchesScene(levelId, main.ObservedNativeSceneDrawing?.Location)
            && (string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_OBJECT_PACK"))
                || main.ObservedNativeObjectPack is { IdentityMatched: true, AtlasesReady: true });

    private sealed record NativeWarriorPanels(string Attributes, string SkillSource, uint WeaponSeed,
        uint? SmithItemSeed, uint SmithPrice, uint GoldBefore, uint GoldAfterBuy, uint GoldAfterSell, int NativeResidents,
        string[] Captures);

    /**
     * Uses the Hero, Items and Trade panels as a player would in Town: read the attributes and
     * pick the class skill, move the weapon to the inventory and back, and buy then sell the
     * Smith's cheapest affordable item.
     */
    private async Task<NativeWarriorPanels> VerifyNativeWarriorPanelsAsync(Main main, string directory, bool smoke)
    {
        using var timed = NativeWarriorStep("checks", "panels");
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        var captures = new List<string>();
        async Task Snap(string name)
        {
            if (!NativeWarriorVisible)
                return;
            var file = $"native-panel-{name}.png";
            await Capture(System.IO.Path.Combine(directory, file));
            captures.Add(file);
        }

        // Hero: the attributes match the authoritative player and the class skill is selectable.
        await SelectTab(sections, 0);
        var player = main.ObservedSnapshot!.Players.Single();
        var nativeSheet = main.FindChild("NativeCharacterSheet", true, false) as Control;
        var characterButton = nativeSheet is null ? null : (Button)main.FindChild("NativeCharacterButton", true, false);
        string attributes;
        if (nativeSheet is not null) {
            await Click(() => characterButton!.GetGlobalRect().GetCenter());
            var strength = nativeSheet.GetNode<Label>("NativeStrengthBase");
            var vitality = nativeSheet.GetNode<Label>("NativeVitalityBase");
            await Until(() => nativeSheet.IsVisibleInTree() && strength.Text == player.Attributes.Strength.Base.ToString()
                && vitality.Text == player.Attributes.Vitality.Base.ToString(),
                "The native character sheet did not show the authoritative base Strength and Vitality.", 5);
            attributes = $"Strength {strength.Text}  Vitality {vitality.Text}";
        } else {
            attributes = sections.GetChild(0).FindChildren("*", nameof(Label), true, false).OfType<Label>()
                .Single(label => label.Text.StartsWith("Attributes", StringComparison.Ordinal)).Text;
            Require(attributes.Contains($"Strength {player.Attributes.Strength.Base}", StringComparison.Ordinal)
                && attributes.Contains($"Vitality {player.Attributes.Vitality.Base}", StringComparison.Ordinal),
                $"The Hero panel shows \"{attributes}\" for the authoritative attributes {player.Attributes}.");
        }
        string skill;
        if (main.FindChild("NativeSpellbookButton", true, false) is Button) {
            await OpenNativeRightSheetAsync(main, "Spellbook");
            var ability = (Button)main.FindChild("NativeSpellRow0", true, false);
            skill = ((Label)main.FindChild("NativeSpellTitle0", true, false)).Text;
            Require(!ability.Disabled && skill.Length > 0, "The native Spellbook did not offer the class skill.");
            var expected = AuthoritativeSpellSourceSelector.GetSources(main.ObservedSnapshot)
                .Single(source => source.Kind == CastSourceKind.Ability && source.SpellId == player.AbilitySpellId);
            await ClickPresentationButton(ability);
            Require(main.ObservedReadiedSpell == expected.Key && !main.ObservedSpellSourceArmed,
                "The native Spellbook did not ready the class skill for right-click.");
        } else {
            var sources = (ItemList)main.FindChild("SpellSources", true, false);
            Require(sources.ItemCount > 0, "The Hero panel lists no class skill or spell source.");
            await ClickListItem(sections, 0, sources, 0);
            Require(sources.IsSelected(0), "Selecting the first Hero spell source did not select it.");
            skill = sources.GetItemText(0);
            Require(main.ObservedSpellSourceArmed, "Picking the class skill did not arm left-click targeting.");
        }
        await Snap("hero");
        // The temporary spell list still arms the left-click item cursor.
        await DisarmNativeJourneySpellAsync(main);
        if (characterButton is not null)
            await Click(() => characterButton.GetGlobalRect().GetCenter());

        // Items: the equipped weapon moves into the inventory grid and back through the real panel.
        var weapon = player.Equipment.Single(item => item.Slot == 4).Clone();
        await SubmitNativeWarriorCommandAsync(main, "Unequip the weapon to the inventory", async () => {
            await SelectEquippedItemAsync(main, sections, weapon);
            await ClickGridCell(main, sections, 1, "InventoryGrid", FindInventorySpace(main.ObservedSnapshot!.Players.Single(), weapon.State));
        }, Command.IntentOneofCase.MoveItemRequested);
        await Until(() => main.ObservedSnapshot!.Players.Single() is { } moved
                && moved.Equipment.All(item => item.Slot != 4)
                && moved.Inventory.Any(item => item.ItemSeed == weapon.ItemSeed && item.State.StableItemId == weapon.State.StableItemId),
            "The unequipped weapon did not reach the inventory.", 5);
        await Snap("items");
        await SubmitNativeWarriorCommandAsync(main, "Re-equip the weapon", async () => {
            await SelectInventoryItem(main, sections, weapon.State.StableItemId, weapon.ItemSeed);
            await ClickEquipmentSlotAsync(main, sections, weapon.Slot);
        }, Command.IntentOneofCase.MoveItemRequested);
        await Until(() => main.ObservedSnapshot!.Players.Single().Equipment.Any(item => item.Slot == 4 && item.ItemSeed == weapon.ItemSeed),
            "The weapon did not return to the hand slot.", 5);

        // Trade: buy the Smith's cheapest affordable item, then sell it back to him.
        await OpenNativeJourneyShopAsync(main, sections, 0, 1, "OpenSmith", verifyDialogue: smoke);
        // Standing at the Smith, he and his neighbours are drawn with native resident art when its pack is set.
        var residentArt = !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable(NativeTownerAssets.ManifestEnvironmentVariable));
        var residents = 0;
        await Until(() => (residents = main.ObservedNativeTownerDrawing.Count(resident => resident.NativeArt)) > 0 || !residentArt,
            "Town residents near the Smith were not drawn with native art.", 5);
        var goldBefore = main.ObservedSnapshot!.Players.Single().Gold;
        var stock = main.ObservedSnapshot.ActiveStore!.Items.OrderBy(item => item.StoreSlot).ToArray();
        var cheapest = stock.Select((item, index) => (Item: item, Index: index))
            .Where(entry => entry.Item.Price <= goldBefore).OrderBy(entry => entry.Item.Price).FirstOrDefault();
        Require(!smoke || cheapest.Item is not null, "Town Smoke needs an affordable Smith offer to verify a buy and sell.");
        uint? bought = null;
        var goldAfterBuy = goldBefore;
        var goldAfterSell = goldBefore;
        if (cheapest.Item is { } row) {
            var carriedSeeds = main.ObservedSnapshot.Players.Single().Inventory.Select(item => item.ItemSeed).ToHashSet();
            await SubmitNativeWarriorCommandAsync(main, "Buy from the Smith", async () => {
                await SelectNativeJourneyOfferAsync(main, sections, cheapest.Index);
                await SubmitNativeJourneyOfferAsync(main, sections);
            });
            await Until(() => main.ObservedSnapshot!.Players.Single().Gold == goldBefore - row.Price,
                "The Smith purchase did not debit its price.", 5);
            var purchased = main.ObservedSnapshot!.Players.Single().Inventory
                .Single(item => item.State.StableItemId == row.State.StableItemId && !carriedSeeds.Contains(item.ItemSeed));
            bought = purchased.ItemSeed;
            goldAfterBuy = main.ObservedSnapshot.Players.Single().Gold;
            await Snap("trade");
            await SubmitNativeWarriorCommandAsync(main, "Sell to the Smith", async () => {
                if (IsPresentationControlVisible(main, "NativeTownStore")) {
                    await ClickPresentationControl(main, "NativeStoreBack");
                    await ClickPresentationControl(main, "NativeStoreSell");
                    var hud = main.GetChildren().OfType<HudPresentation>().Single();
                    var list = (ItemList)main.FindChild("NativeStoreItems", true, false);
                    var index = -1;
                    await Until(() => (index = hud.NativeShopCarriedItemRow(purchased.ItemSeed, purchased.State.StableItemId))
                            >= 0 && index < list.ItemCount,
                        $"The native Smith's sell list did not show item {purchased.State.StableItemId} (seed {purchased.ItemSeed}).", 5);
                    await ClickVisibleListItem(list, index);
                    await ClickPresentationControl(main, "NativeStoreSubmit");
                    await ClickPresentationControl(main, "NativeStoreConfirmSale");
                } else {
                    var sell = AuthoredDescendantButtons(sections.GetChild(2))
                        .Single(button => button.Text.StartsWith("Sell", StringComparison.Ordinal));
                    await SelectInventoryItem(main, sections, purchased.State.StableItemId, purchased.ItemSeed);
                    await RevealControl(sections, 2, sell);
                    await Until(() => !sell.Disabled, "Selling the selected item stayed disabled.", 5);
                    await Click(sell.GetGlobalRect().GetCenter());
                }
            }, Command.IntentOneofCase.SellItemRequested);
            await Until(() => main.ObservedSnapshot!.Players.Single() is { } seller
                    && seller.Gold > goldAfterBuy && seller.Inventory.All(item => item.ItemSeed != purchased.ItemSeed),
                "The Smith did not buy the item back.", 5);
            goldAfterSell = main.ObservedSnapshot!.Players.Single().Gold;
        } else {
            await Snap("trade");
        }
        await SubmitNativeWarriorCommandAsync(main, "Close the Smith", () => CloseNativeJourneyShopAsync(main, sections));
        await PrepareNativeDepthWorldInputAsync(main);
        GD.Print($"Native Warrior panels passed: skill={skill}; smith={bought?.ToString() ?? "none affordable"}; gold={goldBefore}->{goldAfterBuy}->{goldAfterSell}");
        return new NativeWarriorPanels(attributes, skill, weapon.ItemSeed, bought, cheapest.Item?.Price ?? 0,
            goldBefore, goldAfterBuy, goldAfterSell, residents, captures.ToArray());
    }

    private sealed record NativeWarriorControls(bool SpellDisarmed, int ClickWalkX, int ClickWalkY, bool ClickWalked,
        string HeldWalkKey, int HeldWalkTiles, int Brightness, double? DarkLuminance, double? BrightLuminance);

    /**
     * A floor click after the Hero step's Escape walks, held WASD keeps walking,
     * and G / Shift+G step the native brightness.
     */
    private async Task<NativeWarriorControls> VerifyNativeWarriorControlsAsync(Main main, string directory)
    {
        using var timed = NativeWarriorStep("checks", "controls");
        Require(!main.ObservedSpellSourceArmed, "Town movement still has the class skill armed.");

        // A floor click two or three tiles away walks there along a native path.
        var snapshot = main.ObservedSnapshot!;
        var player = snapshot.Players.Single();
        var geometry = DepthGeometry(main, 0);
        var occupied = snapshot.Objects.Where(item => item.LevelId == 0).Select(item => (item.PositionX, item.PositionY))
            .Concat(snapshot.WorldItems.Where(item => item.LevelId == 0).Select(item => (item.PositionX, item.PositionY)))
            .Concat(snapshot.Monsters.Where(item => item.LevelId == 0).Select(item => (item.PositionX, item.PositionY)))
            .Concat(AuthoritativeWorldDestinationSelector.GetDestinations(snapshot).Select(item => (item.X, item.Y)))
            .Concat(geometry.WarpTriggers.Select(item => (item.TriggerX, item.TriggerY))).ToHashSet();
        bool Open(int x, int y) => x >= 0 && y >= 0 && x < geometry.Width && y < geometry.Height
            && !geometry.BlockedCells.Contains(y * geometry.Width + x)
            && !geometry.StaticObjectBlockedCells.Contains(y * geometry.Width + x) && !occupied.Contains((x, y));
        var walk = Enumerable.Range(-3, 7)
            .SelectMany(dx => Enumerable.Range(-3, 7).Select(dy => (X: player.PositionX + dx, Y: player.PositionY + dy)))
            .Where(cell => Math.Max(Math.Abs(cell.X - player.PositionX), Math.Abs(cell.Y - player.PositionY)) >= 2
                && Open(cell.X, cell.Y) && Open((cell.X + player.PositionX) / 2, (cell.Y + player.PositionY) / 2)
                && main.IsWorldPointer(main.ObservedTileScreenPosition(cell.X, cell.Y)))
            .OrderByDescending(cell => Math.Abs(cell.X - player.PositionX) + Math.Abs(cell.Y - player.PositionY)).First();
        await SubmitNativeWarriorCommandAsync(main, "Walk to a clicked floor tile", () => ClickWorld(main, walk.X, walk.Y));
        await Until(() => main.ObservedSnapshot!.Players.Single() is { } walker
                && walker.PositionX == walk.X && walker.PositionY == walk.Y && Settled(main),
            $"A left click on floor tile ({walk.X}, {walk.Y}) did not walk there.", 10);

        // Holding a WASD key keeps walking until it is released.
        var heldKey = "none";
        var heldTiles = 0;
        var heldTrace = new List<string>();
        foreach (var key in new[] { Key.W, Key.S, Key.A, Key.D }) {
            var start = main.ObservedSnapshot!.Players.Single();
            GetViewport().GuiReleaseFocus();
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
            await WaitTicksWhile(main, () => main.ObservedSnapshot!.Players.Single() is { } held
                && Math.Max(Math.Abs(held.PositionX - start.PositionX), Math.Abs(held.PositionY - start.PositionY)) < 3, 3);
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            await Until(() => Settled(main), "The held walk did not stop after the key was released.", 5);
            var end = main.ObservedSnapshot!.Players.Single();
            var tiles = Math.Max(Math.Abs(end.PositionX - start.PositionX), Math.Abs(end.PositionY - start.PositionY));
            heldTrace.Add($"{key} ({start.PositionX},{start.PositionY})->({end.PositionX},{end.PositionY}) {main.ObservedCommandResult?.Status}/{main.ObservedCommandResult?.RejectReason}");
            if (tiles > heldTiles) {
                heldTiles = tiles;
                heldKey = key.ToString();
            }
            if (heldTiles >= 3)
                break;
        }
        Require(heldTiles >= 3, $"Holding a WASD key walked at most {heldTiles} tiles: {string.Join("; ", heldTrace)}.");

        // G brightens by one native step per press and Shift+G restores the native palette.
        double? dark = null;
        double? bright = null;
        if (NativeWarriorVisible)
            dark = await CaptureWorldLuminance(main, System.IO.Path.Combine(directory, "native-brightness-0.png"));
        for (var step = 0; step < 10; step++)
            await PressAcceptanceKey(Key.G);
        var brightness = main.ObservedWorldBrightness;
        Require(brightness == 50, $"Ten G presses set brightness {brightness}, not 50.");
        if (NativeWarriorVisible) {
            bright = await CaptureWorldLuminance(main, System.IO.Path.Combine(directory, "native-brightness-50.png"));
            Require(bright > dark, $"Brightness 50 did not brighten the world ({dark} -> {bright}).");
        }
        for (var step = 0; step < 10; step++) {
            GetViewport().GuiReleaseFocus();
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.G, PhysicalKeycode = Key.G, ShiftPressed = true, Pressed = true });
            await Frame();
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.G, PhysicalKeycode = Key.G, ShiftPressed = true, Pressed = false });
            await Frame();
        }
        Require(main.ObservedWorldBrightness == 0, "Shift+G did not return to the native palette.");
        var result = new NativeWarriorControls(true, walk.X, walk.Y, true, heldKey, heldTiles, brightness, dark, bright);
        GD.Print($"Native Warrior controls passed: {result}");
        return result;
    }

    /** Saves a capture and returns the world area's mean luminance. */
    private async Task<double> CaptureWorldLuminance(Main main, string path)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        Require(image.SavePng(path) == Error.Ok, "Could not save visible acceptance evidence.");
        var area = ((Control)main.FindChild("WorldArea", true, false)).GetGlobalRect();
        var total = 0.0;
        var count = 0;
        for (var y = (int)area.Position.Y; y < (int)area.End.Y; y += 4) {
            for (var x = (int)area.Position.X; x < (int)area.End.X; x += 4) {
                var color = image.GetPixel(x, y);
                total += 0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B;
                count++;
            }
        }
        return count == 0 ? 0 : total / count;
    }

    /** The protocol owns bounded TooLate retries; only the terminal receipt settles this input. */
    private async Task SubmitNativeWarriorCommandAsync(Main main, string action, Func<Task> submit,
        Command.IntentOneofCase? expected = null)
    {
        var sequence = main.ObservedCommandResult?.ClientSequence ?? 0;
        await submit();
        var intentSequence = main.ObservedLastQueuedIntentSequence;
        if (expected is { } intent)
            Require(intentSequence > sequence && main.ObservedLastQueuedIntent == intent,
                $"{action} expected {intent}, queued {main.ObservedLastQueuedIntent} at {intentSequence}.");
        await Until(() => main.ObservedCommandResult is { } result && result.ClientSequence > sequence
            && (expected is null || main.ObservedReceiptMatchesIntent(result, intentSequence))
            && main.ObservedPendingCommandCount == 0
            && main.ObservedSnapshot!.Tick >= result.AppliedTick && Settled(main), $"{action} did not settle.", 10);
        var receipt = main.ObservedCommandResult!;
        Require(main.ObservedCommandWasApplied, $"{action}: {receipt.Status}/{receipt.RejectReason}.");
    }
}
