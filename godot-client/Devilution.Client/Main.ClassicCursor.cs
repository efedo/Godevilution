using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

/** Host commands for the Classic item cursor: placements, TryDropItem and their receipts. */
public partial class Main
{
    private void WireClassicCursor(HudPresentation presentation)
    {
        presentation.ClassicItemCommand = command => client?.IsConnected == true && !SessionMenuBlocksGameInput ? Queue(command) : 0;
        presentation.ClassicDropRequested = DropClassicItem;
        presentation.InterfaceSound += id => Audio?.PlayInterface(id);
    }

    /** TryDropItem: the first free tile around the player's future position, starting with the facing direction. */
    private ulong DropClassicItem(NativeLocatedItem item)
    {
        if (client?.IsConnected != true || SessionMenuBlocksGameInput || model.Snapshot is not { } snapshot
            || snapshot.Players.FirstOrDefault() is not { Life: > 0 } player || ClassicDropTile(snapshot, player) is not { } tile
            || NativeCursorPaste.Drop(item, tile) is not { } command) return 0;
        return Queue(command);
    }

    /** A world click with the server's own cursor item (split gold) drops it the same way. */
    private bool DropClassicServerHeldItem(PlayerSnapshot player)
    {
        if (model.Snapshot is not { } snapshot || ClassicDropTile(snapshot, player) is not { } tile) return true;
        Queue(new Command { DropHeldItemRequested = new DropHeldItemRequested { TargetX = tile.X, TargetY = tile.Y } });
        return true;
    }

    private static (int X, int Y)? ClassicDropTile(Snapshot snapshot, PlayerSnapshot player)
    {
        var origin = AuthoritativePlayerPositionProjection.Resolve(player);
        return NativeCursorPaste.FindAdjacentPosition((origin.X, origin.Y), (int)player.FacingDirection,
            (x, y) => CanPutClassicItem(snapshot, player, x, y));
    }

    /** CanPut as far as the snapshot knows it: open floor with no object, item, monster or other player. */
    internal static bool CanPutClassicItem(Snapshot snapshot, PlayerSnapshot player, int x, int y)
    {
        var level = player.LevelId;
        if (snapshot.LevelGeometry.FirstOrDefault(row => row.LevelId == level) is { } geometry) {
            if (x < 0 || y < 0 || x >= geometry.Width || y >= geometry.Height) return false;
            var cell = y * geometry.Width + x;
            if (geometry.BlockedCells.Contains(cell) || geometry.StaticObjectBlockedCells.Contains(cell)) return false;
        }
        return !snapshot.Objects.Any(row => row.LevelId == level && row.PositionX == x && row.PositionY == y && !row.Destroyed)
            && !snapshot.WorldItems.Any(row => row.LevelId == level && row.PositionX == x && row.PositionY == y)
            && !snapshot.Monsters.Any(row => row.Alive && row.LevelId == level && row.PositionX == x && row.PositionY == y)
            && !snapshot.Players.Skip(1).Any(row => row.LevelId == level && row.PositionX == x && row.PositionY == y);
    }
}
