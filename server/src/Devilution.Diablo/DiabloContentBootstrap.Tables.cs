using Devilution.Data;

namespace Devilution.Diablo;

internal sealed partial class DiabloContentBootstrap
{
    private static IReadOnlySet<(int X, int Y)> GetReservedPositions(
        uint levelId,
        AuthoritativeWorld? world,
        IReadOnlyList<AuthoritativePortal>? portals,
        IReadOnlyList<AuthoritativeWorldObject>? objects)
    {
        var reserved = new HashSet<(int X, int Y)>();
        if (world is not null) {
            foreach (var warp in world.WarpTargets) {
                if (warp.SourceLevelId == levelId)
                    reserved.Add((warp.TriggerX, warp.TriggerY));
                if (warp.TargetLevelId == levelId)
                    reserved.Add((warp.TargetX, warp.TargetY));
            }
        }
        foreach (var portal in portals ?? []) {
            if (portal.SourceLevelId == levelId)
                reserved.Add((portal.SourcePositionX, portal.SourcePositionY));
            if (portal.DestinationLevelId == levelId)
                reserved.Add((portal.DestinationPositionX, portal.DestinationPositionY));
        }
        foreach (var @object in objects ?? []) {
            if (!@object.Activated
                && !@object.Destroyed
                && @object.LevelId == levelId) {
                reserved.Add((@object.PositionX, @object.PositionY));
            }
        }
        return reserved;
    }

