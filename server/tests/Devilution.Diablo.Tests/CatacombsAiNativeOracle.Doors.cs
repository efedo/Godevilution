using System.Reflection;
using System.Text.Json;

namespace Devilution.Diablo.Tests;

internal static partial class CatacombsAiNativeOracle
{
    /** Controlled native pools use the real population/door owners, including the four required dormant Golem slots. */
    private static AuthoritativeCathedralThemeRoomState DoorArenaState(AuthoritativeCathedralPopulationMonsterState actor, JsonElement doors, int wallX, AuthoritativeCathedralPopulationMonsterState? companion = null)
    {
        var monsters = Enumerable.Range(0, 4).Select(slot => new AuthoritativeCathedralPopulationMonsterState {
            Slot = slot, Type = 109, Ai = 21, Goal = 1, UniqueType = 255, Leader = 255,
            Tile = new(1, 0), Future = new(1, 0), Old = new(1, 0), HitPoints = 64, MaxHitPoints = 64,
            AnimNumberOfFrames = 1, AnimTicksPerFrame = 1,
        }).Append(actor).Concat(companion is null ? [] : new[] { companion }).ToArray();
        var state = AuthoritativeCatacombsMonsterRuntimeAdapterTests.CreateState(monsters);
        var objects = state.ObjectSlots.ToArray();
        var pieces = state.Pieces.ToArray(); var properties = state.PieceProperties.ToArray();
        for (var cell = 0; cell < pieces.Length; cell++)
            if (cell % 112 is 1 or 110 || cell / 112 is 1 or 110) pieces[cell] = 1;
        properties[1] = 5;
        if (wallX >= 0) pieces[50 * 112 + wallX] = 1;
        var refs = state.ObjectRefs.ToArray(); var monsterRefs = state.MonsterRefs.ToArray();
        monsterRefs[actor.Tile.Y * 112 + actor.Tile.X] = actor.Slot + 1;
        var count = 0;
        foreach (var value in doors.EnumerateArray()) {
            var raw = JsonSerializer.Deserialize<AuthoritativeCathedralPopulationObjectState>(value.GetRawText(), StateOptions)! with { Slot = count };
            objects[count] = raw; var cell = raw.Position.Y * 112 + raw.Position.X;
            refs[cell] = ++count; pieces[cell] = (ushort)(raw.Type == 74 ? 530 : 533); properties[pieces[cell]] = 7;
        }
        return new(objects, Enumerable.Range(0, 127).ToArray(), Enumerable.Range(count, 127 - count).Concat(Enumerable.Range(0, count)).ToArray(), count,
            state.MonsterSlots, state.ActiveMonsterIds, state.ActiveMonsterCount, state.MonsterTargetCount,
            monsterRefs, state.PlayerRefs, state.ItemSlots, state.ActiveItemIds, state.ActiveItemCount, state.ItemRefs, state.UniqueItemFlags,
            pieces, state.Transparency, state.Special, properties, state.TileFlags, refs, state.Light, state.PreLight,
            state.ActiveLightIds, state.ActiveLightCount, state.LightRecords, state.UpdateLighting, state.DisableLighting,
            monsterPetrified: state.MonsterPetrified);
    }

    private static void BindDoorArena(DiabloWorldState world, AuthoritativeCathedralThemeRoomState state,
        AuthoritativeCathedralMonsterRuntimeAdapterResult monsters, AuthoritativeWorldObject[] objects)
    {
        var catalog = AuthoritativeCatacombsDoorCatalog.LoadCaves(AuthoritativeCavesPopulationTests.Metadata);
        var level = world.World!.Levels.Single();
        var owner = new AuthoritativeNativePopulationBindings(AuthoritativeNativePopulationFamily.Caves, (int)level.LevelId,
            state, monsters, objects, level,
            AuthoritativeCavesPopulationTests.Metadata.Population.Monsters.Select(m => m.PopulationDefinition).ToArray(), null,
            catacombsDoorCatalogFingerprint: catalog.Fingerprint);
        owner.BindGenerationFingerprint(Fingerprint);
        // The capture has no items; install the real owner as the existing animation fixtures do.
        typeof(DiabloWorldState).GetField("nativePopulationPolicy", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(world, owner);
        world.ConfigureNativeCatacombsDoors(owner, catalog);
    }
}
