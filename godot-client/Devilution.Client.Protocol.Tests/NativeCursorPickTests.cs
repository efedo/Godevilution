using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** cursor.cpp CheckCursorActions picking, the outline ink of the indexed world and Shift stand-ground. */
public sealed class NativeCursorPickTests
{
    private const uint Sarcophagus = 48, Barrel = 57, CathedralDoor = 1;

    /** An 8x8 frame shaped like a tall object: opaque body in rows 1..7 of columns 2..5, transparent elsewhere. */
    private static NativeAtlasOpacity Body()
    {
        var rgba = new byte[8 * 8 * 4];
        for (var y = 1; y < 8; y++)
            for (var x = 2; x < 6; x++) rgba[(y * 8 + x) * 4 + 3] = 255;
        return NativeAtlasOpacity.FromRgba(8, 8, rgba);
    }

    private static NativePickSprite Sprite(double left, double top, double scale = 1)
        => new(left, top, 8 * scale, 8 * scale, 0, 0, 8, 8, Body());

    private static NativePickCandidate Object(uint id, uint nativeObjectId, int x, int y, NativePickSprite? sprite = null)
        => new(NativeHoverKind.Object, id, x, y, NativeCursorPick.ObjectRegion(nativeObjectId), sprite);

    private static NativePickCandidate Monster(uint id, uint? type, int x, int y, NativePickSprite? sprite = null)
        => new(NativeHoverKind.Monster, id, x, y, NativeCursorPick.MonsterRegion(type), sprite);

    [Fact]
    public void ClickingASarcophagusBodyTwoTilesNorthSelectsItThroughItsSprite()
    {
        NativePickCandidate[] candidates = [Object(7, Sarcophagus, 10, 10, Sprite(100, 50))];
        var hit = NativeCursorPick.Select(candidates, (8, 8), flip: false, town: false, monsters: true, 103.5, 52.5);
        Assert.NotNull(hit);
        Assert.Equal((NativeHoverKind.Object, 7u, 10, 10), (hit.Value.Kind, hit.Value.Id, hit.Value.X, hit.Value.Y));
        // A transparent pixel inside the frame rectangle selects nothing, and the tile rules find nothing two tiles away.
        Assert.Null(NativeCursorPick.Select(candidates, (8, 8), false, false, true, 100.5, 50.5));
        // Scaled destinations map back to atlas pixels.
        NativePickCandidate[] scaled = [Object(7, Sarcophagus, 10, 10, Sprite(100, 50, scale: 2))];
        Assert.Equal(7u, NativeCursorPick.Select(scaled, (8, 8), false, false, true, 106.5, 55.5)?.Id);
        Assert.Null(NativeCursorPick.Select(scaled, (8, 8), false, false, true, 102.5, 55.5));
    }

    [Fact]
    public void ABarrelBodySelectsTheBarrelAndItsTile()
    {
        NativePickCandidate[] candidates = [Object(9, Barrel, 20, 21, Sprite(300, 200))];
        var hit = NativeCursorPick.Select(candidates, (19, 20), false, false, true, 304, 205);
        Assert.Equal(9u, hit?.Id);
        Assert.Equal((20, 21), (hit!.Value.X, hit.Value.Y));
        Assert.Equal(NativeCursorPick.BottomMiddle, NativeCursorPick.ObjectRegion(Barrel));
    }

    [Theory]
    [InlineData(9, 9, false)]   // the south tile, Middle
    [InlineData(10, 10, false)] // the object's own tile, Bottom
    [InlineData(10, 9, true)]   // the flip-side neighbour (0,+1), Middle
    [InlineData(9, 10, false)]  // the other side (+1,0), Middle
    public void TrySelectObjectFindsASarcophagusFromItsTileAndTheTilesAboveIt(int tileX, int tileY, bool flip)
    {
        NativePickCandidate[] candidates = [Object(7, Sarcophagus, 10, 10)];
        Assert.Equal(7u, NativeCursorPick.Select(candidates, (tileX, tileY), flip, false, true, 0, 0)?.Id);
        Assert.Null(NativeCursorPick.Select(candidates, (11, 11), flip, false, true, 0, 0));
    }

