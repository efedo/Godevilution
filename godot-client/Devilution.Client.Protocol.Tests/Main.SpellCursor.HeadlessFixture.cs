using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

// Links the production right-click, spell cursor and click-target methods; the scene and keys are substituted.
public partial class Main
{
    private bool PlayConnected => SpellTest is not null || client?.IsConnected == true;
    private int PendingCommands => SpellTest?.Pending ?? 1;
    private ulong NextCommandTick => SpellTest?.NextCommandTick ?? 0;
    private bool PathsToCells => true;
    private bool HumanPlay => SpellTest is not null;
    private bool ShiftKeyDown => SpellTest?.Shift == true;
    private bool RightButtonDown => SpellTest?.RightHeld == true;
    private Vector2 WorldPointer => default;
    private bool PanelTakesPointer => SpellTest?.OverPanel == true;
    private bool IsWorldPointer(Vector2 _) => true;
    private void SayHero(NativeHeroLine line) => SpellTest!.Said.Add(line.Speech);

    /** The scene the cursor sees, and what the clicks did. */
    internal sealed class SpellScene
    {
        public List<NativePickCandidate> Entities { get; } = [];
        public (int X, int Y) Tile { get; set; }
        public bool Shift { get; set; }
        public bool RightHeld { get; set; }
        public bool OverPanel { get; set; }
        public List<NativeHeroSpeech> Said { get; } = [];
        public List<Command> Sent { get; } = [];
        public List<(MapPoint Tile, uint? Attack)> PrimaryClicks { get; } = [];
        public int Pending { get; set; }
        public ulong NextCommandTick { get; set; }
        public HashSet<(int X, int Y)> Walls { get; } = [];
        public bool InventoryOpened { get; set; }
    }

    internal SpellScene? SpellTest { get; private set; }

    internal SpellScene BeginSpellTest(Snapshot snapshot)
    {
        model.Apply(new(Snapshot: snapshot));
        world = new HeadlessWorld();
        hud.Scene = world.Scene = SpellTest = new();
        ClassicInterface = true;
        return SpellTest;
    }

    internal void ApplySpellTest(Snapshot snapshot) => model.Apply(new(Snapshot: snapshot));
    internal void PlaceTestObject(int x, int y, uint id) { world!.TestDoor = new(x, y); world.TestObject = id; }
    internal bool SpellArmed => spellSourceArmed;
    internal void ArmForLeftClick(AuthoritativeSpellSource source) => ReadySpellSource(source, armLeftClick: true);
    internal bool RightClick() => TryClassicRightClick(default, new(SpellTest!.Tile.X, SpellTest.Tile.Y));
    /** Main._UnhandledInput: the spell cursor first, else the ordinary click. */
    internal bool LeftClick()
    {
        var target = new Vector2I(SpellTest!.Tile.X, SpellTest.Tile.Y);
        if (TryClassicSpellCursorClick(default, target)) return true;
        HandlePrimaryWorldClick(default, target, walkOnEmpty: true);
        return false;
    }
    internal bool UseItemScroll(PlayerItemLocation location, uint slot, ItemStateSnapshot item)
        => UseScroll(new() { Location = location, Slot = slot, StableItemId = item.StableItemId }, item);
    internal void WaitForHero() => UpdateWaitingCast();
    internal ulong LastSequence => queuedSequence;
    internal void Renumber(ulong previous, ulong next) => ObserveCastRetry(previous, next);
    internal void SendOther(Command command) => Queue(command);
    internal void NewSession() => ResetPresentationForNewSession();
    /** The host's answer to the last command. */
    internal void Answer(CommandRejectReason? refused = null, ulong sequence = 0, ulong tick = 1) => ObserveCastResult(new() {
        ClientSequence = sequence != 0 ? sequence : queuedSequence, AppliedTick = tick, ServerReceiptSequence = 1,
        Status = refused is null ? CommandStatus.Accepted : CommandStatus.Rejected, RejectReason = refused ?? CommandRejectReason.Unspecified,
    });
    internal void HoldSpell() => UpdateHeldSpell(model.Snapshot!.Players[0]);
    internal bool PadCast(AuthoritativeSpellSource source, bool monsterSelected = false)
        => TryClassicPadCast(model.Snapshot!.Players[0], source, monsterSelected);

    /** The target choice of the production HandlePrimaryWorldClick, without its commands. */
    private void HandlePrimaryWorldClick(Vector2 pointer, Vector2I target, bool walkOnEmpty)
    {
        var tile = ResolveNativeWorldClickTile(pointer, target);
        SpellTest!.PrimaryClicks.Add((tile, NativeClickMonsterAt(tile) ?? ClickCombatTarget(new(tile.X, tile.Y))));
    }

    private sealed partial class HeadlessHud
    {
        public SpellScene? Scene { get; set; }
        public bool ClassicCursorActive => false;
        public bool NativeOwnedItemTargeting => false;
        public MapPoint? ClassicTriggerTile => null;
        public void OpenInventoryForTool() => Scene!.InventoryOpened = true;
        public MapPoint? LastCursorTile(uint _) => null;
        public NativeUiSpellInfo? NativeSpellInfo(uint _) => null;
    }

    private sealed partial class HeadlessWorld
    {
        public SpellScene? Scene { get; set; }
        public Vector2I ScreenToTile(Vector2 _) => new(Scene!.Tile.X, Scene.Tile.Y);
        public Vector2I? NativeTownerTileAt(Vector2 _) => null;
        public bool IsOnLevel(int x, int y) => x is >= 0 and < 112 && y is >= 0 and < 112;
        public bool IsMissileBlocked(int x, int y) => Scene!.Walls.Contains((x, y));
        public bool IsTileLit(int x, int y) => true;
        public uint? HoverObjectEntityIdAt(Vector2I tile)
            => Scene!.Entities.Where(value => value.Kind == NativeHoverKind.Object && (value.X, value.Y) == (tile.X, tile.Y))
                .Select(value => (uint?)value.Id).FirstOrDefault();
        public bool TryNativeCursorPick(Vector2 _, NativePointerMode? cursor, out NativePickCandidate? pick)
        {
            pick = NativeCursorPick.Select(Scene!.Entities, Scene.Tile, false, false, !NativeSpellCursor.PlayerOnly(cursor), -1, -1);
            return true;
        }
    }
}
