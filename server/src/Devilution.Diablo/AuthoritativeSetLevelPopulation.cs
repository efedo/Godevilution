namespace Devilution.Diablo;

/** Immutable LoadSetMap inputs retained by the ordinary shared level owner. */
internal sealed record NativeSetLevelBuild(NativeSetLevelDungeon Dungeon,
    IReadOnlyList<AuthoritativeWorldObject> Objects, IReadOnlyList<AuthoritativeCombatTarget> Monsters,
    AuthoritativeCathedralPopulationResult RawObjects, IReadOnlyList<AuthoritativeCathedralPopulationMonsterDefinition> SkeletonTypes, uint FinalRandomState)
{
    internal uint ObjectEntityId(int slot) => 0x5100_1000 + (uint)Dungeon.Rule.Id * 0x10000 + (uint)slot;

    internal static NativeSetLevelBuild Create(NativeSetLevelDungeon dungeon,
        AuthoritativeCathedralPopulationMetadata metadata, AuthoritativeCathedralMonsterRuntimeCatalog runtime,
        AuthoritativeMonsterTypeCatalog types, string monsterFingerprint)
    {
        const int cells = AuthoritativeCathedralPopulationGeometry.CellCount;
        var rule = dungeon.Rule;
        var depth = (int)rule.RenderDepth;
        var family = depth switch {
            5 => AuthoritativeNativeDungeonFamilyContext.Catacombs(depth),
            9 => AuthoritativeNativeDungeonFamilyContext.Caves(depth),
            _ => AuthoritativeNativeDungeonFamilyContext.Cathedral(depth),
        };
        var geometry = dungeon.Geometry;
        var props = Enumerable.Range(0, AuthoritativeCathedralPopulationGeometry.PieceCount)
            .Select(id => (byte)geometry.NativePieceProperties.GetValueOrDefault((ushort)id)).ToArray();
        var trans = geometry.NativeTransparency.Select(value => (byte)value).ToArray();
        var special = geometry.NativeSpecialLayer.Select(value => (byte)value).ToArray();
        var bestiary = new[] { AuthoritativeCathedralPopulationParameters.GolemNativeType }
            .Concat(dungeon.Monsters.Select(row => row.Type));
        if (rule.Id == 1) bestiary = bestiary.Append(50);
        if (rule.Id == 5) bestiary = bestiary.Concat([AuthoritativeBetrayer.LazarusType, AuthoritativeBetrayer.GuardType]);
        var definitions = bestiary.Distinct().Select(type => metadata.Population.Monsters[type].ToPopulationDefinition()).ToArray();
        var parameters = new AuthoritativeCathedralPopulationParameters(depth, dungeon.PopulationSeed, 0,
            new(geometry.NativePieceLayer, special, trans, props, new bool[cells], new bool[cells], new bool[cells]),
            metadata.Population.Objects, definitions, new(0, depth, true, true,
                new(rule.Entry.X, rule.Entry.Y), new(rule.Entry.X, rule.Entry.Y)), 0,
            metadata.StoryMessages, 100_000, family);
        var reserved = AuthoritativeCathedralPopulationGenerator.ReserveGolems(parameters);
        var slots = AuthoritativeCathedralMonsterPoolInitializer.CreateFresh(dungeon.Seed).Monsters.ToArray();
        for (var slot = 0; slot < reserved.Monsters.Count; slot++)
            slots[slot] = reserved.Monsters[slot];
        var lights = new AuthoritativeCathedralEncounterLightAllocator(Enumerable.Range(0, 32).ToArray(), 0);
        var input = new AuthoritativeCathedralEncounterParameters(parameters, reserved, new int[cells], new bool[cells],
            [], [], metadata.UniqueMonsters.Definitions, 30, lights, initialMonsterSlots: slots);
        AuthoritativeCathedralPopulationResult loaded = null!;
        var encounter = AuthoritativeCathedralEncounterGenerator.LoadSetLevelActors(input, dungeon, seed => {
            loaded = AuthoritativeCathedralPopulationGenerator.LoadSetLevelObjects(parameters, dungeon, seed);
            return loaded.FinalRandomState;
        });
        var rooms = new AuthoritativeCathedralThemeRoomState(loaded.Objects, loaded.ActiveObjectIds, loaded.AvailableObjectIds,
            loaded.ActiveObjectCount, encounter.MonsterSlots, encounter.ActiveMonsterIds, encounter.ActiveMonsterCount,
            encounter.TotalMonsters, encounter.MonsterTileRefs, new int[cells],
            Enumerable.Range(0, 128).Select(_ => new AuthoritativeCathedralInitialItemState()).ToArray(),
            Enumerable.Range(0, 127).ToArray(), 0, new int[cells], new HashSet<int>(),
            loaded.Pieces, trans.Select(value => (sbyte)value).ToArray(), loaded.Special, props, encounter.TileFlags,
            loaded.TileObjectRefs, new byte[cells], new byte[cells], encounter.ActiveLightSlots, encounter.ActiveLightCount,
            encounter.LightRecords, encounter.UpdateLighting, encounter.DisableLighting);
        var firstEntity = 0x5100_0000 + (uint)rule.Id * 0x10000;
        var bindings = encounter.ActiveMonsterIds.Take(encounter.ActiveMonsterCount).Select(slot => {
            var raw = encounter.MonsterSlots[slot];
            if (!types.TryGetNative((uint)raw.Type, out var type))
                type = types.Definitions.Single(row => row.NativeMonsterId == (uint)raw.Type
                    && row.NativeAi == AuthoritativeCathedralMonsterRuntimeAdapter.GetNativeAi(raw.Ai));
            return new AuthoritativeCathedralMonsterRuntimeBinding(slot, firstEntity + (uint)slot, type.MonsterId, rule.LevelId);
        }).ToArray();
        var uniques = metadata.UniqueMonsters.Definitions;
        var uniqueNames = uniques.ToDictionary(row => row.NativeUniqueId, row => $"native-cathedral-unique-{row.NativeUniqueId:D3}");
        var monsters = AuthoritativeCathedralMonsterRuntimeAdapter.AdaptLevelEntryWithBindings(
            rooms, runtime, monsterFingerprint, bindings, metadata.Population.Monsters, DiabloDifficulty.Normal,
            uniques, types, uniqueNames);
        if (monsters.Records.Any(record => record.Target is null
            && record.UnsupportedReason != AuthoritativeCathedralMonsterRuntimeUnsupportedReason.DormantGolem))
            throw new InvalidDataException($"Unsupported set-level actor in {rule.Map}: "
                + string.Join(", ", monsters.Records.Where(record => record.Target is null)
                    .Select(record => $"{record.InitialState.Type}/{record.UnsupportedReason}")));
        var objects = loaded.ActiveObjectIds.Take(loaded.ActiveObjectCount).Select(slot => {
            var raw = loaded.Objects[slot];
            var type = (uint)raw.Type;
            var book = rule.Id == 2 && type == 25; // OBJ_BOOK2L, the Guardian book.
            var vileBook = rule.Id == 5 && type == 25;
            var effect = book ? AuthoritativeObjectEffectKind.GrantSpellLevelAndSpawnProjectile : AuthoritativeObjectEffectKind.None;
            var frame = vileBook ? 4 : rule.Id == 5 && type == 85 ? 3 : (int)raw.AnimFrame;
            var offset = raw.DoorFlag || type is 5 or 6 or 7 ? 2 : 1;
            return new AuthoritativeWorldObject(firstEntity + 0x1000 + (uint)slot, 0x09000001 + type, rule.LevelId,
                raw.Position.X, raw.Position.Y, questId: book || vileBook ? rule.QuestId : 0,
                effectKind: effect, effectAmount: book ? 7 : 0, missilePassable: raw.MissilePassable,
                breakable: type is 20 or 21 or 22, projectileTargetOffsetX: book ? -2 : 0, projectileTargetOffsetY: book ? -4 : 0,
                projectileSourceKind: book ? AuthoritativeObjectProjectileSourceKind.ActivatingPlayer : AuthoritativeObjectProjectileSourceKind.Object,
                nativeObjectId: type, hideWhenActivated: false, animationFrame: frame,
                activatedAnimationFrame: frame + offset) {
                    PresentationKind = book || vileBook ? AuthoritativeObjectPresentationKind.Quest : AuthoritativeObjectPresentationKind.Generic,
                };
        }).ToArray();
        return new(dungeon, objects, monsters.Records.Where(row => row.Target is not null).Select(row => row.Target!).ToArray(),
            loaded, definitions.Where(row => row.IsSkeleton).ToArray(), encounter.FinalRandomState);
    }
}