    [Fact]
    public void DoorsUseTheirStateRegionAndChestsOnlyTheirOwnTile()
    {
        // A closed Cathedral door is Bottom|Middle; an open one keeps only Middle, so its own tile no longer selects it.
        NativePickCandidate[] closed = [new(NativeHoverKind.Object, 3, 5, 5, NativeSelectionRegion.Bottom | NativeSelectionRegion.Middle)];
        NativePickCandidate[] open = [new(NativeHoverKind.Object, 3, 5, 5, NativeSelectionRegion.Middle)];
        Assert.Equal(3u, NativeCursorPick.Select(closed, (5, 5), false, false, true, 0, 0)?.Id);
        Assert.Equal(3u, NativeCursorPick.Select(closed, (4, 4), false, false, true, 0, 0)?.Id);
        Assert.Null(NativeCursorPick.Select(open, (5, 5), false, false, true, 0, 0));
        Assert.Equal(3u, NativeCursorPick.Select(open, (4, 4), false, false, true, 0, 0)?.Id);
        Assert.Equal(NativeCursorPick.BottomMiddle, NativeCursorPick.ObjectRegion(CathedralDoor));
        // Chests are Bottom only; decorations have no region and are never picked.
        Assert.Equal(NativeSelectionRegion.Bottom, NativeCursorPick.ObjectRegion(5));
        Assert.Null(NativeCursorPick.Select([Object(4, 5, 5, 5)], (4, 4), false, false, true, 0, 0));
        Assert.Null(NativeCursorPick.Select([Object(4, 0, 5, 5)], (5, 5), false, false, true, 0, 0));
    }

    [Fact]
    public void TrySelectMonsterUsesTheMonsterRegionAndTheLastMatchingOffset()
    {
        // MT_BALROG reaches two tiles south (Top); an ordinary monster does not.
        Assert.Equal(5u, NativeCursorPick.Select([Monster(5, 88, 12, 12)], (10, 10), false, false, true, 0, 0)?.Id);
        Assert.Null(NativeCursorPick.Select([Monster(5, 1, 12, 12)], (10, 10), false, false, true, 0, 0));
        Assert.Equal(6u, NativeCursorPick.Select([Monster(6, 1, 11, 11)], (10, 10), false, false, true, 0, 0)?.Id);
        // Later checks overwrite earlier ones: the cursor tile (Bottom) beats the Top reach.
        Assert.Equal(8u, NativeCursorPick.Select([Monster(5, 88, 12, 12), Monster(8, 1, 10, 10)], (10, 10), false, false, true, 0, 0)?.Id);
        // Flying monsters have no Bottom; the golem has no region at all.
        Assert.Null(NativeCursorPick.Select([Monster(5, 38, 10, 10)], (10, 10), false, false, true, 0, 0));
        Assert.Equal(NativeSelectionRegion.None, NativeCursorPick.MonsterRegion(109));
        Assert.Equal(NativeCursorPick.BottomMiddle, NativeCursorPick.MonsterRegion(null));
        // Town and player-only cursors never select monsters.
        Assert.Null(NativeCursorPick.Select([Monster(6, 1, 11, 11)], (10, 10), false, true, true, 0, 0));
        Assert.Null(NativeCursorPick.Select([Monster(6, 1, 11, 11)], (10, 10), false, false, false, 0, 0));
    }

    [Fact]
    public void AMonsterBodyIsPickedByItsSpriteAndTheFrontSpriteWins()
    {
        var monster = Monster(5, 1, 8, 8, Sprite(100, 50));
        Assert.Equal(5u, NativeCursorPick.Select([monster], (6, 6), false, false, true, 103, 55)?.Id);
        // An object rendered in front (one tile further south) covering the same pixel wins.
        var front = Object(7, Sarcophagus, 9, 9, Sprite(100, 50));
        Assert.Equal(7u, NativeCursorPick.Select([monster, front], (6, 6), false, false, true, 103, 55)?.Id);
        // On one tile, the monster is tested before the object.
        var sameTile = Object(7, Sarcophagus, 8, 8, Sprite(100, 50));
        Assert.Equal(5u, NativeCursorPick.Select([sameTile, monster], (6, 6), false, false, true, 103, 55)?.Id);
    }

