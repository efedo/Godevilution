using System.Buffers;
using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Text;

using Devilution.Engine;

namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralThemeItemGenerator
{
    private static void ValidateRequest(
        AuthoritativeCathedralThemeItemRequest request,
        AuthoritativeCathedralThemeItemCatalog catalog,
        AuthoritativeCathedralThemeItemPolicy policy,
        AuthoritativeNativeDungeonFamilyContext familyContext)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(catalog);
        ValidatePolicy(policy, familyContext);
        if (request.NativeItemIndex < 0 || !catalog.Items.Any(item => item.NativeItemIndex == request.NativeItemIndex))
            throw new InvalidDataException("The requested native item index is absent from the raw catalog.");
        if (FindItem(catalog, request.NativeItemIndex).CursorGraphic == byte.MaxValue)
            throw new InvalidDataException("Native placeholder item rows cannot be generated as ordinary items.");
        if (request.Level is < 0 or > 63 || request.UniqueChance is < 0 or > 100)
            throw new InvalidDataException("Native SetupAllItems scalar bounds are invalid.");
        ValidateInputState(request.InputItem);
        ValidateUniqueFlags(request.UniqueItemFlags);
    }

    private static void ValidateSelectionRequest(
        AuthoritativeCathedralThemeItemSelectionRequest request,
        AuthoritativeCathedralThemeItemCatalog catalog,
        AuthoritativeCathedralThemeItemPolicy policy,
        AuthoritativeNativeDungeonFamilyContext familyContext)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(catalog);
        ValidatePolicy(policy, familyContext);
        if (request.CurrentLevel != policy.Depth)
            throw new InvalidDataException(familyContext.IsCatacombs
                ? "Catacombs item selection requires the matching current depth."
                : "Cathedral item selection requires current level 1 through 4.");
        ValidateInputState(request.InputItem);
        ValidateUniqueFlags(request.UniqueItemFlags);
    }

    private static void ValidatePolicy(AuthoritativeCathedralThemeItemPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy.Depth is < 1 or > 4 || policy.CurrentDungeonLevel is < 0 or > 4
            || policy.GameMode is not (DiabloGameMode.SinglePlayer or DiabloGameMode.Multiplayer)
            || policy.Difficulty != DiabloDifficulty.Normal
            || policy.Hellfire || policy.Spawn || policy.QuestEnabled || policy.SetLevel
            || !policy.LegacyLevelItemGenerationAllowed)
            throw new InvalidDataException("Only ordinary original-Diablo Cathedral SP Normal generation is supported.");
        if (policy.CurrentDungeonLevel != 0 && policy.CurrentDungeonLevel != policy.Depth)
            throw new InvalidDataException("Current dungeon level must match the requested Cathedral depth.");
    }

    private static void ValidatePolicy(
        AuthoritativeCathedralThemeItemPolicy policy,
        AuthoritativeNativeDungeonFamilyContext familyContext)
    {
        ArgumentNullException.ThrowIfNull(policy);
        familyContext.RequireMatch(policy.Depth);
        var maximumDepth = familyContext.Descriptor.LastDepth;
        var minimumDepth = familyContext.Descriptor.FirstDepth;
        if (policy.Depth < minimumDepth || policy.Depth > maximumDepth
            || policy.CurrentDungeonLevel < 0 || policy.CurrentDungeonLevel > maximumDepth
            || !AdmitsGameMode(policy, familyContext) || policy.Difficulty != DiabloDifficulty.Normal
            || policy.Hellfire || policy.Spawn || policy.QuestEnabled || policy.SetLevel
            || !policy.LegacyLevelItemGenerationAllowed)
            throw new InvalidDataException(familyContext.IsCatacombs
                ? "Only ordinary original-Diablo Catacombs Normal generation is supported."
                : "Only ordinary original-Diablo Cathedral Normal generation is supported.");
        if (policy.CurrentDungeonLevel != 0 && policy.CurrentDungeonLevel != policy.Depth)
            throw new InvalidDataException(familyContext.IsCatacombs
                ? "Current dungeon level must match the requested Catacombs depth."
                : "Current dungeon level must match the requested Cathedral depth.");
    }

    /** Both admitted families have native multiplayer rules (Catacombs since batch 2.2b). */
    internal static bool AdmitsGameMode(
        AuthoritativeCathedralThemeItemPolicy policy,
        AuthoritativeNativeDungeonFamilyContext familyContext)
        => policy.GameMode is DiabloGameMode.SinglePlayer or DiabloGameMode.Multiplayer;

    private static HashSet<int> CopyFlags(IReadOnlySet<int>? flags)
        => flags is null ? [] : flags.ToHashSet();

    private static void ValidateInputState(AuthoritativeCathedralInitialItemState? item)
    {
        if (item is null)
            return;
        AuthoritativeCathedralInitialItemGenerator.ValidateItemProjection(item);
        if (item.UniqueId is < 0 or > 127)
            throw new InvalidDataException("Native item unique IDs must address IDs 0 through 127.");
    }

    private static void ValidateUniqueFlags(IReadOnlySet<int>? flags)
    {
        if (flags is not null && flags.Any(uniqueId => uniqueId is < 0 or > 127))
            throw new InvalidDataException("Native unique history flags must address IDs 0 through 127.");
    }

    private static AuthoritativeCathedralInitialItemState CloneItem(AuthoritativeCathedralInitialItemState item)
        => item with { Animation = item.Animation with { } };

    private static AuthoritativeCathedralThemeItemResult ToResult(GenerationState generation, HashSet<int> flags)
    {
        var item = CloneItem(generation.Item);
        AuthoritativeCathedralInitialItemGenerator.ValidateItemProjection(item);
        return new(item, generation.ItemSeed, generation.RandomState, generation.ItemIndex,
            generation.Cleared, new ReadOnlySet<int>(flags));
    }

    private const int ItemTypeNone = -1;

    private sealed class ReadOnlySet<T> : ReadOnlyCollection<T>, IReadOnlySet<T>
    {
        private readonly HashSet<T> values;

        public ReadOnlySet(IEnumerable<T> values)
            : base(values.ToArray())
        {
            this.values = new HashSet<T>(this);
        }

        public new bool Contains(T item) => values.Contains(item);
        public bool IsProperSubsetOf(IEnumerable<T> other) => values.IsProperSubsetOf(other);
        public bool IsProperSupersetOf(IEnumerable<T> other) => values.IsProperSupersetOf(other);
        public bool IsSubsetOf(IEnumerable<T> other) => values.IsSubsetOf(other);
        public bool IsSupersetOf(IEnumerable<T> other) => values.IsSupersetOf(other);
        public bool Overlaps(IEnumerable<T> other) => values.Overlaps(other);
        public bool SetEquals(IEnumerable<T> other) => values.SetEquals(other);
    }
}
