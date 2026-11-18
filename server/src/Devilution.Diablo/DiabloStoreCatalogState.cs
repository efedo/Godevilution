namespace Devilution.Diablo;

/** Detached stock projection for one registered authoritative store. */
public sealed record DiabloStoreCatalogState(
	uint StoreId,
	AuthoritativeStoreRole Role,
	IReadOnlyList<StoreItem>? Items)
{
    /** Optional per-player vendor stock; absent in older sessions and authored catalogs. */
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DiabloPersonalStoreState>? PersonalStocks { get; init; }
}

public sealed record DiabloPersonalStoreState(
    uint PlayerEntityId,
    int GenerationLevel,
    IReadOnlyList<StoreItem> Items);
