using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task DismissNativeDialogueForInputAsync(Main main)
    {
        if (main.FindChild("CloseNativeDialogue", true, false) is not Button close || !close.IsVisibleInTree()) return;
        ClickControlWithoutFrame(close);
        await Until(() => !close.IsVisibleInTree(), "Native dialogue still covers the next control.", 5);
    }

    private async Task CloseNativeHudTabsAsync(TabContainer sections)
    {
        if (!sections.IsVisibleInTree() || !sections.HasMeta("native_menu_button")
            || sections.GetMeta("native_menu_button").AsGodotObject() is not Button menu) return;
        await WaitForHudControlLayoutAsync(menu, () => GetViewport().GetVisibleRect(), () => { },
            "Close native HUD menu", requireEnabled: true);
        // A service response can already have closed the menu while its layout settled.
        if (sections.IsVisibleInTree()) ClickControlWithoutFrame(menu);
        await Until(() => !sections.IsVisibleInTree(), "The temporary native HUD did not close.", 5);
    }

    private async Task PrepareNativeDepthWorldInputAsync(Main main)
    {
        if (!UsesNativeDepthWorldInput) return;
        await DismissNativeDialogueForInputAsync(main);
        Require(main.ObservedSnapshot!.Players.Single() is { ActiveStoreId: 0, StashOpen: false },
            "Close the active Town service before using the native playfield.");
        await CloseNativeHudTabsAsync((TabContainer)main.FindChild("HudSections", true, false));
        await CloseNativeRightSheetAsync(main);
    }

    private async Task ClickNativePlayfieldAsync(Main main, int x, int y, bool walk)
    {
        await PrepareNativeDepthWorldInputAsync(main);
        await Click(() => NativePlayfieldPoint(main, x, y), walk: walk);
    }

    private bool UsesNativeDepthWorldInput => nativeWarriorTiming is not null
        || System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE") is "NativeQuestJourney" or "NativeQuestResume";

    private Vector2 NativePlayfieldPoint(Main main, int x, int y)
    {
        var point = main.ObservedTileScreenPosition(x, y);
        if (UsesNativeDepthWorldInput)
            Require(main.IsWorldPointer(point), $"Native tile ({x},{y}) at {point} is covered or outside the playable viewport.");
        return point;
    }

    private async Task WithNativeItemPanelAsync(TabContainer sections, HudPresentation hud, Func<Task> use)
    {
        if (!hud.HasNativeHud) {
            await AcceptanceControlLayout.OnPageAsync(() => sections.CurrentTab,
                page => page is int index ? SelectTab(sections, index) : Task.CompletedTask, use, hud.ClearItemSelection);
            return;
        }
        var right = OpenNativeRightSheet(hud);
        var page = sections.IsVisibleInTree() ? sections.CurrentTab : (int?)null;
        try {
            await use();
        } finally {
            hud.ClearItemSelection();
            if (page is int index) {
                await SelectTab(sections, index);
            } else if (right is { } name) {
                await OpenNativeRightSheetAsync(hud, name);
            } else {
                await CloseNativeRightSheetAsync(hud);
                await CloseNativeHudTabsAsync(sections);
            }
        }
    }

    private static string? OpenNativeRightSheet(Node root)
        => IsPresentationControlVisible(root, "NativeInventorySheet") ? "Inventory"
            : IsPresentationControlVisible(root, "NativeSpellbook") ? "Spellbook" : null;

    private async Task OpenNativeRightSheetAsync(Node root, string name)
    {
        if (OpenNativeRightSheet(root) == name) return;
        await ClickPresentationControl(root, $"Native{name}Button");
        await Until(() => OpenNativeRightSheet(root) == name, $"The native {name} did not open.", 5);
    }

    private async Task CloseNativeRightSheetAsync(Node root)
    {
        if (OpenNativeRightSheet(root) is not { } name) return;
        await ClickPresentationControl(root, $"Native{name}Button");
        await Until(() => OpenNativeRightSheet(root) is null, "The native right panel did not close.", 5);
    }

    private async Task<Button> RevealNativeInventoryCellAsync(Main main, int cell)
    {
        await OpenNativeRightSheetAsync(main, "Inventory");
        var button = (Button)main.FindChild($"NativeInventoryCell{cell}", true, false);
        await WaitForHudControlLayoutAsync(button, () => GetViewport().GetVisibleRect(), () => { },
            $"Native inventory cell {cell}", requireEnabled: true);
        return button;
    }

    private async Task ClickEquipmentSlotAsync(Main main, TabContainer sections, uint slot)
    {
        if (main.FindChild($"NativeEquipment{slot}", true, false) is Button native) {
            await OpenNativeRightSheetAsync(main, "Inventory");
            await ClickPresentationButton(native);
        } else {
            await ClickListItem(sections, 1, (ItemList)main.FindChild("EquipmentItems", true, false), checked((int)slot));
        }
    }

    private async Task SelectEquippedItemAsync(Main main, TabContainer sections, EquippedItemSnapshot item)
    {
        var sequence = main.ObservedLastQueuedSequence;
        await ClickEquipmentSlotAsync(main, sections, item.Slot);
        var selection = main.GetChildren().OfType<HudPresentation>().Single().SelectedItemReference;
        Require(main.ObservedLastQueuedSequence == sequence
            && selection is { Location: PlayerItemLocation.Equipment }
            && selection.Slot == item.Slot && selection.StableItemId == item.State.StableItemId,
            $"Equipped slot {item.Slot} did not select item {item.State.StableItemId} without a command. "
            + $"Selection={selection}, queued={main.ObservedLastQueuedIntent} at {main.ObservedLastQueuedSequence}.");
    }

    private async Task DisarmNativeJourneySpellAsync(Main main)
    {
        for (var attempt = 0; attempt < 3 && main.ObservedSpellSourceArmed; attempt++) {
            if (main.ObservedSnapshot?.Players.Single().Life <= 0) return;
            await PressAcceptanceKey(Key.Escape);
        }
        Require(!main.ObservedSpellSourceArmed, "Escape did not return the native pointer to its ordinary action.");
    }

    private async Task VerifyNativeDepthHudAsync(Main main, string directory, string phase)
    {
        if (phase != "TownSmoke" && System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI") != "1") return;
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        Require(hud.HasNativeHud, "The depth journey requires the imported native HUD.");
        var character = (Button)hud.FindChild("NativeCharacterButton", true, false);
        var sheet = (Control)hud.FindChild("NativeCharacterSheet", true, false);
        var map = (Button)hud.FindChild("NativeAutomapButton", true, false);
        Require(!sheet.IsVisibleInTree() && !hud.NativeAutomapVisible, "Native character and automap must start closed.");

        await Click(() => character.GetGlobalRect().GetCenter());
        var characterOpened = sheet.IsVisibleInTree();
        await Click(() => character.GetGlobalRect().GetCenter());
        var characterClosed = !sheet.IsVisibleInTree();

        var draws = hud.NativeAutomapDrawCount;
        await Click(() => map.GetGlobalRect().GetCenter());
        await Until(() => hud.NativeAutomapVisible && hud.NativeAutomapDrawCount > draws,
            "The native automap control did not render the admitted level.");
        var mapOpened = hud.NativeAutomapVisible;
        var tileDraws = hud.NativeAutomapDrawCount - draws;
        await Click(() => map.GetGlobalRect().GetCenter());
        WriteEvidence(directory, phase.ToLowerInvariant() + "-native-hud.json",
            NativeHudJourneyEvidence.Capture(hud.HasNativeHud, characterOpened, characterClosed, mapOpened,
                !hud.NativeAutomapVisible, tileDraws));
    }
}
