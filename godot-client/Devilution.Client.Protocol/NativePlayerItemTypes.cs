using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Native itemdat row identity survives authored item-type bindings (for example Tower Shield and Gothic Plate both use type 7). */
public static class NativePlayerItemTypes
{
    private static readonly int[] Types = Load();

    /** Presentation only: never normalize or mutate the authoritative item state used by saves, commands and hashes. */
    public static int Resolve(ItemStateSnapshot item)
        => (uint)item.ItemIndex < Types.Length && Types[item.ItemIndex] != 0 ? Types[item.ItemIndex] : item.ItemType;

    private static int[] Load()
    {
        using var stream = typeof(NativePlayerItemTypes).Assembly.GetManifestResourceStream("Devilution.Client.Protocol.NativePlayerItems.tsv")
            ?? throw new InvalidDataException("The open native player item table is missing.");
        using var reader = new StreamReader(stream);
        var columns = reader.ReadLine()!.Split('\t');
        var typeColumn = Array.IndexOf(columns, "itemType");
        if (typeColumn < 0) throw new InvalidDataException("The native player item table has no itemType column.");
        var types = new List<int>();
        while (reader.ReadLine() is { } line) {
            if (line.Length == 0) continue;
            var cells = line.Split('\t');
            if (cells.Length != columns.Length) throw new InvalidDataException("The native player item table has an invalid row.");
            // Native ItemType values consumed by GetPlrAnimWeaponId / GetPlrAnimArmorId. Other rows retain legacy handling.
            types.Add(cells[typeColumn] switch {
                "Sword" => 1, "Axe" => 2, "Bow" => 3, "Mace" => 4, "Shield" => 5,
                "LightArmor" => 6, "Helm" => 7, "MediumArmor" => 8, "HeavyArmor" => 9, "Staff" => 10,
                _ => 0,
            });
        }
        return types.ToArray();
    }
}
