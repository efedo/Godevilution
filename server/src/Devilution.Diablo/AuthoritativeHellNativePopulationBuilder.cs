using System.Security.Cryptography;
using System.Text.Json;
using Devilution.Domain;

namespace Devilution.Diablo;

/** Hell supplies a generator/descriptor, the shared chain owns pools, doors, items and restore. Routing selects the explicit quest-disabled open-stair policy. */
internal static class AuthoritativeHellNativePopulationBuilder
{
    internal static AuthoritativeNativeDungeonFamilyPipeline CreatePipeline(AuthoritativeHellPopulationMetadata metadata,
        uint seed, uint storySeed, AuthoritativeCathedralNativeCharacterStart character,
        AuthoritativeCathedralMonsterRuntimeCatalog runtime, AuthoritativePlayerClassCatalog classes,
        AuthoritativeMonsterTypeCatalog monsters, AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells,
        IReadOnlyCollection<AuthoritativeItemState> storeItems, AuthoritativeCathedralNativeItemSidecars sidecars,
        DiabloGameMode mode = DiabloGameMode.SinglePlayer,
        AuthoritativeHellGenerationPolicy generationPolicy = AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs,
        AuthoritativeNativeCampaign? campaign = null)
        => new(NativeDungeonFamilies.Hell, entry => {
            if (entry.CurrentLifeQ6 is not { } life) throw new InvalidDataException("Hell entry needs sampled player life.");
            var hero = entry.Hero;
            var fresh = AuthoritativeHellPopulationGenerator.GenerateCampaign(metadata, (int)entry.LevelId,
                campaign?.SeedForDepth((int)entry.LevelId) ?? seed, storySeed,
                new(hero.MaximumLifeBase, hero.MaximumManaBase, hero.LightRadius, hero.IdleFrames, hero.PreEntryFuture,
                    hero.LevelChanging, hero.LevelLoading), (AuthoritativeHellEntry)(entry.DungeonEntry ?? AuthoritativeCatacombsEntry.Main),
                null, entry.InitialUniqueItemFlags.ToHashSet(), mode, 1_000_000, generationPolicy, campaign);
            return Build(fresh, life, character, runtime, classes, monsters, items, spells, [], storeItems, sidecars,
                enableDiablo: campaign?.IsSelected(AuthoritativeDiabloQuads.Quest) == true);
        });

