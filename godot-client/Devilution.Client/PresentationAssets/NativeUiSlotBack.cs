namespace Devilution.Client.PresentationAssets;

/** InvDrawSlotBack's colour tables; Native.UiArt compiles every NativeUi*.cs without the protocol client. */
internal static class NativeUiSlotBack
{
    private const int Gray = 240, Beige = 160, Blue = 176, Yellow = 192; // PAL16_*
    private static readonly byte[][] SlotBackTables = [SlotBackTable(Beige), SlotBackTable(Blue), SlotBackTable(Yellow)];

    /** InvDrawSlotBack: the grey ramp of the sheet turns beige, blue for a magic item or yellow for a unique one. */
    private static byte[] SlotBackTable(int ramp)
    {
        var table = new byte[256];
        for (var i = 0; i < 256; i++) table[i] = (byte)(i >= Gray ? i - (Gray - ramp - 1) : i);
        return table;
    }

    internal static ReadOnlyMemory<byte> Find(string id) => id switch {
        "slot/item" => SlotBackTables[0], "slot/magic" => SlotBackTables[1], "slot/unique" => SlotBackTables[2], _ => default,
    };
}
