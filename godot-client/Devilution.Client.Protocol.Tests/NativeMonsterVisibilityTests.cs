using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterVisibilityTests
{
    [Theory]
    [InlineData(true, false, MonsterGraphic.Stand, true, true)]
    [InlineData(true, true, MonsterGraphic.Stand, false, false)]
    [InlineData(true, true, MonsterGraphic.Special, true, false)]
    [InlineData(false, false, MonsterGraphic.Death, true, false)]
    [InlineData(false, false, MonsterGraphic.Stand, false, false)]
    public void DrawingIncludesNativeFadesAndDeathButPickingKeepsItsExistingRules(bool alive, bool hidden, MonsterGraphic graphic, bool drawable, bool selectable)
    {
        var state = new MonsterSnapshot { EntityId = 2, LevelId = 1, Alive = alive, SneakHidden = hidden, NativeAi = "Sneak",
            NativeMonsterType = 0, PositionX = 1, PositionY = 0, DeathTicksRemaining = alive ? 0 : 4,
            Animation = new() { Graphic = graphic, Frame = 0, FrameCount = 4, TicksPerFrame = 1 } };
        Assert.Equal(drawable, AuthoritativeMonsterPresentationVisibility.IsDrawable(state, 1));
        Assert.Equal(selectable, AuthoritativeMonsterPresentationVisibility.IsVisible(state, 1));
        var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 100 } }, Monsters = { state } };
        Assert.Equal(selectable ? 2U : (uint?)null, AuthoritativeTargetSelector.SelectCombatTarget(snapshot, 1, 1, 0));
        state.DeathTicksRemaining = 0;
        if (!alive) Assert.False(AuthoritativeMonsterPresentationVisibility.IsDrawable(state, 1));
        state.LevelId = 2; Assert.False(AuthoritativeMonsterPresentationVisibility.IsDrawable(state, 1));
    }
}
