using System.Text.Json.Serialization;

namespace Devilution.Diablo;

/** Immutable native art provenance; corpse creation and consumption remain gameplay-owned. */
public sealed record DiabloCorpseNativeArt(uint MonsterType, uint? UniqueType, int Direction)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StoneShatter { get; init; }

    internal void Validate()
    {
        if (MonsterType > 137 || UniqueType > 99 || Direction is < 0 or > 7)
            throw new InvalidDataException("Native corpse presentation is outside its catalog or direction.");
    }
}
