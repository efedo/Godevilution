using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Devilution.Diablo;

namespace Devilution.Server.Stores;

/**
 * Strict host-owned codec for the complete, transport-neutral Diablo cohort.
 * Legacy per-session save envelopes and module gameplay remain unchanged.
 * Configuration/ownership validation belongs to fresh module candidate creation;
 * generation, integrity and durable publication belong to the neutral host store.
 */
public sealed partial class DiabloCohortCodec
{
    private const string CathedralDoorsPropertyName = "CathedralDoors";
    private const int LegacyFormatVersion = DiabloCohortState.CurrentFormatVersion;
    private const int CathedralDoorsFormatVersion = DiabloCohortState.CathedralDoorFormatVersion;
    private const int NativeMonsterFormatVersion = DiabloCohortState.NativeMonsterFormatVersion;
    private const int CathedralItemFormatVersion = DiabloCohortState.CathedralItemFormatVersion;
    private const int NativeCombatFormatVersion = DiabloCohortState.NativeCombatFormatVersion;
    private const int NativeSarcophagusFormatVersion = DiabloCohortState.NativeSarcophagusFormatVersion;
    private const int NativeBarrelFormatVersion = DiabloCohortState.NativeBarrelFormatVersion;
    private const int NativeTrapFormatVersion = DiabloCohortState.NativeTrapFormatVersion;
    private const int NativeProgressionFormatVersion = DiabloCohortState.NativeProgressionFormatVersion;
    private const int NativeDepthProgressionFormatVersion = DiabloCohortState.NativeDepthProgressionFormatVersion;
    private const int NativeTownProgressionFormatVersion = DiabloCohortState.NativeTownProgressionFormatVersion;
    private const int NativeCatacombsProgressionFormatVersion = DiabloCohortState.NativeCatacombsProgressionFormatVersion;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly ConcurrentDictionary<(Type Type, CodecSchema Schema), PropertyInfo[]> Properties = new();
    private static readonly ConcurrentDictionary<PropertyInfo, bool> NullableProperties = new();
    private static readonly JsonSerializerOptions LegacyOptions = CreateOptions(CodecSchema.Legacy);
    private static readonly JsonSerializerOptions CathedralDoorsOptions = CreateOptions(CodecSchema.CathedralDoors);
    private static readonly JsonSerializerOptions NativeMonsterOptions = CreateOptions(CodecSchema.NativeMonsters);
    private static readonly JsonSerializerOptions CathedralItemOptions = CreateOptions(CodecSchema.CathedralItems);
    private static readonly JsonSerializerOptions NativeCombatOptions = CreateOptions(CodecSchema.NativeCombat);
    private static readonly JsonSerializerOptions NativeSarcophagusOptions = CreateOptions(CodecSchema.NativeSarcophagi);
    private static readonly JsonSerializerOptions NativeBarrelOptions = CreateOptions(CodecSchema.NativeBarrels);
    private static readonly JsonSerializerOptions NativeTrapOptions = CreateOptions(CodecSchema.NativeTraps);
    private static readonly JsonSerializerOptions NativeProgressionOptions = CreateOptions(CodecSchema.NativeProgression);
    private static readonly JsonSerializerOptions NativeDepthProgressionOptions = CreateOptions(CodecSchema.NativeDepthProgression);
    private static readonly JsonSerializerOptions NativeTownProgressionOptions = CreateOptions(CodecSchema.NativeTownProgression);
    private static readonly JsonSerializerOptions NativeCatacombsProgressionOptions = CreateOptions(CodecSchema.NativeCatacombsProgression);

    public string Serialize(DiabloCohortState state) => Serialize(state, compactGeometry: true);

    internal string SerializeForReplay(DiabloCohortState state, string recordedModuleState)
    {
        using var document = JsonDocument.Parse(recordedModuleState);
        var recorded = document.RootElement;
        _ = SelectDeserializationSchema(recorded, out var recordedVersion);
        // A3 added an optional art bit without changing the cohort format number. Its presence
        // in a recorded corpse identifies the extended encoding. Keep gameplay fields exact.
        if (state.Corpses.Any(corpse => corpse.NativeArt?.StoneShatter == true)
            && (!recorded.TryGetProperty(nameof(DiabloCohortState.Corpses), out var corpses)
                || !corpses.EnumerateArray().Any(corpse => corpse.TryGetProperty(nameof(DiabloCorpseState.NativeArt), out var art)
                    && art.ValueKind == JsonValueKind.Object && art.TryGetProperty(nameof(DiabloCorpseNativeArt.StoneShatter), out _)))) {
            state = state with { Corpses = state.Corpses.Select(corpse => corpse.NativeArt?.StoneShatter == true
                ? corpse with { NativeArt = corpse.NativeArt with { StoneShatter = false } } : corpse).ToArray() };
        }
        return Serialize(state, compactGeometry: recordedVersion != NativeCatacombsProgressionFormatVersion);
    }

    private static string Serialize(DiabloCohortState state, bool compactGeometry)
    {
        ArgumentNullException.ThrowIfNull(state);
        var schema = SelectSerializationSchema(state);
        try {
            ValidateGraph(state, typeof(DiabloCohortState), new HashSet<object>(ReferenceEqualityComparer.Instance), schema);
            state.ValidateShape();
            var encoded = compactGeometry && schema == CodecSchema.NativeCatacombsProgression
                && TryCompactGeometry(state, out var compact) ? compact : state;
            return JsonSerializer.Serialize(encoded, GetOptions(schema));
        } catch (Exception exception) when (IsEncodingFailure(exception)) {
            throw new InvalidDataException("The Diablo cohort cannot be encoded without losing state.", exception);
        }
    }

    /** Pack only the hero and stash for multiplayer New Game. Reuse the cohort's player encoding. */
    internal static string PackMenuHero(StorePlayerSnapshot player)
        => JsonSerializer.Serialize(player, NativeCatacombsProgressionOptions);