    internal static AuthoritativeNativeDungeonFloorBuild Build(AuthoritativeHellPopulationResult fresh, int lifeQ6,
        AuthoritativeCathedralNativeCharacterStart character, AuthoritativeCathedralMonsterRuntimeCatalog runtime,
        AuthoritativePlayerClassCatalog classes, AuthoritativeMonsterTypeCatalog monsterTypes,
        AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells, IReadOnlyCollection<AuthoritativeItemState> carried,
        IReadOnlyCollection<AuthoritativeItemState> store, AuthoritativeCathedralNativeItemSidecars sidecars,
        bool enableDiablo = false)
    {
        var metadata = fresh.Metadata;
        var depth = fresh.Geometry.GenerationResult.Depth;
        var levelId = (uint)depth;
        var context = AuthoritativeNativeDungeonFamilyContext.Hell(depth);
        if (!character.HasCompiledTable || character.ClassId is > 2
            || classes.GetRequired(character.ClassId).Symbol != character.ClassSymbol
            || fresh.PlayerPreparation.IdleFrames != character.Hero.IdleFrames)
            throw new InvalidDataException("Hell requires the matching compiled native class context.");
        var ready = AuthoritativeHellPopulationGenerator.Prepare(fresh,
            new(0, false, false, false, lifeQ6, new(0, 0), new(0, 0), true));
        var state = ready.State;
        var offset = checked((uint)(depth - 1) * 0x10000U);
        var fingerprint = AuthoritativeCathedralMonsterRuntimeAdapter.ComputeMetadataFingerprint(
            metadata.Fingerprint.ToUpperInvariant(), metadata.UniqueMonsters.Fingerprint, runtime);
        var bindings = new List<AuthoritativeCathedralMonsterRuntimeBinding>();
        foreach (var slot in state.ActiveMonsterIds.Take(state.ActiveMonsterCount)) {
            var raw = state.MonsterSlots[slot];
            if (!monsterTypes.TryGetNative((uint)raw.Type, out var type)) {
                var ai = AuthoritativeCathedralMonsterRuntimeAdapter.GetNativeAi(raw.Ai);
                type = monsterTypes.Definitions.SingleOrDefault(d => d.NativeMonsterId == (uint)raw.Type && d.NativeAi == ai)
                    ?? throw new InvalidDataException($"Hell monster type {raw.Type} has no stable content binding.");
            }
            bindings.Add(new(slot, checked(0x09001000U + offset + (uint)slot), type.MonsterId, levelId));
        }
        // Keep native initialization and generation fingerprints independent of runtime quest operations.
        var monsters = AuthoritativeCatacombsMonsterRuntimeAdapter.AdaptWithBindings(depth, levelId, state, runtime,
            fingerprint, bindings, metadata.Population.Monsters, DiabloDifficulty.Normal, metadata.UniqueMonsters.Definitions,
            monsterTypes, metadata.UniqueMonsters.Definitions.ToDictionary(d => d.NativeUniqueId, d => $"native-hell-unique-{d.NativeUniqueId:D3}"), context);
        var objects = AuthoritativeCatacombsNativePopulationBuilder.BuildObjects(state, levelId, depth,
            checked(0x09002000U + offset), metadata.Population.Objects);
        var steelTome = fresh.Initial.HellLayout?.Warlord == true
            ? objects.Single(value => value.NativeObjectId == AuthoritativeHellQuests.SteelTome) : null;
        if (steelTome is not null)
            steelTome.QuestId = AuthoritativeHellQuests.Warlord;
        if (fresh.Initial.HellLayout is { StaffStand: true })
            objects.Single(value => value.NativeObjectId == AuthoritativeBetrayer.StaffStand).QuestId = AuthoritativeBetrayer.QuestId;
        var targets = monsters.SharedRuntime.Records.Where(r => r.Target is not null).Select(r => r.Target!).ToArray();
        var itemBindings = AuthoritativeCathedralNativePopulationBuilder.BuildItemBindings(metadata.Items.Catalog,
            items, spells, state, targets.Where(t => !t.IsPlayerMinion).Select(t => unchecked((sbyte)t.MonsterLevel)).Distinct().ToArray(),
            carried, store, sidecars, targets.Any(t => t.IsUnique), true, context);
        var geometryFingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            levelId, fresh.Geometry.GenerationResult, state.Pieces, state.Special, state.PieceProperties,
        })));
        var checkpoint = AuthoritativeCathedralNativePopulationBuilder.BuildItemCheckpoint(state, levelId, depth,
            geometryFingerprint, metadata.Items.Fingerprint, fresh.FinalRandomState, itemBindings, checked(0x0A001000U + offset));
        var profile = new AuthoritativeCathedralItemRuntimeProfile(metadata.Items.Fingerprint, new('0', 64), checkpoint,
            metadata.Items.Catalog, fresh.ItemPolicy, runtime, metadata.UniqueMonsters.Definitions, itemBindings,
            new AuthoritativeCathedralItemInventoryDimensions(),
            [AuthoritativeCatacombsNativePopulationBuilder.BuildItemLevelProfile(state, levelId, depth, checkpoint.Levels[0].SlotEntityBindings, objects)],
            AuthoritativeCathedralNativePopulationBuilder.BuildSpellBindings(spells));
        var generated = fresh.Geometry.Level;
        var blocked = state.Pieces.Select((p, cell) => (p, cell)).Where(v => (state.PieceProperties[v.p] & 1) != 0).Select(v => v.cell).ToArray();
        var missile = state.Pieces.Select((p, cell) => (p, cell)).Where(v => (state.PieceProperties[v.p] & 4) != 0).Select(v => v.cell).ToArray();
        var vision = state.Pieces.Select((p, cell) => (p, cell)).Where(v => (state.PieceProperties[v.p] & 3) != 0).Select(v => v.cell).ToArray();
        // Hell has no door/special overlay mutations. Its native all-zero dSpecial needs no mutable checkpoint owner.
        if (state.Special.Any(v => v != 0)) throw new InvalidDataException("Hell cannot admit a mutable special overlay.");
        var backing = AuthoritativeCathedralDoors.CopyLevel(generated, pieces: state.Pieces,
            special: [], blocked: blocked, missile: missile,
            nativeBlocked: blocked, nativeMissile: missile, vision: vision,
            transparency: state.Transparency.Select(v => (ushort)unchecked((byte)v)));
        var owner = new AuthoritativeNativePopulationBindings(AuthoritativeNativePopulationFamily.Hell, depth,
            state, monsters.SharedRuntime, objects, backing, metadata.Population.Monsters.Select(m => m.PopulationDefinition).ToArray(),
            profile, postGenerationRandomState: fresh.Geometry.GenerationResult.FinalRandomState,
            automapTiles: fresh.Geometry.GenerationResult.MegaTiles) {
                RetainedElixirRandomState = fresh.RetainedElixirRandomState,
                BetrayerOpenGate = fresh.Initial.HellLayout is { StaffStand: true } or { BetrayerMultiplayer: true }
                    ? AuthoritativeHellGeometryMaterializer.OpenPentagram(levelId, fresh.Geometry.GenerationResult, metadata,
                        generated.StableSymbol, backing.NativeTransparency)
                    : null,
                DiabloQuads = enableDiablo && levelId == AuthoritativeDiabloQuads.Level ? new(fresh.Geometry.GenerationResult, metadata) : null,
                HellArmory = steelTome is null ? null : new(steelTome.EntityId, steelTome.AnimationFrame + 1,
                    AuthoritativeHellQuests.TomeMessage(character.ClassId), AuthoritativeHellGeometryMaterializer.OpenArmory(fresh)),
            };
        var generationFingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            Policy = "native-hell-l13-l16-population-v1", depth, character.ClassId, metadata.Fingerprint,
            Geometry = geometryFingerprint, MonsterMetadata = fingerprint, DoorCatalog = (string?)null,
            Population = state, fresh.Hero, fresh.PlayerPreparation, fresh.FinalRandomState, ready.Player,
            character.ClassSymbol, character.HasCompiledTable, CharacterStart = character.Hero,
            owner.ItemBindingFingerprint,
            Initializations = monsters.SharedRuntime.Records.Select(record => record.Initialization).ToArray(),
            ready.Corpses, ready.BestiaryCorpseIds, ready.AutomapExploration, ready.VisibleTransparencyRegions,
        })));
        owner.BindGenerationFingerprint(generationFingerprint);
        profile = profile with { GenerationFingerprint = generationFingerprint,
            InitialCheckpoint = checkpoint with { GenerationFingerprint = generationFingerprint } };
        owner.ValidateItemProfile(profile);
        var hero = fresh.Fresh;
        return new(owner, character.ClassId, fresh.FinalRandomState,
            new(fresh.Hero.MaximumLifeBase, fresh.Hero.MaximumManaBase, hero.LightRadius, fresh.Hero.IdleFrames,
                hero.Player.Future, hero.LevelChanging, fresh.Hero.LevelLoading), lifeQ6, fresh.Output.BeforeThemeRooms.UniqueItemFlags,
            monsters, objects, profile, (_, saved) => { if (saved is { Count: > 0 }) throw new InvalidDataException("Hell has no native doors."); }, _ => { });
    }
}
