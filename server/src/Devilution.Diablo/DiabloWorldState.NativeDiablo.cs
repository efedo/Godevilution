using Devilution.Engine;

namespace Devilution.Diablo;

internal sealed record AuthoritativeDiabloQuads(AuthoritativeHellGenerationResult Layout, AuthoritativeHellPopulationMetadata Metadata)
{
    internal const int Level = 16, NativeType = 110, SkullSwitch = 28, DeathUpdates = 140;
    internal const int BoomDamage = 40, BoomLifetime = 17; // missiles.cpp AddDiabloApocalypse and native missile_sprites.tsv.
    internal const uint Quest = 3006;
}

internal sealed partial class AuthoritativeNativePopulationBindings
{
    internal AuthoritativeDiabloQuads? DiabloQuads { get; init; }

    private bool IsDiabloSeal(AuthoritativeCathedralPopulationObjectState raw)
        => DiabloQuads is not null && raw.Type == AuthoritativeDiabloQuads.SkullSwitch && raw.Var8 is >= 1 and <= 3;

    internal bool OwnsDiabloSeal(uint entityId)
        => objectRows.TryGetValue(entityId, out var raw) && IsDiabloSeal(raw);

    // objects.cpp AreAllLeversActivated and SyncLever: the final switch of each group applies its inclusive map range.
    internal IEnumerable<AuthoritativeHellRectangle> OpenDiabloQuadRanges(IReadOnlyDictionary<uint, AuthoritativeWorldObject> objects)
    {
        foreach (var group in objectRows.Where(pair => IsDiabloSeal(pair.Value)).GroupBy(pair => pair.Value.Var8)) {
            if (!group.All(pair => objects.TryGetValue(pair.Key, out var value) && value.Activated)) continue;
            var raw = group.First().Value;
            yield return new(raw.Var1, raw.Var2, raw.Var3 - raw.Var1, raw.Var4 - raw.Var2);
        }
    }
}

public sealed partial class DiabloWorldState
{
    internal ulong NativeDiabloEndingTick { get; set; }
    internal bool UseNativeDiabloRules { get; set; } = true;

    internal bool BlocksPlayerAfterVictory(AuthoritativePlayerState player)
        => VictoryTriggered && (NativeDiabloEndingTick == 0 || IsNativeDiabloEndingLevel(player.LevelId));

    internal bool IsNativeDiabloEndingLevel(uint levelId)
        => NativeDiabloEndingTick != 0 && levelId == AuthoritativeDiabloQuads.Level;

    internal bool HasNativeDiabloEndingCompleted(uint levelId, ulong tick)
        => IsNativeDiabloEndingLevel(levelId) && tick >= NativeDiabloEndingTick;

    internal bool IsNativeDiablo(AuthoritativeCombatTarget monster)
        => UseNativeDiabloRules && monster.LevelId == AuthoritativeDiabloQuads.Level
            && monster.NativeInitialization?.Binding.NativeTypeId == AuthoritativeDiabloQuads.NativeType
            && NativePopulationForLevel(monster.LevelId)?.DiabloQuads is not null;

    internal bool OwnsDiabloSeal(AuthoritativeWorldObject value)
        => UseNativeDiabloRules && NativePopulationForLevel(value.LevelId)?.OwnsDiabloSeal(value.EntityId) == true;

    internal void RefreshDiabloQuadGeometry()
    {
        const uint levelId = AuthoritativeDiabloQuads.Level;
        if (NativePopulationForLevel(levelId) is not { DiabloQuads: { } quads } owner) return;
        var ranges = owner.OpenDiabloQuadRanges(Objects).ToArray();
        if (ranges.Length == 0) return;
        projectedLevels[levelId] = AuthoritativeHellGeometryMaterializer.OpenDiabloQuads(
            levelId, quads, projectedLevels[levelId].StableSymbol, ranges);
    }

    // monsters.cpp PrepDoEnding: freeze the participants and retain the earned difficulty rank.
    internal void AdvanceNativeDiabloDeath(ulong tick, IReadOnlyList<AuthoritativePlayerState> players,
        DiabloGameMode gameMode, DiabloDifficulty difficulty)
    {
        if (NativeDiabloEndingTick == 0 || tick < NativeDiabloEndingTick) return;
        foreach (var player in players.Where(player => player.LevelId == AuthoritativeDiabloQuads.Level)) {
            if (player.CombatMode == DiabloPlayerCombatMode.Quit) continue;
            player.DiabloKillLevel = Math.Max(player.DiabloKillLevel, checked((uint)difficulty + 1));
            player.CurrentAction = null;
            player.NativeWalkPath = null;
            player.NativeQueuedRangedAttack = null;
            player.CombatMode = DiabloPlayerCombatMode.Quit;
            player.CombatModeEndTick = 0;
            if (gameMode != DiabloGameMode.Multiplayer) continue;
            if (player.Life <= 0) player.Life = Math.Min(player.LifeMaximum, DeterministicFixedPointQ6.Scale);
            if (player.Mana <= 0) player.Mana = Math.Min(player.ManaMaximum, DeterministicFixedPointQ6.Scale);
        }
    }
}