    internal static StorePlayerSnapshot UnpackMenuHero(string serializedPlayer)
    {
        try {
            using var document = JsonDocument.Parse(serializedPlayer);
            var root = document.RootElement;
            ValidateJson(root, typeof(StorePlayerSnapshot), false, CodecSchema.NativeCatacombsProgression);
            return root.Deserialize<StorePlayerSnapshot>(NativeCatacombsProgressionOptions)
                ?? throw new InvalidDataException("The packed multiplayer hero is missing.");
        } catch (Exception error) when (IsEncodingFailure(error)) {
            throw new InvalidDataException("The packed multiplayer hero is invalid.", error);
        }
    }

    /** Strict standalone codec shared by Cathedral door save metadata. */
    internal static string SerializeCathedralDoorCheckpoint(DiabloCathedralDoorCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        try {
            ValidateGraph(checkpoint, typeof(DiabloCathedralDoorCheckpoint),
                new HashSet<object>(ReferenceEqualityComparer.Instance), CodecSchema.CathedralDoors);
            checkpoint.ValidateShape();
            return JsonSerializer.Serialize(checkpoint, CathedralDoorsOptions);
        } catch (Exception exception) when (IsEncodingFailure(exception)) {
            throw new InvalidDataException(
                "The Cathedral door checkpoint cannot be encoded without losing state.", exception);
        }
    }

    /** Strict standalone reader shared by Cathedral door save metadata. */
    internal static DiabloCathedralDoorCheckpoint DeserializeCathedralDoorCheckpoint(JsonElement value)
    {
        try {
            ValidateJson(value, typeof(DiabloCathedralDoorCheckpoint), false, CodecSchema.CathedralDoors);
            var checkpoint = value.Deserialize<DiabloCathedralDoorCheckpoint>(CathedralDoorsOptions)
                ?? throw new InvalidDataException("The Cathedral door checkpoint must be an explicit object.");
            checkpoint.ValidateShape();
            return checkpoint;
        } catch (Exception exception) when (IsEncodingFailure(exception)) {
            throw new InvalidDataException(
                "The Cathedral door checkpoint is invalid or incomplete.", exception);
        }
    }

