using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * The host sends its own spell IDs (spells.tsv spell_id), and commands, cast sources and saved quick spells keep them.
 * The native tables (spelldat.tsv, SpellITbl, SpellPages, the spell masks) use SpellID. Convert only to index those.
 */
internal static class NativeSpellIds
{
    internal const uint ChainLightning = 14, Nova = 18;

    private static readonly (uint Host, uint Native)[] Different = [
        (5, 31), (7, 13), (16, 14), (21, 20), (25, 24), (31, 29), (36, 35), (38, 36), (39, 7), (52, 21), (53, 25),
        // Hellfire
        (40, 38), (41, 37), (44, 45), (45, 41), (47, 39), (48, 44), (49, 42), (50, 40),
    ];

    /** spells.tsv native_spell_id. ID 5 is Holy Bolt, except as the class skill Identify. */
    internal static uint ToNative(uint spellId, CastSourceKind kind = CastSourceKind.Unspecified)
    {
        if (spellId == NativeSpellCursor.Identify && kind == CastSourceKind.Ability) return spellId;
        foreach (var (host, native) in Different)
            if (host == spellId) return native;
        return spellId;
    }

    internal static uint ToNative(AuthoritativeSpellSource source) => ToNative(source.SpellId, source.Kind);

    /** An item's spell; the host marks Identify scrolls by their action and leaves their spell 0. */
    internal static uint ToNative(ItemStateSnapshot item)
        => item.ItemActionKind == ItemActionKind.Identify ? NativeSpellCursor.Identify : ToNative((uint)Math.Max(0, item.SpellId));

    /** The host ID of a native spell: the inverse of ToNative. 0 when the host has no such spell. */
    internal static uint ToHost(uint nativeId, CastSourceKind kind = CastSourceKind.Unspecified)
    {
        if (nativeId == NativeSpellCursor.Identify && kind == CastSourceKind.Ability) return nativeId;
        foreach (var (host, native) in Different)
            if (native == nativeId) return host;
        // An ID the host gives to another spell has no host spell of its own.
        foreach (var (host, _) in Different)
            if (host == nativeId) return 0;
        return nativeId;
    }

    /** A cast source's row of the pack's spelldat.tsv data, which starts at Firebolt. */
    internal static NativeUiSpellInfo? Info(IReadOnlyList<NativeUiSpellInfo>? rows, AuthoritativeSpellSource source)
        => rows is not null && ToNative(source) is > 0 and var id && id <= rows.Count ? rows[(int)id - 1] : null;
}

/** Kept out of NativeUiCatalog.cs, which the Native.UiArt importer compiles without the protocol client. */
internal static class NativeUiCatalogSpells
{
    internal static NativeUiSpellInfo? SpellInfo(this NativeUiCatalog catalog, AuthoritativeSpellSource source)
        => NativeSpellIds.Info(catalog.Data.HudLabels?.Spells, source);
}
