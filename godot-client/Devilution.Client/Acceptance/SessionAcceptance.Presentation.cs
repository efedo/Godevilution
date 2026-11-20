using Devilution.Protocol.V1;
using Godot;
using static Devilution.Client.Protocol.AuthoritativeCommandAckValidator;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task VerifyResponsiveLayout(Main main, string directory, bool capture)
    {
        var sizes = new[] { new Vector2I(960, 600), new Vector2I(1028, 720), new Vector2I(1280, 720) };
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        var panel = (Control)main.FindChild("HudPanel", true, false);
        var header = (Control)main.FindChild("StatusPanel", true, false);
        var world = (Control)main.FindChild("WorldArea", true, false);
        var observations = new List<object>();
        foreach (var size in sizes) {
            GetWindow().Size = size;
            for (var frame = 0; frame < 5; frame++)
                await Frame();
            var viewport = GetViewport().GetVisibleRect();
            foreach (var control in new[] { panel, header, world })
                Require(!control.IsVisibleInTree() || viewport.Encloses(control.GetGlobalRect().Grow(-0.5f)),
                    $"{control.Name} {control.GetGlobalRect()} is clipped by {viewport}.");
            if (main.GetChildren().OfType<HudPresentation>().Single().HasNativeHud) {
                Require(world.GetGlobalRect() == viewport, "The wide native HUD changed the world viewport.");
                Require(!main.IsWorldPointer(header.GetGlobalRect().GetCenter())
                    && (!panel.IsVisibleInTree() || !main.IsWorldPointer(panel.GetGlobalRect().GetCenter())),
                    "An overlaid native panel allowed world input through it.");
            } else {
                Require((!panel.IsVisibleInTree() || !world.GetGlobalRect().Intersects(panel.GetGlobalRect()))
                    && !world.GetGlobalRect().Intersects(header.GetGlobalRect()), "HUD obscures the world input area.");
            }
            Require(world.Size.X >= 400 && world.Size.Y >= 200, "The usable world area became too small.");
            Require(main.ObservedPlayerScreenPosition is { } position && world.GetGlobalRect().HasPoint(position),
                "The camera did not retain the player in the exposed world area after resize.");
            for (var index = 0; index < sections.GetTabCount(); index++) {
                await SelectTab(sections, index);
                var page = (ScrollContainer)sections.GetChild(index);
                Require(!page.GetHScrollBar().Visible, $"{page.Name} requires horizontal scrolling.");
                var content = (Control)page.GetChild(0);
                Require(content.GetGlobalRect().End.X <= page.GetGlobalRect().End.X + 1,
                    $"{page.Name} content extends beyond its visible width.");
                if (capture && size.X == 960)
                    await Capture(System.IO.Path.Combine(directory, $"tab-{page.Name.ToString().ToLowerInvariant()}.png"));
            }
            // World tab is last, so route buttons must be visible without scrolling.
            foreach (var name in new[] { "Routes", "Travel", "CancelTravel" }) {
                var control = (Control)main.FindChild(name, true, false);
                Require(viewport.Encloses(control.GetGlobalRect()), $"{name} is outside the viewport.");
            }
            observations.Add(new { Width = viewport.Size.X, Height = viewport.Size.Y,
                WorldWidth = world.Size.X, WorldHeight = world.Size.Y });
            if (capture)
                await Capture(System.IO.Path.Combine(directory, $"layout-{size.X}x{size.Y}.png"));
        }
        GetWindow().Size = new Vector2I(1028, 720);
        await Frame();
        await Frame();
        WriteEvidence(directory, $"{System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE")!.ToLowerInvariant()}-layout.json",
            new { Passed = true, Sizes = observations });
    }

    private async Task VerifyRouteJourney(Main main, string directory, bool visible)
    {
        // Exercise global mouse -> reserved world-area coordinates after resizing.
        // The authored town leaves the adjacent right-hand cell empty, including after vendor approach.
        var beforeClick = main.ObservedSnapshot!.Players.Single().Clone();
        var clickSequence = main.ObservedCommandResult!.ClientSequence;
        await Click(main.ObservedPlayerScreenPosition!.Value + new Vector2(32, 0), walk: true);
        await Until(() => main.ObservedCommandResult is { } clickResult && IsAcceptedOrSuccessfulDuplicate(clickResult)
            && clickResult.ClientSequence > clickSequence
            && main.ObservedSnapshot!.Players.Single() is { CombatMode: PlayerCombatMode.Stand, CurrentAction: null } clicked
            && clicked.PositionX == beforeClick.PositionX + 1 && clicked.PositionY == beforeClick.PositionY,
            "World click did not reach the adjacent authoritative tile after resizing.");
        var initial = main.ObservedSnapshot!;
        var sourceLevel = initial.Players.Single().LevelId;
        var route = initial.LevelGeometry.Single(geometry => geometry.LevelId == sourceLevel)
            .WarpTriggers.First(trigger => trigger.Available).Clone();
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        await SelectTab(sections, sections.GetTabCount() - 1);
        await SelectRoute(main, (OptionButton)main.FindChild("Routes", true, false), 0);
        var travel = (Button)main.FindChild("Travel", true, false);
        var cancel = (Button)main.FindChild("CancelTravel", true, false);
        var sequence = main.ObservedCommandResult!.ClientSequence;
        await Click(travel.GetGlobalRect().GetCenter());
        await Until(() => main.ObservedCommandResult is { } result && IsAcceptedOrSuccessfulDuplicate(result)
            && result.ClientSequence > sequence, "Travel did not submit an accepted movement through the real button.");
        await Click(cancel.GetGlobalRect().GetCenter());
        await Until(() => main.ObservedPendingCommandCount == 0
            && main.ObservedSnapshot!.Players.Single() is { CurrentAction: null, CombatMode: PlayerCombatMode.Stand }
            && AcceptanceCommandBoundary.HasLatestAppliedReceipt(main.ObservedSnapshot.Tick,
                main.ObservedCommandResult, main.ObservedLastQueuedSequence),
            "The in-flight movement did not settle after cancel.");
        var cancelled = main.ObservedSnapshot!.Players.Single().Clone();
        var cancelledSequence = main.ObservedCommandResult!.ClientSequence;
        var tick = main.ObservedSnapshot!.Tick;
        await Until(() => main.ObservedSnapshot!.Tick >= tick + 8, "No snapshots arrived after cancellation.");
        Require(main.ObservedCommandResult!.ClientSequence == cancelledSequence
            && main.ObservedPendingCommandCount == 0
            && main.ObservedSnapshot!.Players.Single().PositionX == cancelled.PositionX
            && main.ObservedSnapshot.Players.Single().PositionY == cancelled.PositionY,
            "Cancelled travel continued submitting input or moving the player.");
        await Click(travel.GetGlobalRect().GetCenter());
        await Until(() => !cancel.Disabled, "Travel did not restart through the real button after cancellation.");
        await Until(() => {
            if (main.ObservedSnapshot?.Players.Single().LevelId == route.TargetLevelId)
                return main.ObservedPendingCommandCount == 0 && AcceptanceCommandBoundary.HasLatestAppliedReceipt(
                    main.ObservedSnapshot.Tick, main.ObservedCommandResult, main.ObservedLastQueuedSequence);
            Require(!cancel.Disabled, $"Travel stopped before the transition: {((Label)main.FindChild("TravelStatus", true, false)).Text}; result={main.ObservedCommandResult}");
            return false;
        },
            "Route travel did not reach the server-projected target level.");
        Require(IsAcceptedOrSuccessfulDuplicate(main.ObservedCommandResult), "Route ended without a successful step receipt.");
        Require(main.ObservedSnapshot!.LevelGeometry.Any(geometry => geometry.LevelId == route.TargetLevelId),
            "The target level geometry did not reach the presentation client.");
        await Frame();
        await Frame();
        Require(cancel.Disabled, "Level transition did not cancel the source route repeater.");
        if (visible)
            await Capture(System.IO.Path.Combine(directory, "journey-dungeon.png"));
        WriteEvidence(directory, "journey-route.json", new { Passed = true, route.WarpId,
            SourceLevel = sourceLevel, TargetLevel = route.TargetLevelId, CancelledSequence = cancelledSequence,
            FinalSequence = main.ObservedCommandResult!.ClientSequence });
    }

    private async Task SelectTab(TabContainer sections, int index)
    {
        Require(index >= 0 && index < sections.GetTabCount(), $"HUD tab {index} does not exist.");
        if (timingObservedMain is { } nativeMain && nativeMain.IsAncestorOf(sections))
            await DismissNativeDialogueForInputAsync(nativeMain);
        if (!sections.IsVisibleInTree() && sections.HasMeta("native_menu_button")
            && sections.GetMeta("native_menu_button").AsGodotObject() is Button menu) {
            await WaitForHudControlLayoutAsync(menu, () => GetViewport().GetVisibleRect(), () => { },
                "Open native HUD menu", requireEnabled: true);
            await Click(() => menu.GetGlobalRect().GetCenter());
        }
        var bar = sections.GetTabBar();
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        int Page() {
            if (timingObservedMain is { } main)
                AcceptanceCommandBoundary.RequireAlive(ObserveNativeCommandBoundary(main), $"Select HUD tab {index}");
            return sections.CurrentTab;
        }
        await AcceptanceControlLayout.SelectPageAsync(Page, index, async () => {
            await AcceptanceControlLayout.WaitAsync(() => {
                Page();
                var tab = bar.GetTabRect(index); tab.Position += bar.GetGlobalRect().Position;
                return new(bar.IsVisibleInTree(), ControlBounds(tab), ControlBounds(bar.GetGlobalRect()), ControlBounds(GetViewport().GetVisibleRect()));
            }, () => { }, Frame, () => deadline.Elapsed >= TimeSpan.FromSeconds(3), $"HUD tab {index}");
            await Click(() => bar.GetGlobalRect().Position + bar.GetTabRect(index).GetCenter());
        }, Frame, () => deadline.Elapsed >= TimeSpan.FromSeconds(3), $"Select HUD tab {index}");
    }

    private Task Click(Vector2 position, bool walk = false, MouseButton button = MouseButton.Left, Action? validate = null)
        => Click(() => position, walk, button, validate);

    /** Controls can move during hover as native HUD text and tab minimum sizes are applied. */
    private async Task Click(Func<Vector2> locate, bool walk = false, MouseButton button = MouseButton.Left, Action? validate = null)
    {
        var position = locate();
        Require(GetViewport().GetVisibleRect().HasPoint(position), $"Acceptance tried to click {position} outside viewport {GetViewport().GetVisibleRect()}.");
        validate?.Invoke();
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        await Frame();
        validate?.Invoke();
        position = locate();
        Require(GetViewport().GetVisibleRect().HasPoint(position), $"Acceptance control moved to {position} outside viewport {GetViewport().GetVisibleRect()}.");
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        Input.ParseInputEvent(new InputEventMouseButton {
            ButtonIndex = button, Position = position, GlobalPosition = position, Pressed = true, CtrlPressed = walk,
        });
        try { await Frame(); }
        finally {
            Input.ParseInputEvent(new InputEventMouseButton {
                ButtonIndex = button, Position = position, GlobalPosition = position, Pressed = false, CtrlPressed = walk,
            });
        }
        await Frame();
        validate?.Invoke();
    }
}
