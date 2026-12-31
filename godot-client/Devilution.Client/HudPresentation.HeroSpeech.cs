using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Hero lines for refused inventory, belt and stash actions in Classic (inventory.cpp, qol/stash.cpp). */
public partial class HudPresentation
{
    // Automatic moves the host can still refuse, by client sequence, with the line for that refusal.
    private readonly NativeMoveSpeech classicMoveSpeech = new();

    internal event Action<NativeHeroLine>? HeroSpeechRequested;
    internal NativePointerMode? PointerMode => nativePointerMode;
    internal NativeUiSpellInfo? NativeSpellInfo(uint spellId) => nativeUi?.Catalog?.SpellInfo(spellId);

    /** UseItem for a scroll: true when the click or key ends there. */
    internal Func<PlayerItemReference, ItemStateSnapshot, bool>? UseScrollRequested { get; set; }
    /** TryIconCurs over a panel, with the right button when true: true when the click ends there. */
    internal Func<bool, bool>? SpellCursorPanelClick { get; set; }
    internal Func<bool>? SpellCursorArmed { get; set; }
    internal event Action? SpellCursorReleased;
    /** CheckPlrSpell for a right click on a side panel that used no item. */
    internal event Action? PanelSpellRequested;
    private (uint Level, MapPoint Tile)? lastCursorTile;

    /** The world tile the Classic cursor last pointed at on this level. */
    internal MapPoint? LastCursorTile(uint level) => lastCursorTile is { } last && last.Level == level ? last.Tile : null;

    /** RightMouseDown over a panel: TryIconCurs, UseInvItem or UseStashItem, then CheckPlrSpell beside the main panel. */
    private void ClassicPanelRightClick(PlayerItemReference? reference, uint seed, ItemStateSnapshot? item, bool mainPanel = false)
    {
        if (classicCursor.Active || currentPlayer is not { Life: > 0, HeldItem: null, ActiveStoreId: 0 }) return;
        if (NativeInventoryToolActive) {
            if (reference is not null) ApplyNativeItemTarget(reference);
            else {
                ClearSelectedItem();
                SpellCursorPanelClick?.Invoke(true);
            }
            return;
        }
        if (SpellCursorPanelClick?.Invoke(true) == true) return;
        if (reference is not null && item is not null && HandleNativeItemUse(reference, seed, item)) return;
        if (!mainPanel) PanelSpellRequested?.Invoke();
    }

    /** Clicks on the bare parts of a side panel; its slots, buttons and lists take their own. */
    private void HandleClassicSidePanelInput(Control panel, InputEvent input)
    {
        if (!ClassicInterface || !currentClientConnected || input is not InputEventMouseButton { Pressed: true } mouse
            || nativeSpellbook?.IsVisibleInTree() == true && ReferenceEquals(panel, nativeRightPanel)) return;
        if (mouse.ButtonIndex == MouseButton.Right) ClassicPanelRightClick(null, 0, null);
        else if (mouse.ButtonIndex == MouseButton.Left && !NativeInventoryToolActive) SpellCursorPanelClick?.Invoke(false);
    }

    /** The Identify, Repair and Recharge skills open the inventory for their target. */
    internal void OpenInventoryForTool()
    {
        if (nativeInventorySheet is { } sheet && !sheet.IsVisibleInTree()) ShowNativeRightSheet(sheet);
    }

    private void SayHero(NativeHeroSpeech speech, bool specific = false) => HeroSpeechRequested?.Invoke(new(speech, specific));

    /** UseInvItem and UseStashItem: true when the hero refuses the item instead of using it. */
    private bool RefuseClassicItemUse(ItemStateSnapshot item)
    {
        if (!ClassicInterface || NativeHeroSpeechCatalog.RefusedUse(item) is not { } line) return false;
        if (NativeHeroSpeechCatalog.PlaysBookSound(item)) InterfaceSound?.Invoke("sfx/ItemBook");
        HeroSpeechRequested?.Invoke(line);
        return true;
    }

    /** CheckInvCut and CheckStashCut with an automatic move: failure is the line when nothing can be sent. */
    private void SendClassicAutomaticMove(Command? command, NativeHeroSpeech failure, NativeHeroSpeech refused)
    {
        if (command is null) SayHero(failure, specific: true);
        else classicMoveSpeech.Sent(ClassicItemCommand?.Invoke(command) ?? 0, refused);
    }
}
