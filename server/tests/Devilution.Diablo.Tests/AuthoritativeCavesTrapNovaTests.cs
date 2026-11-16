using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesTrapNovaTests
{
    private static readonly AuthoritativeSpellCatalog Spells = AuthoritativeSpellCatalog.LoadTsv("spells.tsv",
        File.ReadAllText(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "server/content/base/spells.tsv")));

    [Theory] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    public void ChestNovaKeepsNativeDamageDrawsRayOrderAndCheckpointShape(int depth)
    {
        var random = new DeterministicLegacyRandom(2588);
        var expected = new DeterministicLegacyRandom(2588);
        var damage = depth / 2 + expected.GenerateRnd(3) + expected.GenerateRnd(3) + expected.GenerateRnd(3);
        var controller = DiabloCombatCommandProcessor.AddObjectTrapMissile(10, 11, 11, (uint)depth, 4,
            50, 50, 51, 51, 0, 42, true, random, depth);
        Assert.Equal(expected.State, random.State); Assert.Equal(damage, controller.Damage);
        var snapshot = Capture(controller); controller.NativeTrapArrow!.ValidateShape(snapshot);
        Assert.Throws<InvalidDataException>(() => controller.NativeTrapArrow.ValidateShape(snapshot with { Speed = 1 }));
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112);
        world.Projectiles.Add(controller.EntityId, controller);
        var processor = new DiabloCombatCommandProcessor(world, Spells, new(10, 1, 100), random);
        processor.ProcessTrapNova(controller);
        Assert.Equal(36, world.Projectiles.Count);
        Assert.DoesNotContain(controller.EntityId, world.Projectiles.Keys);
        var balls = world.Projectiles.Values.ToArray();
        Assert.Equal(new[] { (54, 50), (46, 50), (46, 50), (54, 50) }, balls.Take(4).Select(b => (b.TargetX, b.TargetY)));
        foreach (var ball in balls) {
            Assert.Equal(expected.RandomIntBetween(1, 8) - 1, ball.NativePresentationInitialFrame);
            ball.NativeTrapArrow!.ValidateShape(Capture(ball));
            Assert.Equal(damage, ball.Damage);
        }
        Assert.Equal(expected.State, random.State);
        Assert.Throws<InvalidDataException>(() => balls[0].NativeTrapArrow!.ValidateShape(Capture(balls[0]) with { Speed = 32 }));
        Assert.Throws<InvalidDataException>(() => balls[0].NativeTrapArrow!.ValidateShape(Capture(balls[0]) with { TraveledX = 1 }));
    }

    [Theory] [InlineData(8, true)] [InlineData(13, true)] [InlineData(9, false)]
    public void NovaCannotBeForgedAsAnotherTrapFamily(int depth, bool intrinsic)
    {
        var random = new DeterministicLegacyRandom(2588);
        Assert.Throws<InvalidDataException>(() => DiabloCombatCommandProcessor.AddObjectTrapMissile(10, 11, 11, 9, 4,
            50, 50, 51, 51, 0, 42, intrinsic, random, depth));
        Assert.Equal(2588U, random.State);
    }

    internal static DiabloProjectileState Capture(AuthoritativeProjectile p)
        => new(p.EntityId, p.SourceEntityId, p.TargetEntityId, p.SpellId, p.LevelId, p.PositionX, p.PositionY,
            p.TargetX, p.TargetY, p.Damage, p.DamageType, p.AreaRadius, p.RemainingTicks) {
            Behavior = p.Behavior, NativeMissileId = p.NativeMissileId, Phase = p.Phase,
            StartX = p.StartX, StartY = p.StartY, TraveledX = p.TraveledX, TraveledY = p.TraveledY,
            VelocityX = p.VelocityX, VelocityY = p.VelocityY, Speed = p.Speed,
            OriginalDirection = p.OriginalDirection, NativeTrapArrow = p.NativeTrapArrow,
        };
}
