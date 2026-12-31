using Devilution.Protocol.V1;

namespace Devilution.Client;

/** inventory.cpp InvGetItem: with the inventory open a clicked floor item goes to the cursor, the server's held item. */
public partial class HudPresentation
{
    /** The connected host takes to_cursor pickups and placements of its held item. */
    internal bool PlacesServerHeldItem { get; set; }

    /** LeftMouseCmd sends CMD_GOTOGETITEM instead of CMD_GOTOAGETITEM while invflag. */
    internal bool PicksUpToCursor => ClassicInterface && PlacesServerHeldItem && nativeInventorySheet?.IsVisibleInTree() == true;

    /** A click may lift or place: nothing is in flight, and a server-held item is one this host can place. */
    private bool ClassicCanPaste(PlayerSnapshot player)
        => !classicCursor.Waiting && (player.HeldItem is null || PlacesServerHeldItem && classicCursor.Held is not null);
}