    public DiabloCohortState Deserialize(string serializedState)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serializedState);
        try {
            StrictUtf8.GetByteCount(serializedState);
            using var document = JsonDocument.Parse(serializedState);
            var schema = SelectDeserializationSchema(document.RootElement, out var version);
            ValidateJson(document.RootElement, typeof(DiabloCohortState), false, schema);
            var state = document.RootElement.Deserialize<DiabloCohortState>(GetOptions(schema))
                ?? throw new InvalidDataException("The Diablo cohort must be an explicit object.");
            if (state.FormatVersion != version)
                throw new InvalidDataException("The Diablo cohort format version was normalized while decoding.");
            if (version == CompactGeometryFormatVersion)
                state = ExpandCompactGeometry(state);
            state.ValidateShape();
            return state;
        } catch (Exception exception) when (IsEncodingFailure(exception)) {
            throw new InvalidDataException("The Diablo cohort is invalid or incomplete.", exception);
        }
    }

    private static bool IsEncodingFailure(Exception exception) => exception is
        JsonException or EncoderFallbackException or ArgumentException
        or InvalidOperationException or NotSupportedException or TargetInvocationException
        or FormatException or OverflowException;

    private static JsonSerializerOptions CreateOptions(CodecSchema schema, bool cacheGeometry = true)
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info => {
            if (info.Kind != JsonTypeInfoKind.Object)
                return;
            var fields = GetProperties(info.Type, schema).Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
            for (var index = info.Properties.Count - 1; index >= 0; index--) {
                if (!fields.Contains(info.Properties[index].Name))
                    info.Properties.RemoveAt(index);
                else if (IsHorkMoveField(info.Type, info.Properties[index].Name))
                    info.Properties[index].ShouldSerialize = (value, _) => !HasDefaultHorkMoveState(value);
                // These records use the default converter, so the false run flag is omitted here.
                else if (IsOptionalRunField(info.Type, info.Properties[index].Name))
                    info.Properties[index].ShouldSerialize = (_, flag) => flag is true;
            }
        });
        var options = new JsonSerializerOptions {
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            TypeInfoResolver = resolver,
        };
        // Immutable legacy projection records deliberately have convenience
        // constructors. Adapt those here, without JSON attributes in the module.
        options.Converters.Add(new CompleteRecordConverterFactory(schema));
        options.Converters.Add(new CheckedEnumConverterFactory());
        if (cacheGeometry && schema is CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
            or CodecSchema.NativeCatacombsProgression)
            options.Converters.Add(new DiabloCohortGeometryConverter(CreateOptions(schema, cacheGeometry: false)));
        return options;
    }

    private static JsonSerializerOptions GetOptions(CodecSchema schema) => schema switch {
        CodecSchema.Legacy => LegacyOptions,
        CodecSchema.CathedralDoors => CathedralDoorsOptions,
        CodecSchema.NativeMonsters => NativeMonsterOptions,
        CodecSchema.CathedralItems => CathedralItemOptions,
        CodecSchema.NativeCombat => NativeCombatOptions,
        CodecSchema.NativeSarcophagi => NativeSarcophagusOptions,
        CodecSchema.NativeBarrels => NativeBarrelOptions,
        CodecSchema.NativeTraps => NativeTrapOptions,
        CodecSchema.NativeProgression => NativeProgressionOptions,
        CodecSchema.NativeDepthProgression => NativeDepthProgressionOptions,
        CodecSchema.NativeTownProgression => NativeTownProgressionOptions,
        CodecSchema.NativeCatacombsProgression => NativeCatacombsProgressionOptions,
        _ => throw new ArgumentOutOfRangeException(nameof(schema)),
    };

    private static PropertyInfo[] GetProperties(Type type, CodecSchema schema) => Properties.GetOrAdd(
        (type, schema),
        static key => key.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.GetMethod?.IsPublic == true
                && property.GetIndexParameters().Length == 0
                && !(key.Type == typeof(DiabloMonsterState) && property.Name is nameof(DiabloMonsterState.NativeMonsterType)
                    or nameof(DiabloMonsterState.NativeUniqueType) or nameof(DiabloMonsterState.Animation))
                && !(key.Type == typeof(DiabloObjectState) && property.Name == nameof(DiabloObjectState.NativeAnimation))
                && !(key.Type == typeof(DiabloCorpseState) && property.Name is nameof(DiabloCorpseState.Animation)
                    or nameof(DiabloCorpseState.NativeShatter))
                && !(key.Type == typeof(DiabloProjectileState) && property.Name is nameof(DiabloProjectileState.NativeAnimation) or nameof(DiabloProjectileState.NativeDrawFlag))
                && (property.SetMethod is not null
                    || key.Type.GetConstructors().Any(constructor => constructor.GetParameters().Any(parameter =>
                        string.Equals(property.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)
                        && property.PropertyType == parameter.ParameterType)))
                && (key.Schema is CodecSchema.NativeMonsters or CodecSchema.CathedralItems or CodecSchema.NativeCombat or CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
                    || !IsNativeMonsterField(key.Type, property.Name))
                && (key.Schema is CodecSchema.CathedralItems or CodecSchema.NativeCombat or CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression || !IsCathedralItemField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeCombat or CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression || !IsNativeCombatField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression || !IsNativeSarcophagusField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression || !IsNativeBarrelField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression || !IsNativeTrapField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
                    || key.Type != typeof(DiabloCohortState)
                    || property.Name != nameof(DiabloCohortState.NativeProgression))
                && (key.Schema is CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
                    || !IsNativeWalkPathField(key.Type, property.Name)
                    && !IsNativeQueuedRangedAttackField(key.Type, property.Name))
                && (key.Schema is CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
                    || key.Type != typeof(DiabloCohortState)
                    || property.Name != nameof(DiabloCohortState.NativeTown))
                && (key.Schema != CodecSchema.Legacy
                    || key.Type != typeof(DiabloCohortState)
                    || property.Name != CathedralDoorsPropertyName))
            .Where(property => key.Schema == CodecSchema.NativeCatacombsProgression
                || !IsCatacombsActorField(key.Type, property.Name))
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToArray());

    private static CodecSchema SelectSerializationSchema(DiabloCohortState state)
    {
        if (state.FormatVersion == NativeCatacombsProgressionFormatVersion) {
            if (state.NativeCatacombs is null
                || SelectSerializationSchema(state with { FormatVersion = NativeTownProgressionFormatVersion, NativeCatacombs = null },
                    catacombsActors: true) != CodecSchema.NativeTownProgression)
                throw new InvalidDataException("Catacombs cohorts require complete native Town and Catacombs owners.");
            return CodecSchema.NativeCatacombsProgression;
        }
        if (state.NativeCatacombs is not null
            || state.NativeProgression?.Entries?.Any(entry => entry?.CatacombsLifeQ6 is not null) == true)
            throw new InvalidDataException("Catacombs floor state cannot be down-converted to an older cohort.");
        return SelectSerializationSchema(state, catacombsActors: false);
    }

    private static CodecSchema SelectSerializationSchema(DiabloCohortState state, bool catacombsActors)
    {
        if (!catacombsActors && state.CombatTargets?.Any(target => target?.NativeInitialization is { CatacombsDepth: not 0 }
                or { NativeSpecialAttackFrameCount: not 0 } or { NativeSpecialAttackTicksPerFrame: not 0 }
            || target?.Monster?.NativeMeleeCursor is { UsesSpecialAttack: true } or { Fade: not AuthoritativeNativeFade.None } or { Healing: true } or { SpecialStand: true }
                or { RangedMissile: not null } or { RangedDamage: not 0 }
            || target?.Monster?.NativeSneak is not null || target?.Monster?.NativeAiVars is not null) == true
            || !catacombsActors && state.Projectiles?.Any(projectile => projectile?.NativeMonsterMissile is not null) == true)
            throw new InvalidDataException("Catacombs actor state requires its additive cohort format.");
        if (state.FormatVersion == NativeTownProgressionFormatVersion) {
            if (state.NativeTown is null
                || SelectSerializationSchema(state with { FormatVersion = NativeDepthProgressionFormatVersion, NativeTown = null },
                    catacombsActors)
                    != CodecSchema.NativeDepthProgression)
                throw new InvalidDataException("Native Town cohorts require complete native depth and Town owners.");
            return CodecSchema.NativeTownProgression;
        }
        if (state.NativeTown is not null)
            throw new InvalidDataException("Native Town backing cannot be down-converted to an older cohort.");
        if ((state.FormatVersion != CathedralItemFormatVersion && state.FormatVersion != NativeCombatFormatVersion
                && state.FormatVersion != NativeSarcophagusFormatVersion && state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion)
            && (state.CathedralItems is not null || state.Configuration?.CathedralItemMetadataFingerprint is not null
                || state.Configuration?.CathedralItemGenerationFingerprint is not null))
            throw new InvalidDataException("Native item state cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeMonsterFormatVersion && state.FormatVersion != CathedralItemFormatVersion
            && state.FormatVersion != NativeCombatFormatVersion && state.FormatVersion != NativeSarcophagusFormatVersion
            && state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion
            && (state.Configuration?.NativeMonsterMetadataFingerprint is not null
                || state.CombatTargets?.Any(target => target?.NativeInitialization is not null
                    || target?.Monster?.NativeInitializationPresent == true) == true))
            throw new InvalidDataException("Native monster state cannot be down-converted to a legacy cohort.");
        if (state.FormatVersion != NativeCombatFormatVersion && state.FormatVersion != NativeSarcophagusFormatVersion
            && state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion
            && (state.CombatTargets?.Any(target => target?.Monster?.NativeMeleeCursor is not null
                    || target?.Monster?.NativeWalkCursor is not null) == true
                || state.Projectiles?.Any(projectile => projectile?.NativeWeaponArrow is not null) == true))
            throw new InvalidDataException("Native combat state cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeSarcophagusFormatVersion
            && state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion && state.NativeSarcophagi is not null)
            throw new InvalidDataException("Native sarcophagus state cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion && state.NativeBarrels is not null)
            throw new InvalidDataException("Native barrel state cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeBarrelFormatVersion && state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion
            && state.CombatTargets?.Any(target => target?.NativePlayerHitRecorded == true) == true)
            throw new InvalidDataException("Native player-hit credit cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeTrapFormatVersion && state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion
            && (state.NativeTraps is not null || state.Projectiles?.Any(projectile => projectile?.NativeTrapArrow is not null) == true))
            throw new InvalidDataException("Native trap state cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeProgressionFormatVersion && state.FormatVersion != NativeDepthProgressionFormatVersion && state.NativeProgression is not null)
            throw new InvalidDataException("Native progression cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeDepthProgressionFormatVersion
            && state.Participants?.Any(participant => participant?.Player?.NativeWalkPath is not null) == true)
            throw new InvalidDataException("Native destination walks cannot be down-converted to an older cohort.");
        if (state.FormatVersion != NativeDepthProgressionFormatVersion
            && state.Participants?.Any(participant => participant?.Player?.NativeQueuedRangedAttack is not null) == true)
            throw new InvalidDataException("Queued native ranged attacks cannot be down-converted to an older cohort.");
        var hasCathedralDoors = GetCathedralDoors(state) is not null;
        return state.FormatVersion switch {
            LegacyFormatVersion when !hasCathedralDoors => CodecSchema.Legacy,
            LegacyFormatVersion => throw new InvalidDataException(
                "Legacy Diablo cohorts cannot carry Cathedral door state."),
            CathedralDoorsFormatVersion when hasCathedralDoors => CodecSchema.CathedralDoors,
            CathedralDoorsFormatVersion => throw new InvalidDataException(
                "Cathedral door cohorts require explicit Cathedral door state."),
            NativeMonsterFormatVersion => CodecSchema.NativeMonsters,
            CathedralItemFormatVersion when state.CathedralItems is not null => CodecSchema.CathedralItems,
            CathedralItemFormatVersion => throw new InvalidDataException("Native item cohorts require their complete item pools."),
            NativeCombatFormatVersion when state.CathedralItems is not null => CodecSchema.NativeCombat,
            NativeCombatFormatVersion => throw new InvalidDataException("Native combat cohorts require their complete item pools."),
            NativeSarcophagusFormatVersion when state.CathedralItems is not null && state.NativeSarcophagi is not null => CodecSchema.NativeSarcophagi,
            NativeSarcophagusFormatVersion => throw new InvalidDataException("Native sarcophagus cohorts require complete item pools and lifecycle state."),
            NativeBarrelFormatVersion when state.CathedralItems is not null && state.NativeSarcophagi is not null
                && state.NativeBarrels is not null => CodecSchema.NativeBarrels,
            NativeBarrelFormatVersion => throw new InvalidDataException("Native barrel cohorts require complete item pools and lifecycle state."),
            NativeTrapFormatVersion when state.CathedralItems is not null && state.NativeSarcophagi is not null
                && state.NativeBarrels is not null && state.NativeTraps is not null => CodecSchema.NativeTraps,
            NativeTrapFormatVersion => throw new InvalidDataException("Native trap cohorts require complete item pools and object lifecycle state."),
            NativeProgressionFormatVersion => CodecSchema.NativeProgression,
            NativeDepthProgressionFormatVersion when state.CathedralItems is not null && state.NativeProgression is not null
                && state.NativeSarcophagi is not null && state.NativeBarrels is not null && state.NativeTraps is not null
                => CodecSchema.NativeDepthProgression,
            NativeDepthProgressionFormatVersion => throw new InvalidDataException("Native depth progression cohorts require complete pools and floor ownership history."),
            _ => throw new InvalidDataException(
                $"Unsupported Diablo cohort format version {state.FormatVersion}."),
        };
    }

    private static CodecSchema SelectDeserializationSchema(JsonElement root, out int version)
    {
        RequireKind(root, JsonValueKind.Object, typeof(DiabloCohortState));
        var versionCount = 0;
        version = 0;
        foreach (var field in root.EnumerateObject()) {
            if (!string.Equals(field.Name, "FormatVersion", StringComparison.Ordinal))
                continue;
            if (++versionCount != 1)
                throw new InvalidDataException("A Diablo cohort must contain exactly one FormatVersion field.");
            if (field.Value.ValueKind != JsonValueKind.Number
                || !field.Value.TryGetInt32(out version)
                || !string.Equals(field.Value.GetRawText(),
                    version.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
                throw new InvalidDataException("A Diablo cohort FormatVersion must be one canonical integer.");
        }
        if (versionCount != 1)
            throw new InvalidDataException("A Diablo cohort must contain exactly one FormatVersion field.");
        return version switch {
            LegacyFormatVersion => CodecSchema.Legacy,
            CathedralDoorsFormatVersion => CodecSchema.CathedralDoors,
            NativeMonsterFormatVersion => CodecSchema.NativeMonsters,
            CathedralItemFormatVersion => CodecSchema.CathedralItems,
            NativeCombatFormatVersion => CodecSchema.NativeCombat,
            NativeSarcophagusFormatVersion => CodecSchema.NativeSarcophagi,
            NativeBarrelFormatVersion => CodecSchema.NativeBarrels,
            NativeTrapFormatVersion => CodecSchema.NativeTraps,
            NativeProgressionFormatVersion => CodecSchema.NativeProgression,
            NativeDepthProgressionFormatVersion => CodecSchema.NativeDepthProgression,
            NativeTownProgressionFormatVersion => CodecSchema.NativeTownProgression,
            NativeCatacombsProgressionFormatVersion or CompactGeometryFormatVersion => CodecSchema.NativeCatacombsProgression,
            _ => throw new InvalidDataException(
                $"Unsupported Diablo cohort format version {version}."),
        };
    }

    private static DiabloCathedralDoorCheckpoint? GetCathedralDoors(DiabloCohortState state) =>
        state.CathedralDoors;

    private static bool IsNativeMonsterField(Type type, string name) =>
        (type == typeof(DiabloCohortConfigurationState)
            && name == nameof(DiabloCohortConfigurationState.NativeMonsterMetadataFingerprint))
        || (type == typeof(DiabloCohortCombatTargetState)
            && name == nameof(DiabloCohortCombatTargetState.NativeInitialization))
        || (type == typeof(DiabloMonsterState)
            && name == nameof(DiabloMonsterState.NativeInitializationPresent));

    private static bool IsCathedralItemField(Type type, string name) =>
        (type == typeof(DiabloCohortState) && name == nameof(DiabloCohortState.CathedralItems))
        || (type == typeof(DiabloCohortConfigurationState)
            && name is nameof(DiabloCohortConfigurationState.CathedralItemMetadataFingerprint)
                or nameof(DiabloCohortConfigurationState.CathedralItemGenerationFingerprint));

    /** Older schemas refuse even explicitly written default C2 fields. */
    private static bool IsCatacombsActorField(Type type, string name) =>
        type == typeof(DiabloCohortState) && name is nameof(DiabloCohortState.NativeCatacombs) or nameof(DiabloCohortState.NativeDiabloEndingTick)
        || type == typeof(DiabloNativeFloorEntry)
            && name is nameof(DiabloNativeFloorEntry.CatacombsLifeQ6) or nameof(DiabloNativeFloorEntry.CatacombsEntry)
        || type == typeof(AuthoritativeNativeMeleeCursor)
            && name is nameof(AuthoritativeNativeMeleeCursor.UsesSpecialAttack) or nameof(AuthoritativeNativeMeleeCursor.Fade)
                or nameof(AuthoritativeNativeMeleeCursor.RangedMissile) or nameof(AuthoritativeNativeMeleeCursor.RangedDamage)
                or nameof(AuthoritativeNativeMeleeCursor.RangedAim)
        || type == typeof(DiabloMonsterState)
            && name is nameof(DiabloMonsterState.NativeSneak) or nameof(DiabloMonsterState.NativeAiVars)
        || type == typeof(DiabloProjectileState) && name == nameof(DiabloProjectileState.NativeMonsterMissile)
        || type == typeof(AuthoritativeNativeMonsterInitialization)
            && name is nameof(AuthoritativeNativeMonsterInitialization.CatacombsDepth)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeSpecialAttackFrameCount)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeSpecialAttackTicksPerFrame);

    private static bool IsNativeCombatField(Type type, string name) =>
        (type == typeof(DiabloProjectileState) && name == nameof(DiabloProjectileState.NativeWeaponArrow))
        || (type == typeof(DiabloMonsterState)
            && name is nameof(DiabloMonsterState.NativeMeleeCursor) or nameof(DiabloMonsterState.NativeWalkCursor))
        || (type == typeof(AuthoritativeNativeMonsterInitialization)
            && name is nameof(AuthoritativeNativeMonsterInitialization.NativeAttackFrameCount)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeAttackTicksPerFrame)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeHitRecoveryFrameCount)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeHitRecoveryTicksPerFrame)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeWalkFrameCount)
                or nameof(AuthoritativeNativeMonsterInitialization.NativeWalkTicksPerFrame));

    private static bool IsNativeSarcophagusField(Type type, string name) =>
        type == typeof(DiabloCohortState) && name == nameof(DiabloCohortState.NativeSarcophagi);

    private static bool IsNativeBarrelField(Type type, string name) =>
        (type == typeof(DiabloCohortState) && name == nameof(DiabloCohortState.NativeBarrels))
        || (type == typeof(DiabloCohortCombatTargetState)
            && name == nameof(DiabloCohortCombatTargetState.NativePlayerHitRecorded));

    private static bool IsNativeTrapField(Type type, string name) =>
        (type == typeof(DiabloCohortState) && name == nameof(DiabloCohortState.NativeTraps))
        || (type == typeof(DiabloProjectileState) && name == nameof(DiabloProjectileState.NativeTrapArrow));

    private static bool IsNativeWalkPathField(Type type, string name)
        => type == typeof(StorePlayerSnapshot) && name == nameof(StorePlayerSnapshot.NativeWalkPath);

    private static bool IsNativeQueuedRangedAttackField(Type type, string name)
        => type == typeof(StorePlayerSnapshot) && name == nameof(StorePlayerSnapshot.NativeQueuedRangedAttack);

    private static bool IsOptionalNativeWalkPathField(Type type, string name, CodecSchema schema)
        => schema is CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
            && IsNativeWalkPathField(type, name);

    private static bool IsOptionalNativeQueuedRangedAttackField(Type type, string name, CodecSchema schema)
        => schema is CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
            && IsNativeQueuedRangedAttackField(type, name);

    private static bool IsRequiredCathedralDoors(Type type, PropertyInfo property, CodecSchema schema) =>
        type == typeof(DiabloCohortState)
        && ((schema == CodecSchema.CathedralDoors
                && string.Equals(property.Name, CathedralDoorsPropertyName, StringComparison.Ordinal))
            || (schema is CodecSchema.CathedralItems or CodecSchema.NativeCombat or CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
                && property.Name == nameof(DiabloCohortState.CathedralItems)));

    private static bool IsRequiredNativeSarcophagi(Type type, PropertyInfo property, CodecSchema schema) =>
        schema is CodecSchema.NativeSarcophagi or CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
        && type == typeof(DiabloCohortState)
        && property.Name == nameof(DiabloCohortState.NativeSarcophagi);

    private static bool IsRequiredNativeBarrels(Type type, PropertyInfo property, CodecSchema schema) =>
        schema is CodecSchema.NativeBarrels or CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression
        && type == typeof(DiabloCohortState)
        && property.Name == nameof(DiabloCohortState.NativeBarrels);

    private static bool IsRequiredNativeTraps(Type type, PropertyInfo property, CodecSchema schema) =>
        (schema is CodecSchema.NativeTraps or CodecSchema.NativeProgression or CodecSchema.NativeDepthProgression or CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression) && type == typeof(DiabloCohortState)
        && property.Name == nameof(DiabloCohortState.NativeTraps);

    private static bool IsRequiredNativeTown(Type type, PropertyInfo property, CodecSchema schema)
        => schema is CodecSchema.NativeTownProgression or CodecSchema.NativeCatacombsProgression && type == typeof(DiabloCohortState)
            && property.Name == nameof(DiabloCohortState.NativeTown);

    private static bool AllowsNull(PropertyInfo property) => NullableProperties.GetOrAdd(
        property,
        static field => Nullable.GetUnderlyingType(field.PropertyType) is not null
            || (!field.PropertyType.IsValueType
                && new NullabilityInfoContext().Create(field).ReadState == NullabilityState.Nullable));

    // This additive pair is absent from legacy cohorts. Other fields remain
    // required, and partial Move state must not silently acquire defaults.
    private static bool IsHorkMoveField(Type type, string name) => type == typeof(DiabloMonsterState)
        && name is nameof(DiabloMonsterState.HorkDemonMoveTicks) or nameof(DiabloMonsterState.HorkDemonMoveTurn);

    private static bool HasDefaultHorkMoveState(object value) => value is DiabloMonsterState monster
        && monster.HorkDemonMoveTicks == -1 && monster.HorkDemonMoveTurn == 0;

    private static Type? FindGenericContract(Type type, Type definition) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == definition
            ? type
            : type.GetInterfaces().FirstOrDefault(candidate =>
                candidate.IsGenericType && candidate.GetGenericTypeDefinition() == definition);

    private static void ValidateJson(JsonElement value, Type declaredType, bool allowsNull, CodecSchema schema)
    {
        var nullable = Nullable.GetUnderlyingType(declaredType);
        if (value.ValueKind == JsonValueKind.Null) {
            if (!allowsNull && nullable is null)
                throw new InvalidDataException($"A required {declaredType.Name} value is null.");
            return;
        }
        var type = nullable ?? declaredType;
        if (type == typeof(string)) {
            if (value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Cohort text must be an explicit JSON string.");
            ValidateEscapedText(value.GetRawText());
            StrictUtf8.GetByteCount(value.GetString()!);
            return;
        }
        if (type.IsPrimitive || type.IsEnum || type == typeof(decimal))
            return; // The checked serializer enforces scalar types and numeric ranges.
        var dictionary = FindGenericContract(type, typeof(IReadOnlyDictionary<,>))
            ?? FindGenericContract(type, typeof(IDictionary<,>));
        if (dictionary is not null) {
            RequireKind(value, JsonValueKind.Object, type);
            var arguments = dictionary.GetGenericArguments();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in value.EnumerateObject()) {
                if (!names.Add(entry.Name))
                    throw new InvalidDataException("A cohort dictionary contains a duplicate key.");
                if (arguments[0] == typeof(string)) {
                    StrictUtf8.GetByteCount(entry.Name);
                } else {
                    var key = Convert.ChangeType(entry.Name, arguments[0], CultureInfo.InvariantCulture);
                    if (Convert.ToString(key, CultureInfo.InvariantCulture) != entry.Name)
                        throw new InvalidDataException("Cohort numeric dictionary keys must be canonical.");
                }
                ValidateJson(entry.Value, arguments[1], false, schema);
            }
            return;
        }
        var sequence = FindGenericContract(type, typeof(IEnumerable<>));
        if (sequence is not null) {
            RequireKind(value, JsonValueKind.Array, type);
            var elementType = sequence.GetGenericArguments()[0];
            foreach (var element in value.EnumerateArray())
                ValidateJson(element, elementType, false, schema);
            return;
        }
        RequireKind(value, JsonValueKind.Object, type);
        var properties = GetProperties(type, schema).ToDictionary(property => property.Name, StringComparer.Ordinal);
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject()) {
            if (!present.Add(field.Name) || !properties.TryGetValue(field.Name, out var property))
                throw new InvalidDataException($"Unknown or duplicate cohort field '{field.Name}'.");
            ValidateJson(field.Value, property.PropertyType,
                AllowsNull(property) && !IsRequiredCathedralDoors(type, property, schema)
                    && !IsRequiredNativeSarcophagi(type, property, schema)
                    && !IsRequiredNativeBarrels(type, property, schema)
                    && !IsRequiredNativeTraps(type, property, schema)
                    && !IsRequiredNativeTown(type, property, schema), schema);
        }
        var missing = properties.Keys.Where(name => !present.Contains(name)).ToArray();
        if (!HasOnlyOptionalMissingProperties(missing, type, schema))
            throw new InvalidDataException($"The {type.Name} cohort object is missing required fields.");
    }

    private static bool HasOnlyOptionalMissingProperties(
        IReadOnlyList<string> missing,
        Type type,
        CodecSchema schema)
    {
        if (missing.Count == 0)
            return true;
        var horkCount = missing.Count(name => IsHorkMoveField(type, name));
        return (horkCount is 0 or 2)
            && missing.All(name => IsHorkMoveField(type, name)
                || IsOptionalNativeWalkPathField(type, name, schema)
                || IsOptionalNativeQueuedRangedAttackField(type, name, schema)
                || IsOptionalCatacombsActorField(type, name, schema)
                || IsOptionalObjectTrapMissileField(type, name)
                // D1 omits this nullable cursor from native and pre-D1 projectiles.
                || type == typeof(DiabloProjectileState) && name == nameof(DiabloProjectileState.AuthoredArrowDistance)
                || IsOptionalNativeShrineField(type, name)
                || IsOptionalNativeCorpseField(type, name)
                || IsOptionalNativeCavesField(type, name)
                || IsOptionalDiabloEndingField(type, name)
                || IsOptionalStoreField(type, name)
                || type == typeof(DiabloNativeProgressionCheckpoint) && name == nameof(DiabloNativeProgressionCheckpoint.QuestMode)
                || type == typeof(AuthoritativeNativeAiVars) && name is nameof(AuthoritativeNativeAiVars.PathCount) or nameof(AuthoritativeNativeAiVars.LastSeenEnemy)
                || type == typeof(DiabloNativeTrapState) && name == nameof(DiabloNativeTrapState.FiredTick));
    }

    private static bool IsOptionalStoreField(Type type, string name)
        => type == typeof(DiabloStoreCatalogState) && name is nameof(DiabloStoreCatalogState.PersonalStocks)
                or nameof(DiabloStoreCatalogState.PremiumStocks)
            || type == typeof(StorePlayerSnapshot) && name is nameof(StorePlayerSnapshot.ActiveStoreOpeningSequence)
                or nameof(StorePlayerSnapshot.StoreLookPaid);

    private static bool IsOptionalDiabloEndingField(Type type, string name)
        => type == typeof(DiabloCohortState) && name == nameof(DiabloCohortState.NativeDiabloEndingTick);

    /** Added actor mechanics retain the exact pre-Caves bytes when their state is unused. */
    private static bool IsOptionalNativeCavesField(Type type, string name)
        => type == typeof(DiabloProjectileState) && name == nameof(DiabloProjectileState.NativeSpriteOffset)
            || type == typeof(AuthoritativeNativeMeleeCursor) && name is nameof(AuthoritativeNativeMeleeCursor.SpecialHoldTicks) or nameof(AuthoritativeNativeMeleeCursor.Healing) or nameof(AuthoritativeNativeMeleeCursor.SpecialStand)
            || type == typeof(AuthoritativeNativeAiVars) && name is nameof(AuthoritativeNativeAiVars.GoalVar3) or nameof(AuthoritativeNativeAiVars.Charging)
            || type == typeof(AuthoritativeNativeMonsterMissileState) && name == nameof(AuthoritativeNativeMonsterMissileState.SourceNativeTypeId)
            || IsOptionalRunField(type, name);

    /** Hold-to-run: a walking (not running) step keeps the pre-run bytes, so older saves load unchanged. */
    private static bool IsOptionalRunField(Type type, string name)
        => type == typeof(AuthoritativePlayerActionState) && name == nameof(AuthoritativePlayerActionState.Running)
            || type == typeof(DiabloNativeWalkPathState) && name == nameof(DiabloNativeWalkPathState.Running);

    private static bool IsOptionalNativeCorpseField(Type type, string name)
        => type == typeof(DiabloCorpseState) && name == nameof(DiabloCorpseState.NativeArt)
            || type == typeof(DiabloCorpseNativeArt) && name == nameof(DiabloCorpseNativeArt.StoneShatter);

    private static bool IsOptionalNativeShrineField(Type type, string name)
        => type == typeof(DiabloObjectState) && name == nameof(DiabloObjectState.NativeRandomSeed)
            || type == typeof(StorePlayerSnapshot) && name is nameof(StorePlayerSnapshot.FullyExploredLevelIds)
                or nameof(StorePlayerSnapshot.MonsterKillCounts) or nameof(StorePlayerSnapshot.NativeLifeBase) or nameof(StorePlayerSnapshot.NativeManaBase);

    /** Pre-2.5a Arrow payloads have only the three original scalars; additive defaults stay omitted. */
    private static bool IsOptionalObjectTrapMissileField(Type type, string name)
        => type == typeof(AuthoritativeNativeTrapArrowState)
            && name is nameof(AuthoritativeNativeTrapArrowState.MissileTypeId)
                or nameof(AuthoritativeNativeTrapArrowState.IntrinsicChest)
                or nameof(AuthoritativeNativeTrapArrowState.Stage);

    /** v12 omits the default-valued C2 actor scalars of Cathedral actors. */
    private static bool IsOptionalCatacombsActorField(Type type, string name, CodecSchema schema)
        => schema == CodecSchema.NativeCatacombsProgression && type != typeof(DiabloCohortState)
            && type != typeof(DiabloNativeFloorEntry) && IsCatacombsActorField(type, name);

    private static void RequireKind(JsonElement value, JsonValueKind kind, Type type)
    {
        if (value.ValueKind != kind)
            throw new InvalidDataException($"A cohort {type.Name} must be a JSON {kind}.");
    }

    private static void ValidateEscapedText(string token)
    {
        for (var index = 1; index < token.Length - 1; index++) {
            if (token[index] != '\\')
                continue;
            if (token[++index] != 'u')
                continue;
            var code = ushort.Parse(token.AsSpan(index + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            index += 4;
            if (char.IsLowSurrogate((char)code))
                throw new InvalidDataException("Cohort text contains an unpaired escaped surrogate.");
            if (!char.IsHighSurrogate((char)code))
                continue;
            if (index + 6 >= token.Length || token[index + 1] != '\\' || token[index + 2] != 'u')
                throw new InvalidDataException("Cohort text contains an unpaired escaped surrogate.");
            var low = ushort.Parse(token.AsSpan(index + 3, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (!char.IsLowSurrogate((char)low))
                throw new InvalidDataException("Cohort text contains an unpaired escaped surrogate.");
            index += 6;
        }
    }

    private static void CheckEnum(Type type, object value)
    {
        if (Enum.IsDefined(type, value))
            return;
        if (type.IsDefined(typeof(FlagsAttribute), false)) {
            ulong mask = 0;
            foreach (var defined in Enum.GetValues(type))
                mask |= EnumBits(type, defined);
            if ((EnumBits(type, value) & ~mask) == 0)
                return;
        }
        throw new InvalidDataException($"Undefined cohort {type.Name} value.");
    }

    private static ulong EnumBits(Type type, object value) => Type.GetTypeCode(Enum.GetUnderlyingType(type)) switch {
        TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 =>
            unchecked((ulong)Convert.ToInt64(value, CultureInfo.InvariantCulture)),
        _ => Convert.ToUInt64(value, CultureInfo.InvariantCulture),
    };

    private enum CodecSchema
    {
        Legacy,
        CathedralDoors,
        NativeMonsters,
        CathedralItems,
        NativeCombat,
        NativeSarcophagi,
        NativeBarrels,
        NativeTraps,
        NativeProgression,
        NativeDepthProgression,
        NativeTownProgression,
        NativeCatacombsProgression,
    }

    private sealed class CheckedEnumConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(CheckedEnumConverter<>).MakeGenericType(typeToConvert))!;
    }

    private sealed class CheckedEnumConverter<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var raw = JsonSerializer.Deserialize(ref reader, Enum.GetUnderlyingType(typeof(T)), options)!;
            var value = (T)Enum.ToObject(typeof(T), raw);
            CheckEnum(typeof(T), value);
            return value;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            CheckEnum(typeof(T), value);
            var underlying = Enum.GetUnderlyingType(typeof(T));
            JsonSerializer.Serialize(writer, Convert.ChangeType(value, underlying, CultureInfo.InvariantCulture), underlying, options);
        }
    }

    private sealed class CompleteRecordConverterFactory : JsonConverterFactory
    {
        private readonly CodecSchema schema;

        public CompleteRecordConverterFactory(CodecSchema schema)
        {
            this.schema = schema;
        }

        public override bool CanConvert(Type typeToConvert) =>
            typeToConvert.Assembly == typeof(DiabloCohortState).Assembly
            && typeToConvert.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null
            && typeToConvert.GetConstructors().Length > 1;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(
                typeof(CompleteRecordConverter<>).MakeGenericType(typeToConvert),
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                args: [schema],
                culture: null)!;
    }

    private sealed class CompleteRecordConverter<T> : JsonConverter<T> where T : class
    {
        private readonly CodecSchema schema;
        private readonly PropertyInfo[] fields;
        private readonly ConstructorInfo constructor;
        private readonly Action<Utf8JsonWriter, T, JsonSerializerOptions>[] fieldWriters;
        private readonly bool[] horkMoveFields;
        private readonly bool[] optionalNativeWalkPathFields;
        private readonly bool[] optionalNativeQueuedRangedAttackFields;
        private readonly bool[] optionalNativeShrineFields;
        private readonly bool[] optionalNativeCorpseFields;

        public CompleteRecordConverter(CodecSchema schema)
        {
            this.schema = schema;
            fields = GetProperties(typeof(T), schema);
            constructor = typeof(T).GetConstructors()
                .Where(candidate => candidate.GetParameters().All(parameter => fields.Any(field =>
                string.Equals(field.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)
                && field.PropertyType == parameter.ParameterType)))
                .OrderByDescending(candidate => candidate.GetParameters().Length)
                .FirstOrDefault()
                ?? throw new NotSupportedException($"No complete constructor is available for {typeof(T).Name}.");
            var createFieldWriter = typeof(CompleteRecordConverter<T>).GetMethod(
                nameof(CreateTypedFieldWriter), BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new NotSupportedException("A typed cohort field writer is unavailable.");
            fieldWriters = fields.Select(field =>
                (Action<Utf8JsonWriter, T, JsonSerializerOptions>)createFieldWriter
                    .MakeGenericMethod(field.PropertyType)
                    .Invoke(null, [field])!).ToArray();
            horkMoveFields = fields.Select(field => IsHorkMoveField(typeof(T), field.Name)).ToArray();
            optionalNativeWalkPathFields = fields.Select(field =>
                IsOptionalNativeWalkPathField(typeof(T), field.Name, schema)).ToArray();
            optionalNativeQueuedRangedAttackFields = fields.Select(field =>
                IsOptionalNativeQueuedRangedAttackField(typeof(T), field.Name, schema)).ToArray();
            optionalNativeShrineFields = fields.Select(field => IsOptionalNativeShrineField(typeof(T), field.Name)).ToArray();
            optionalNativeCorpseFields = fields.Select(field => IsOptionalNativeCorpseField(typeof(T), field.Name)).ToArray();
        }

        private static Action<Utf8JsonWriter, T, JsonSerializerOptions> CreateTypedFieldWriter<TProperty>(PropertyInfo field)
        {
            var getterMethod = field.GetMethod
                ?? throw new NotSupportedException($"Cohort field '{field.Name}' has no public getter.");
            var getter = (Func<T, TProperty>)getterMethod.CreateDelegate(typeof(Func<T, TProperty>));
            var propertyName = JsonEncodedText.Encode(field.Name);
            var omitDefault = IsOptionalNativeCavesField(typeof(T), field.Name) || IsOptionalDiabloEndingField(typeof(T), field.Name)
                || IsOptionalStoreField(typeof(T), field.Name)
                || IsOptionalNativeCorpseField(typeof(T), field.Name);
            return (writer, value, options) => {
                if (omitDefault && EqualityComparer<TProperty>.Default.Equals(getter(value), default!)) return;
                writer.WritePropertyName(propertyName);
                JsonSerializer.Serialize<TProperty>(writer, getter(value), options);
            };
        }

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            var values = fields.ToDictionary(
                field => field.Name,
                field => root.TryGetProperty(field.Name, out var stored)
                    ? stored.Deserialize(field.PropertyType, options)
                    : IsHorkMoveField(typeof(T), field.Name)
                        ? field.Name == nameof(DiabloMonsterState.HorkDemonMoveTicks) ? -1 : 0
                        : IsOptionalNativeWalkPathField(typeof(T), field.Name, schema) ? null
                        : IsOptionalNativeQueuedRangedAttackField(typeof(T), field.Name, schema) ? null
                        : IsOptionalNativeShrineField(typeof(T), field.Name) ? null
                        : IsOptionalNativeCorpseField(typeof(T), field.Name) ? field.PropertyType == typeof(bool) ? false : null
                        : IsOptionalStoreField(typeof(T), field.Name) ? null
                        : IsOptionalNativeCavesField(typeof(T), field.Name) || IsOptionalDiabloEndingField(typeof(T), field.Name)
                            ? Activator.CreateInstance(field.PropertyType)
                        : IsOptionalCatacombsActorField(typeof(T), field.Name, schema)
                            ? field.PropertyType.IsValueType ? Activator.CreateInstance(field.PropertyType) : null
                        : throw new InvalidDataException($"Missing cohort field '{field.Name}'."),
                StringComparer.Ordinal);
            var parameters = constructor.GetParameters();
            var bound = parameters.Select(parameter => fields.Single(field =>
                string.Equals(field.Name, parameter.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
            var result = (T)constructor.Invoke(bound.Select(field => values[field.Name]).ToArray());
            foreach (var field in fields) {
                if (bound.Contains(field)) {
                    if (!Equals(field.GetValue(result), values[field.Name]))
                        throw new InvalidDataException($"Constructor normalized cohort field '{field.Name}'.");
                } else if (field.SetMethod is not null) {
                    field.SetValue(result, values[field.Name]);
                } else {
                    throw new NotSupportedException($"Cohort field '{field.Name}' has no restore seam.");
                }
            }
            return result;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            var omitDefaultHorkMove = horkMoveFields.Length != 0 && HasDefaultHorkMoveState(value);
            for (var index = 0; index < fieldWriters.Length; index++) {
                if (omitDefaultHorkMove && horkMoveFields[index])
                    continue;
                if (optionalNativeWalkPathFields[index]
                    && fields[index].GetValue(value) is null)
                    continue;
                if (optionalNativeQueuedRangedAttackFields[index]
                    && fields[index].GetValue(value) is null)
                    continue;
                if ((optionalNativeShrineFields[index] || optionalNativeCorpseFields[index]) && fields[index].GetValue(value) is null)
                    continue;
                fieldWriters[index](writer, value, options);
            }
            writer.WriteEndObject();
        }
    }
}