    private static AuthoritativeNativeDunFragmentCatalog LoadNativeDunFragments(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeNativeDunFragmentCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeNativeDunFragmentCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeNativeDunFragmentObjectCatalog LoadNativeDunFragmentObjects(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeNativeDunFragmentObjectCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeNativeDunFragmentObjectCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeNativeDunMonsterCatalog LoadNativeDunMonsters(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeNativeDunMonsterCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeNativeDunMonsterCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeUniqueMonsterCatalog LoadUniqueMonsters(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeUniqueMonsterCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeUniqueMonsterCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeUniqueMonsterPlacementCatalog LoadUniqueMonsterPlacements(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeUniqueMonsterPlacementCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeUniqueMonsterPlacementCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeUniqueMonsterPackCatalog LoadUniqueMonsterPacks(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeUniqueMonsterPackCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeUniqueMonsterPackCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeObjectItemGateCatalog LoadObjectItemGates(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeObjectItemGateCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeObjectItemGateCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeWorldObjectPresentationCatalog LoadObjectPresentations(
        ComposedContent content,
        TsvTable table)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeWorldObjectPresentationCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeWorldObjectPresentationCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv());
    }

    private static AuthoritativeItemQuestEffectCatalog LoadItemQuestEffects(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeItemQuestEffectCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeItemQuestEffectCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeQuestSequenceVariantCatalog LoadQuestSequenceVariants(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestSequenceVariantCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestSequenceVariantCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeQuestTownerInteractionCatalog LoadQuestTownerInteractions(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestTownerInteractionCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestTownerInteractionCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeQuestDialogueStageCatalog LoadQuestDialogueStages(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestDialogueStageCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestDialogueStageCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeQuestRouteMessageCatalog LoadQuestRouteMessages(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestRouteMessageCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestRouteMessageCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeTownerGreetingCatalog LoadTownerGreetings(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeTownerGreetingCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeTownerGreetingCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeDialogueMessageCatalog LoadDialogueMessages(
        ComposedContent content,
        TsvTable table)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeDialogueMessageCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeDialogueMessageCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv());
    }

    private static AuthoritativeSetLevelNameCatalog LoadSetLevelNames(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeSetLevelNameCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeSetLevelNameCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeQuestTypeCatalog LoadQuestTypes(
        ComposedContent content,
        TsvTable table,
        AuthoritativeSetLevelNameCatalog? setLevelNames,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestTypeCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestTypeCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            setLevelNames,
            stableIds);
    }

    private static AuthoritativeQuestPoolCatalog LoadQuestPools(
        ComposedContent content,
        TsvTable table,
        AuthoritativeQuestTypeCatalog? questTypes,
        StableContentIdCatalog stableIds,
        AuthoritativeQuestPoolSelectionOrder questPoolSelectionOrder)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestPoolCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestPoolCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            questTypes,
            stableIds,
            questPoolSelectionOrder);
    }

    private static AuthoritativeWorldMutationCatalog LoadWorldMutations(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeWorldMutationCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeWorldMutationCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds,
            content);
    }

    private static AuthoritativeProceduralSetPieceOriginCatalog LoadProceduralSetPieceOrigins(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeProceduralSetPieceOriginCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeProceduralSetPieceOriginCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeProceduralQuestPieceOriginCatalog LoadProceduralQuestPieceOrigins(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeProceduralQuestPieceOriginCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeProceduralQuestPieceOriginCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeNativeDunObjectCatalog LoadNativeDunObjects(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeNativeDunObjectCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeNativeDunObjectCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeNativeDunLevelCatalog LoadNativeDunLevels(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeNativeDunLevelCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeNativeDunLevelCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeNativeDunGeometryCatalog? LoadNativeDunGeometry(
        ComposedContent content)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current) {
            if (content.TryGetTable(
                    AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath,
                    out var piecesTable)) {
                AuthoritativeDunPieceCatalog.ValidateExternalizedProduction(piecesTable);
            }
            if (content.TryGetTable(
                    AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath,
                    out var propertiesTable)) {
                AuthoritativeDunTilePropertyCatalog.ValidateExternalizedProduction(propertiesTable);
            }
        }
        return AuthoritativeNativeDunGeometryCatalog.LoadOptional(content);
    }

    private static LegacyCompatibilityCatalogs LoadLegacyCompatibilityCatalogs(
        ComposedContent content)
    {
        // These catalogs are additive outputs of the current production
        // contract. Previous-schema packs keep their direct legacy loaders,
        // but activation must not publish partially validated compatibility
        // catalogs to the current module surface.
        if (content.Manifest.Schema != DiabloContentSchema.Current)
            return new LegacyCompatibilityCatalogs(null, null, null, null);

        return new LegacyCompatibilityCatalogs(
            LoadCompatibilityCatalog(
                content,
                "native_spells.tsv",
                AuthoritativeNativeSpellCatalog.ValidateExternalizedProduction,
                static table => AuthoritativeNativeSpellCatalog.LoadTsv(
                    table.SourcePath,
                    table.ToCanonicalTsv())),
            LoadCompatibilityCatalog(
                content,
                "native_item_misc.tsv",
                AuthoritativeNativeMiscCatalog.ValidateExternalizedProduction,
                static table => AuthoritativeNativeMiscCatalog.LoadTsv(
                    table.SourcePath,
                    table.ToCanonicalTsv())),
            LoadCompatibilityCatalog(
                content,
                "native_item_topology.tsv",
                AuthoritativeNativeItemTopologyCatalog.ValidateExternalizedProduction,
                static table => AuthoritativeNativeItemTopologyCatalog.LoadTsv(
                    table.SourcePath,
                    table.ToCanonicalTsv())),
            LoadCompatibilityCatalog(
                content,
                "native_item_tags.tsv",
                AuthoritativeNativeItemTagCatalog.ValidateExternalizedProduction,
                static table => AuthoritativeNativeItemTagCatalog.LoadTsv(
                    table.SourcePath,
                    table.ToCanonicalTsv())));
    }

    private static TCatalog? LoadCompatibilityCatalog<TCatalog>(
        ComposedContent content,
        string sourcePath,
        Action<TsvTable> validator,
        Func<TsvTable, TCatalog> loader)
        where TCatalog : class
    {
        TsvTable table;
        if (content.Manifest.Schema == DiabloContentSchema.Current) {
            if (!content.TryGetTable(sourcePath, out table!))
                throw new InvalidDataException(
                    $"Production Diablo activation requires external '{sourcePath}' content "
                    + $"(requires '{sourcePath}' compatibility content).");
            validator(table);
        } else if (!content.TryGetTable(sourcePath, out table!)) {
            return null;
        }
        return loader(table);
    }

    private sealed record LegacyCompatibilityCatalogs(
        AuthoritativeNativeSpellCatalog? NativeSpells,
        AuthoritativeNativeMiscCatalog? NativeItemMisc,
        AuthoritativeNativeItemTopologyCatalog? NativeItemTopology,
        AuthoritativeNativeItemTagCatalog? NativeItemTags);

    private static AuthoritativeSetLevelObjectCatalog LoadSetLevelObjects(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeSetLevelObjectCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeSetLevelObjectCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeSetLevelMapCatalog LoadSetLevelMaps(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeSetLevelMapCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeSetLevelMapCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static IReadOnlyList<AuthoritativeWarpTarget> LoadWarps(
        ComposedContent content,
        TsvTable table,
        AuthoritativeWorld world,
        StableContentIdCatalog stableIds,
        AuthoritativeSetLevelMapCatalog? setLevelMaps)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeWarpCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeWarpCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            world,
            stableIds,
            setLevelMaps);
    }

    private static IReadOnlyList<AuthoritativePortal> LoadPortals(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds,
        AuthoritativeSetLevelMapCatalog? setLevelMaps)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativePortalCatalog.ValidateExternalizedProduction(table);
        return AuthoritativePortalCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds,
            setLevelMaps);
    }

    private static AuthoritativeWorld LoadWorldLevels(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeWorld.ValidateExternalizedProduction(table);
        return AuthoritativeWorld.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static AuthoritativeLevelGenerationCatalog? LoadLevelGeneration(
        ComposedContent content)
    {
        TsvTable table;
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            table = GetRequiredExternalTable(content, "level_generation.tsv");
        else if (!content.TryGetTable("level_generation.tsv", out table!))
            return null;

        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeLevelGenerationCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeLevelGenerationCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv());
    }

    private static AuthoritativeItemCombinationCatalog LoadItemCombinations(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeItemCombinationCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeItemCombinationCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static IReadOnlyList<AuthoritativeWorldObject> LoadWorldObjects(
        ComposedContent content,
        TsvTable table,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeWorldObjectCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeWorldObjectCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
    }

    private static IReadOnlyList<AuthoritativeQuestState> LoadQuests(
        ComposedContent content,
        TsvTable table,
        AuthoritativeQuestTypeCatalog? questTypes,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestCatalog.ValidateExternalizedProduction(table);
        return AuthoritativeQuestCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            questTypes,
            stableIds);
    }

    private static IReadOnlyList<AuthoritativeQuestState> LoadQuestStates(
        ComposedContent content,
        TsvTable table,
        AuthoritativeQuestTypeCatalog? questTypes,
        StableContentIdCatalog stableIds)
    {
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeQuestCatalog.ValidateExternalizedStateProduction(table);
        return AuthoritativeQuestCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            questTypes,
            stableIds);
    }

    private static AuthoritativeMonsterSpawnPolicyCatalog? LoadMonsterSpawnPolicies(
        ComposedContent content,
        StableContentIdCatalog stableIds)
    {
        TsvTable table;
        if (content.Manifest.Schema == DiabloContentSchema.Current)
            table = GetRequiredExternalTable(content, "monster_spawn_policies.tsv");
        else if (!content.TryGetTable("monster_spawn_policies.tsv", out table!))
            return null;

        if (content.Manifest.Schema == DiabloContentSchema.Current)
            AuthoritativeMonsterSpawnPolicyCatalog.ValidateExternalizedProduction(table);
        var catalog = AuthoritativeMonsterSpawnPolicyCatalog.LoadTsv(
            table.SourcePath,
            table.ToCanonicalTsv(),
            stableIds);
        if (content.Manifest.Schema == DiabloContentSchema.Current
            && !catalog.RequiresCompleteCoverage) {
            throw new InvalidDataException(
                "Current-schema monster-spawn policy content must declare Complete coverage.");
        }
        return catalog;
    }

    private static TsvTable GetRequiredExternalTable(
        ComposedContent content,
        string sourcePath)
    {
        if (content.TryGetTable(sourcePath, out var table))
            return table;
        throw new InvalidDataException(
            $"Production Diablo activation requires external '{sourcePath}' content.");
    }

    private static uint ResolveAbilityId(StableContentIdCatalog stableIds, string symbol)
    {
        return stableIds.TryResolve("ability", symbol, out var abilityId)
            ? abilityId
            : stableIds.Resolve("spell", symbol);
    }

    private static uint ResolveSpellId(StableContentIdCatalog stableIds, string symbol)
    {
        return stableIds.Resolve("spell", symbol);
    }
}
