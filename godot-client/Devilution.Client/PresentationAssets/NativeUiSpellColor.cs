namespace Devilution.Client.PresentationAssets;

internal enum NativeSpellColor { Skill, Spell, Scroll, Charges, Invalid }

internal static class NativeUiSpellColor
{
    private static readonly byte[][] Tables = Enum.GetValues<NativeSpellColor>().Select(Build).ToArray();

    internal static string Id(NativeSpellColor color) => color switch {
        NativeSpellColor.Skill => "spell/skill",
        NativeSpellColor.Spell => "spell/spell",
        NativeSpellColor.Scroll => "spell/scroll",
        NativeSpellColor.Charges => "spell/charges",
        _ => "spell/invalid",
    };

    internal static ReadOnlyMemory<byte> Find(string id) => id switch {
        "spell/skill" => Tables[(int)NativeSpellColor.Skill],
        "spell/spell" => Tables[(int)NativeSpellColor.Spell],
        "spell/scroll" => Tables[(int)NativeSpellColor.Scroll],
        "spell/charges" => Tables[(int)NativeSpellColor.Charges],
        "spell/invalid" => Tables[(int)NativeSpellColor.Invalid],
        _ => default,
    };

    /** spell_icons.cpp SetSpellTrans, in native palette indices. */
    private static byte[] Build(NativeSpellColor kind)
    {
        const int yellow8 = 144, beige = 160, blue = 176, yellow = 192, orange = 208, gray = 240;
        var table = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        table[255] = 0;
        if (kind == NativeSpellColor.Skill) return table;

        var ramp = kind switch {
            NativeSpellColor.Spell => blue, NativeSpellColor.Scroll => beige,
            NativeSpellColor.Charges => orange, _ => gray,
        };
        for (var i = 0; i < 3; i++) table[yellow8 + i] = (byte)(ramp + 1 + 2 * i);
        for (var j = 0; j < 16; j++) {
            var value = (byte)(kind == NativeSpellColor.Invalid && j == 15 ? 0 : ramp + j);
            table[beige + j] = table[yellow + j] = table[orange + j] = value;
        }
        return table;
    }
}