    [Fact]
    public void ThePreviouslySelectedMonsterKeepsTheCursorWhileATileRuleStillMatchesIt()
    {
        NativePickCandidate[] pair = [Monster(5, 88, 12, 12), Monster(8, 1, 10, 10)];
        uint? Pick(uint? previous, bool monsters = true, params NativePickCandidate[] all)
            => NativeCursorPick.Select(all, (10, 10), false, false, monsters, 103, 55, previous)?.Id;
        Assert.Equal(8u, Pick(null, true, pair));
        Assert.Equal(5u, Pick(5, true, pair));
        Assert.Equal(8u, Pick(99, true, pair)); // gone: any valid monster
        Assert.Null(Pick(5, false, pair));
        // A sprite under the cursor wins over pcurstemp.
        Assert.Equal(8u, Pick(5, true, Monster(5, 88, 12, 12), Monster(8, 1, 10, 10, Sprite(100, 50))));
    }

    [Fact]
    public void PlayersFollowTrySelectPlayerWithTheResurrectCursorReachingTheDeadAround()
    {
        static NativePickCandidate Hero(uint id, int x, int y, bool dead = false, NativePickSprite? sprite = null)
            => new(NativeHoverKind.Player, id, x, y, NativeCursorPick.BottomMiddle, sprite, Dead: dead);
        static uint? Pick(NativePickCandidate[] all, bool flip = false, bool resurrect = false, double x = 0)
            => NativeCursorPick.Select(all, (10, 10), flip, false, monsters: false, x, x == 0 ? 0 : 55, resurrect: resurrect)?.Id;

        // The living: flip neighbour, own tile, south tile; the later rule wins.
        Assert.Equal(2u, Pick([Hero(2, 11, 10)]));
        Assert.Null(Pick([Hero(2, 11, 10)], flip: true));
        Assert.Equal(2u, Pick([Hero(2, 10, 11)], flip: true));
        Assert.Equal(4u, Pick([Hero(2, 11, 10), Hero(3, 10, 10), Hero(4, 11, 11)]));
        // The dead only on the cursor tile, unless Resurrect is up.
        Assert.Null(Pick([Hero(2, 11, 10, dead: true)]));
        Assert.Null(Pick([Hero(2, 11, 11, dead: true)]));
        Assert.Equal(2u, Pick([Hero(2, 10, 10, dead: true)]));
        foreach (var (x, y) in new[] { (9, 9), (9, 11), (11, 9), (11, 11) }) {
            Assert.Equal(2u, Pick([Hero(2, x, y, dead: true)], resurrect: true));
            Assert.Null(Pick([Hero(2, x + 4, y, dead: true)], resurrect: true));
        }
        Assert.Equal(3u, Pick([Hero(2, 9, 9, dead: true), Hero(3, 11, 11)], resurrect: true));
        // A dead body is picked by its sprite with any cursor.
        Assert.Equal(2u, Pick([Hero(2, 12, 12, dead: true, Sprite(100, 50))], x: 103));
    }

    [Fact]
    public void PlayerOnlyCursorsPreferAPlayerToATownerAndNeverTakeAMonster()
    {
        Assert.Equal(new(NativeHoverKind.Player, 3), NativeHoverTargets.Select(true, false, true, 1, null, 3, null, null));
        Assert.Equal(new(NativeHoverKind.Towner, 1), NativeHoverTargets.Select(true, false, true, 1, null, null, 7, null));
        Assert.Equal(new(NativeHoverKind.Towner, 1), NativeHoverTargets.Select(true, false, false, 1, null, 3, null, null));
        Assert.Equal(new(NativeHoverKind.Player, 3), NativeHoverTargets.Select(false, false, true, null, 9, 3, null, null));
    }

    [Fact]
    public void TrySelectItemUsesTheFlipNeighbour()
    {
        NativePickCandidate[] item = [new(NativeHoverKind.Item, 4, 11, 10, NativeCursorPick.BottomMiddle)];
        Assert.Equal(4u, NativeCursorPick.Select(item, (10, 10), flip: false, false, true, 0, 0)?.Id);
        Assert.Null(NativeCursorPick.Select(item, (10, 10), flip: true, false, true, 0, 0));
    }

