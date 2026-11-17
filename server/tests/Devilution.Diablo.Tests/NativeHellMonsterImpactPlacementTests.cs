using Devilution.Engine;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Native missiles.cpp ProcessChargedBolt and ProcessFireball: sprite offset is independent of traveled/light state. */
public sealed class NativeHellMonsterImpactPlacementTests
{
    [Fact]
    public void ChargedBoltClearsTheSpriteOffsetWithoutChangingItsTraveledCoordinates()
    {
        var f = NativeHellMonsterAiTests.Fixture(106); f.Player.PositionX = 42;
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112);
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
            40, 40, 48, 40, 15, AuthoritativeDamageType.Lightning, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.MonsterChargedBolt, NativeMissileId = "ChargedBolt", Speed = 8,
            ImpactLifetime = 0, PathIndex = 1, PathTicks = 1, PositionX = 42,
            TraveledX = 52 << 16, TraveledY = 24 << 16, VelocityX = 8 << 16, VelocityY = 4 << 16,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.ChargedBolt, f.Target),
        };
        world.Projectiles.Add(p.EntityId, p);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1));
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(AuthoritativeProjectilePhase.Impact, p.Phase);
        Assert.Equal((42, 40), (p.PositionX, p.PositionY));
        Assert.Equal((60 << 16, 28 << 16), (p.TraveledX, p.TraveledY));
        Assert.Equal(new DiabloProjectileSpriteOffset(0, 0), p.NativeSpriteOffset);
        var cursor = p.CaptureNativeAnimation()!;
        Assert.Equal((0, 0), (cursor.SpriteOffsetX, cursor.SpriteOffsetY));
        Assert.Equal((-2, 0), (cursor.LightOffsetX, cursor.LightOffsetY));
    }

    // Direction order is SE, SW, E, W, NE, NW, S, N. Expected corrections below use a sample (5,3) remainder.
    [Theory]
    [InlineData(0, false, false, false, 0, 5, 3)]
    [InlineData(0, true, false, false, 0, -27, 3)]
    [InlineData(0, false, true, false, 0, 5, -29)]
    [InlineData(0, true, true, false, 0, -27, -29)]
    [InlineData(1, true, false, false, 1, 5, -29)]
    [InlineData(1, false, true, false, 0, 5, -29)]
    [InlineData(1, true, true, false, 1, 5, -61)]
    [InlineData(2, true, true, false, 0, -27, 3)]
    [InlineData(3, true, true, false, 1, 5, -29)]
    [InlineData(4, true, true, false, 0, -27, 3)]
    [InlineData(5, true, true, false, 1, 5, -29)]
    [InlineData(6, true, true, false, 0, 5, -29)]
    [InlineData(7, true, true, false, 0, 5, 3)]
    [InlineData(0, true, true, true, 1, -27, -61)]
    [InlineData(1, true, true, true, 1, 5, -61)]
    [InlineData(7, false, false, true, 1, 5, -29)]
    public void FireballUsesTheNativeWallAndTransparencyPlacement(int direction, bool northSouthWall, bool eastWestWall,
        bool darkRegion, int tileDelta, int expectedX, int expectedY)
    {
        var (p, world, player, processor) = Fireball(direction, northSouthWall, eastWestWall, darkRegion);
        ulong tick = 0;
        while (p.Phase != AuthoritativeProjectilePhase.Impact && tick < 16) processor.AdvanceTick(++tick, [player]);
        var traveled = (p.TraveledX, p.TraveledY);
        var dx = 50 - p.StartX; var dy = 50 - p.StartY;
        expectedX += (p.TraveledX >> 16) - (dx - dy) * 32 - 5;
        expectedY += (p.TraveledY >> 16) - (dx + dy) * 16 - 3;
        Assert.Equal(AuthoritativeProjectilePhase.Impact, p.Phase);
        Assert.Equal((50 + tileDelta, 50 + tileDelta), (p.PositionX, p.PositionY));
        Assert.Equal(traveled, (p.TraveledX, p.TraveledY));
        var actual = p.NativeSpriteOffset ?? new DiabloProjectileSpriteOffset(
            (p.TraveledX >> 16) - (p.PositionX - p.StartX - p.PositionY + p.StartY) * 32,
            (p.TraveledY >> 16) - (p.PositionX - p.StartX + p.PositionY - p.StartY) * 16);
        Assert.Equal(new DiabloProjectileSpriteOffset(expectedX, expectedY), actual);
        p.NativeMonsterMissile!.ValidateShape(p);
        var cursor = p.CaptureNativeAnimation()!;
        Assert.Equal((expectedX, expectedY), (cursor.SpriteOffsetX ?? actual.X, cursor.SpriteOffsetY ?? actual.Y));
        var px = p.TraveledX >> 16; var py = p.TraveledY >> 16;
        Assert.Equal(((2 * py + px) / 8 - (dx + tileDelta) * 8, (2 * py - px) / 8 - (dy + tileDelta) * 8),
            (cursor.LightOffsetX, cursor.LightOffsetY));
        processor.AdvanceTick(++tick, [player]);
        Assert.Equal((expectedX, expectedY), (p.CaptureNativeAnimation()!.SpriteOffsetX ?? actual.X, p.CaptureNativeAnimation()!.SpriteOffsetY ?? actual.Y));
        Assert.Equal(traveled, (p.TraveledX, p.TraveledY));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void FireballRetainsItsSoleViewersTransparencyEvenWhenTheImpactKillsThem(bool lethal)
    {
        // Native ProcessVisionList retains an active player's vision after death, including the impact tick.
        var f = NativeHellMonsterAiTests.Fixture(108);
        f.Player.PositionX = f.Player.PositionY = 50;
        if (lethal) f.Player.Life = 64;
        var life = f.Player.Life;
        var walls = new[] { 49 * 112 + 50, 50 * 112 + 51 };
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112, blockedCells: walls, missileBlockedCells: walls,
            nativeTransparency: Enumerable.Repeat((ushort)1, 112 * 112).ToArray()));
        var world = new DiabloWorldState(geometry);
        var velocity = DeterministicGridVelocity.CalculateNative(49, 50, 50, 50, 16);
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
            49, 50, 50, 50, 10, AuthoritativeDamageType.Fire, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.Fireball, NativeMissileId = "Fireball", Speed = 16, ImpactLifetime = 0,
            VelocityX = velocity.X, VelocityY = velocity.Y,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Fireball, f.Target)
                with { SourceMinimumDamage = 10, SourceMaximumDamage = 10 },
        };
        world.Projectiles.Add(p.EntityId, p);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1));
        ulong tick = 0;
        while (tick < 16 && p.Phase != AuthoritativeProjectilePhase.Impact)
            processor.AdvanceTick(++tick, [f.Player]);
        Assert.Equal(AuthoritativeProjectilePhase.Impact, p.Phase);
        Assert.Equal(lethal ? 0 : life - 1280, f.Player.Life); // Native flight hit, then the explosion centre.
        Assert.Equal(lethal, f.Player.CombatMode == DiabloPlayerCombatMode.Death);
        Assert.Equal((50, 50), (p.PositionX, p.PositionY));
        Assert.Equal(new DiabloProjectileSpriteOffset((p.TraveledX >> 16) - 32 - 32, (p.TraveledY >> 16) - 16 - 32),
            p.NativeSpriteOffset);
        processor.AdvanceTick(++tick, [f.Player]);
        Assert.Equal((50, 50), (p.PositionX, p.PositionY));
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void FireballUsesTheLastVisionPassWhenAWalkRevealsOrHidesItsRegion(bool initiallyVisible, bool orderedCommands)
    {
        // Native GameLogic: DoWalk queues ChangeVisionXY; missiles run before ProcessVisionList commits it.
        var f = NativeHellMonsterAiTests.Fixture(108);
        var visibleX = 50 + f.Player.LightRadius;
        f.Player.PositionX = initiallyVisible ? visibleX : visibleX + 1; f.Player.PositionY = 51;
        var direction = initiallyVisible ? 1 : -1;
        f.Player.CurrentAction = new(DiabloPlayerActionKind.Move, 0, 8, 8, 8) { DirectionX = direction };
        f.Player.CombatMode = DiabloPlayerCombatMode.WalkSideways; f.Player.CombatModeEndTick = 8;
        var transparency = Enumerable.Repeat((ushort)2, 112 * 112).ToArray();
        transparency[50 * 112 + 50] = transparency[51 * 112 + 50] = 1;
        var walls = new[] { 50 * 112 + 50, 49 * 112 + 50, 50 * 112 + 51 };
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112, blockedCells: walls, missileBlockedCells: walls, nativeTransparency: transparency));
        var world = new DiabloWorldState(geometry);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1));
        void Advance(ulong tick) {
            if (orderedCommands) processor.AdvanceTickWithCommands(tick, [f.Player], _ => []);
            else processor.AdvanceTick(tick, [f.Player]);
        }
        Advance(7); // Last pass sees region 1 at the vision radius or one tile beyond it.
        var velocity = DeterministicGridVelocity.CalculateNative(49, 50, 50, 50, 16);
        AuthoritativeProjectile Spawn(uint id) {
            var p = new AuthoritativeProjectile(id, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
                49, 50, 50, 50, 10, AuthoritativeDamageType.Fire, 0, 255) {
                Behavior = AuthoritativeProjectileBehavior.Fireball, NativeMissileId = "Fireball", Speed = 16, ImpactLifetime = 0,
                VelocityX = velocity.X, VelocityY = velocity.Y, TraveledX = velocity.X, TraveledY = velocity.Y,
                NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Fireball, f.Target)
                    with { SourceMinimumDamage = 10, SourceMaximumDamage = 10 },
            };
            world.Projectiles.Add(id, p); return p;
        }
        void AssertPlacement(AuthoritativeProjectile p, bool visible) {
            Assert.Equal(AuthoritativeProjectilePhase.Impact, p.Phase);
            Assert.Equal(visible ? (50, 50) : (51, 51), (p.PositionX, p.PositionY));
            Assert.Equal(new DiabloProjectileSpriteOffset((p.TraveledX >> 16) - 32 - 32,
                (p.TraveledY >> 16) - 16 - 32 - (visible ? 0 : 32)), p.NativeSpriteOffset);
        }
        var duringMove = Spawn(1000);
        Advance(8);
        Assert.Equal(initiallyVisible ? (visibleX + 1, 51) : (visibleX, 51), (f.Player.PositionX, f.Player.PositionY));
        AssertPlacement(duringMove, initiallyVisible);
        var afterVisionPass = Spawn(1001);
        Advance(9);
        AssertPlacement(afterVisionPass, !initiallyVisible); // The next missile must see the newly committed vision.
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void VisionRemainsDerivedFromTheLastPassAndRestoresWithoutNewSaveFields(bool cohort)
    {
        var f = NativeHellMonsterAiTests.Fixture(108); f.Player.PositionX = f.Player.PositionY = 51;
        var transparency = Enumerable.Repeat((ushort)2, 112 * 112).ToArray(); transparency[51 * 112 + 50] = 1;
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new(5, 112, 112, nativeTransparency: transparency));
        var world = new DiabloWorldState(geometry);
        var saved = world.CaptureCohortInfrastructure();
        var bytes = System.Text.Json.JsonSerializer.Serialize(saved);
        world.ProcessNativeVision([f.Player]);
        Assert.True(world.IsNativeTransparencyVisible(world.FindLevelGeometry(5)!, 50, 51));
        Assert.Equal(bytes, System.Text.Json.JsonSerializer.Serialize(world.CaptureCohortInfrastructure()));
        f.Player.PositionX = f.Player.PositionY = 90;
        world.ProcessNativeVision([f.Player], initializeOnly: true);
        Assert.True(world.IsNativeTransparencyVisible(world.FindLevelGeometry(5)!, 50, 51));
        if (cohort) world.RestoreCohortInfrastructure(saved);
        else world.RestoreWorldMutations([]);
        world.ProcessNativeVision([f.Player], initializeOnly: true);
        Assert.False(world.IsNativeTransparencyVisible(world.FindLevelGeometry(5)!, 50, 51));
        Assert.Equal(bytes, System.Text.Json.JsonSerializer.Serialize(world.CaptureCohortInfrastructure()));
    }

    [Fact]
    public void FireballShiftPastTheDungeonEdgeIsDeletedByNativePutMissile()
    {
        var f = NativeHellMonsterAiTests.Fixture(108); f.Player.PositionX = f.Player.PositionY = 90;
        var transparency = Enumerable.Repeat((ushort)1, 112 * 112).ToArray(); transparency[111 * 112 + 111] = 2;
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new(5, 112, 112, blockedCells: [111 * 112 + 111],
            missileBlockedCells: [111 * 112 + 111], nativeTransparency: transparency));
        var world = new DiabloWorldState(geometry);
        var v = DeterministicGridVelocity.CalculateNative(111, 110, 111, 111, 16);
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
            111, 110, 111, 111, 10, AuthoritativeDamageType.Fire, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.Fireball, NativeMissileId = "Fireball", Speed = 16, ImpactLifetime = 0,
            VelocityX = v.X, VelocityY = v.Y,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Fireball, f.Target),
        };
        world.Projectiles.Add(p.EntityId, p);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1));
        for (ulong tick = 1; tick <= 16 && world.Projectiles.Count != 0; tick++) processor.AdvanceTick(tick, [f.Player]);
        Assert.Empty(world.Projectiles);
        Assert.Equal((112, 112), (p.PositionX, p.PositionY));
    }

    private static (AuthoritativeProjectile, DiabloWorldState, AuthoritativePlayerState, DiabloCombatCommandProcessor) Fireball(
        int direction, bool northSouthWall, bool eastWestWall, bool darkRegion)
    {
        var f = NativeHellMonsterAiTests.Fixture(108);
        var starts = new[] { (49, 50), (50, 49), (49, 51), (51, 49), (50, 51), (51, 50), (49, 49), (51, 51) };
        var (x, y) = starts[direction];
        var blocked = new List<int> { 50 * 112 + 50 };
        if (northSouthWall) blocked.Add(49 * 112 + 50);
        if (eastWestWall) blocked.Add(50 * 112 + 51);
        var transparency = darkRegion ? Enumerable.Repeat((ushort)2, 112 * 112).ToArray() : [];
        if (darkRegion) { transparency[50 * 112 + 50] = 1; f.Player.PositionX = 52; f.Player.PositionY = 52; }
        else f.Player.PositionX = f.Player.PositionY = 80;
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112, blockedCells: blocked, missileBlockedCells: blocked, nativeTransparency: transparency));
        var world = new DiabloWorldState(geometry);
        var velocity = DeterministicGridVelocity.CalculateNative(x, y, 50, 50, 16);
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 5,
            x, y, 50, 50, 10, AuthoritativeDamageType.Fire, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.Fireball, NativeMissileId = "Fireball", Speed = 16, ImpactLifetime = 0,
            VelocityX = velocity.X, VelocityY = velocity.Y,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Fireball, f.Target)
                with { SourceMinimumDamage = 10, SourceMaximumDamage = 10 },
        };
        world.Projectiles.Add(p.EntityId, p);
        return (p, world, f.Player, new(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1)));
    }
}