    [Fact]
    public void LargeObjectsAreFoundThroughTheirFootprintCellsAndTargetTheirAnchor()
    {
        // AddSarcophagus marks (x, y-1): the cursor two tiles north-west reaches it through the south rule.
        NativePickCandidate[] sarcophagus = [new(NativeHoverKind.Object, 7, 10, 10, NativeCursorPick.ObjectRegion(Sarcophagus),
            Footprint: NativeCursorPick.ObjectFootprint(Sarcophagus))];
        var hit = NativeCursorPick.Select(sarcophagus, (9, 8), false, false, true, 0, 0);
        Assert.Equal((7u, 10, 10), (hit!.Value.Id, hit.Value.X, hit.Value.Y));
        Assert.Equal(NativePickFootprint.LargeFountain, NativeCursorPick.ObjectFootprint(76));
        Assert.True(new NativePickCandidate(NativeHoverKind.Object, 1, 5, 5, NativeCursorPick.BottomMiddle,
            Footprint: NativePickFootprint.LargeFountain).Occupies(4, 4));
        Assert.Equal(NativePickFootprint.Single, NativeCursorPick.ObjectFootprint(Barrel));
    }

    [Fact]
    public void HeadlessAndScriptedRunsKeepTheExactTile()
    {
        // cursor.cpp TrySelectPixelBased returns early for demos and headless mode; acceptance bots are scripted.
        Assert.True(NativeCursorPick.Enabled(headless: false, scripted: false));
        Assert.False(NativeCursorPick.Enabled(headless: true, scripted: false));
        Assert.False(NativeCursorPick.Enabled(headless: false, scripted: true));
    }

    [Fact]
    public void AtlasOpacityKeepsOneBitPerPixel()
    {
        var mask = Body();
        Assert.True(mask.IsOpaque(2, 1));
        Assert.False(mask.IsOpaque(1, 1));
        Assert.False(mask.IsOpaque(2, 0));
        Assert.False(mask.IsOpaque(-1, 3));
        Assert.False(mask.IsOpaque(8, 3));
        Assert.Throws<ArgumentException>(() => NativeAtlasOpacity.FromRgba(2, 2, new byte[15]));
    }

    [Fact]
    public void OutlinesInTheIndexedWorldWriteTheirPaletteIndex()
    {
        // native_decode reads R and G as the two light samples and B as their mix, alpha above 0.75.
        const float index = NativeHoverTargets.MonsterOutline / 255f;
        Assert.Equal((index, index, 0f, 1f), NativeOutlineInk.Ink(true, NativeHoverTargets.MonsterOutline, (0.9f, 0.1f, 0.1f)));
        Assert.Equal((0.9f, 0.1f, 0.1f, 1f), NativeOutlineInk.Ink(false, NativeHoverTargets.MonsterOutline, (0.9f, 0.1f, 0.1f)));
    }

    [Fact]
    public void ShiftClickAttacksInPlaceAndNeverWalks()
    {
        Assert.Equal(NativeStandGroundClick.AttackCell, NativeStandGround.Resolve(true, false, false, null, null));
        Assert.Equal(NativeStandGroundClick.AttackMonster, NativeStandGround.Resolve(true, false, false, 5, null));
        Assert.Equal(NativeStandGroundClick.BreakObject, NativeStandGround.Resolve(true, false, false, null, 9));
        Assert.Equal(NativeStandGroundClick.None, NativeStandGround.Resolve(false, false, false, null, null));
        Assert.Equal(NativeStandGroundClick.None, NativeStandGround.Resolve(true, true, false, null, null));
        Assert.Equal(NativeStandGroundClick.None, NativeStandGround.Resolve(true, false, true, null, null));
        var attack = NativeStandGround.CellAttack(12, 7);
        Assert.True(attack.TargetCell);
        Assert.Equal((0u, 12, 7), (attack.TargetEntityId, attack.TargetX, attack.TargetY));
        Assert.True(NativeStandGround.Near(10, 10, 11, 9));
        Assert.False(NativeStandGround.Near(10, 10, 12, 10));
    }

    [Fact]
    public void AHeldStandGroundAttackRepeatsOnlyWhenThePlayerCanAct()
    {
        Assert.True(NativeStandGround.RepeatDue(true, PlayerCombatMode.Stand, 0));
        Assert.False(NativeStandGround.RepeatDue(false, PlayerCombatMode.Stand, 0));
        Assert.False(NativeStandGround.RepeatDue(true, PlayerCombatMode.Attack, 0));
        Assert.False(NativeStandGround.RepeatDue(true, PlayerCombatMode.Stand, 1));
    }
}
