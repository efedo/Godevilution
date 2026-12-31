using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** DrawPartyMemberInfoPanel (partypanel.cpp) on the Classic overlay; see NativePartyPanel. */
public partial class HudPresentation
{
    private bool partyInfoOption;
    private bool partySideOpen = true;
    private bool partyPanelShown;
    private IReadOnlyList<NativePartyPortrait> partyPortraits = [];

    partial void ApplyPartyInfoOption(ClientOptions options)
    {
        if (partyInfoOption == options.PartyInfo) return;
        partyInfoOption = options.PartyInfo;
        classicOverlay?.QueueRedraw();
    }

    /** PartyPanelSideToggleKeyPressed: Y flips the side panel; it only shows while Show Party Information is on. */
    internal void TogglePartyPanel()
    {
        if (!ClassicInterface) return;
        partySideOpen = !partySideOpen;
        classicOverlay?.QueueRedraw();
    }

    private bool PartyPanelVisible()
        => ClassicInterface && currentPlayer is { } player && NativePartyPanel.Visible(partyInfoOption, partySideOpen,
            MultiplayerSession, !player.HostileMode, nativeCharacterSheet?.IsVisibleInTree() == true, NativeTownStoreVisible,
            ClassicStashVisible);

    private (int X, int Y)? PartyPanelMouse() => PartyPanelVisible() ? ClassicLocalMouse(classicOverlay) : null;

    /** DrawInfoBox's text for the portrait under the cursor. */
    private NativeInfoBoxText? PartyPortraitInfo()
        => PartyPanelMouse() is { } mouse && NativePartyPanel.Hovered(partyPortraits, mouse.X, mouse.Y) is { } member
            ? NativeInfoBoxText.Of(member.Name, NativeUiFlags.ColorWhitegold, "Right click to inspect") : null;

    /** RightMouseDown's DidRightClickPartyPortrait and HandleRightClickPortait: inspects without a message. */
    internal bool TryInspectPartyPortrait()
    {
        if (PartyPanelMouse() is not { } mouse || NativePartyPanel.Clicked(partyPortraits, mouse.X, mouse.Y) is not { } member) return false;
        if (TryInspect(member.EntityId)) inspectingFromPartyPanel = true;
        return true;
    }

    /** Redraws every frame while shown, so life, mana and the portrait follow the snapshot. */
    private void UpdatePartyPanel()
    {
        var shown = PartyPanelVisible() && nativeWorldSnapshot?.Players.Count > 1;
        if (shown || partyPanelShown) classicOverlay?.QueueRedraw();
        partyPanelShown = shown;
    }

    private void DrawClassicPartyPanel(CanvasItem canvas, int height)
    {
        partyPortraits = [];
        if (!PartyPanelVisible() || classicPainter is not { } painter || nativeUi is null
            || nativeWorldSnapshot is not { Players.Count: > 1 } snapshot) return;
        var players = new List<PlayerSnapshot>();
        var members = new List<NativePartyMember>();
        foreach (var other in snapshot.Players.Skip(1)) {
            if (other.HostileMode) continue;
            players.Add(other);
            members.Add(new(other.EntityId, other.CharacterName, other.CharacterClassId, other.LevelId == 0, other.Life,
                other.LifeMaximum, other.HasNativeMana ? other.NativeMana : other.Mana,
                other.HasNativeManaMaximum ? other.NativeManaMaximum : other.ManaMaximum, other.ManaShieldActive,
                NativePlayerPresentation.IsUnarmed(other)));
        }
        if (members.Count == 0) return;
        var metrics = painter.Metrics(12);
        var layout = NativePartyPanel.Layout(NativePlayerIds.Assign(snapshot.Players.Select(player => player.EntityId)), members,
            height, NativeAutomapVisible,
            name => NativeUiTextLayout.LineWidth(name, metrics));
        partyPortraits = layout;
        foreach (var portrait in layout)
            DrawPartyMember(canvas, painter, portrait, players[members.IndexOf(portrait.Member)], height);
    }

    private void DrawPartyMember(CanvasItem canvas, NativeMenuPainter painter, NativePartyPortrait portrait, PlayerSnapshot player,
        int height)
    {
        const int size = NativePartyPanel.PortraitSize;
        var member = portrait.Member;
        var x = portrait.X;
        var y = portrait.Y;
        // PartyMemberFrame: the bar backgrounds and the framed portrait background.
        painter.Fill(canvas, new NativeUiRect(x, y, size, NativePartyPanel.HealthBarHeight), NativePartyPanel.BarBackgroundColor);
        var frameY = y + NativePartyPanel.HealthBarHeight;
        painter.Fill(canvas, new NativeUiRect(x, frameY, size, size), NativePartyPanel.FrameBackgroundColor);
        for (var cx = 0; cx < NativePartyPanel.FrameSections; cx++)
            for (var cy = 0; cy < NativePartyPanel.FrameSections; cy++)
                if (NativePartyPanel.FrameSprite(cx, cy) is var sprite and >= 0)
                    painter.DrawSprite(canvas, NativePartyPanel.FrameSheet, sprite, x + cx * NativePartyPanel.FrameSpriteSize,
                        frameY + cy * NativePartyPanel.FrameSpriteSize);
        var manaY = frameY + size;
        painter.Fill(canvas, new NativeUiRect(x, manaY, size, NativePartyPanel.ManaBarHeight), NativePartyPanel.BarBackgroundColor);

        var life = NativePartyPanel.Ticks(member.Life, member.LifeMaximum);
        if (life > 0)
            painter.Fill(canvas, new NativeUiRect(x, y, life, NativePartyPanel.HealthBarHeight),
                member.ManaShield ? NativePartyPanel.ManaShieldColor : NativePartyPanel.LifeColor);

        // The portrait and tag are cut to the frame's inside.
        var inner = new Rect2(x + NativePartyPanel.FrameBorderSize, frameY + NativePartyPanel.FrameBorderSize,
            size - NativePartyPanel.FrameBorderSize * 2, size - NativePartyPanel.FrameBorderSize * 2);
        if (nativeMapWorld?.TryNativePlayerPortrait(player, out var texture, out var region) == true) {
            var (px, py) = NativePartyPanel.PortraitPosition(member, (int)region.Size.X);
            DrawClipped(canvas, texture, region, new Vector2(inner.Position.X + px, inner.Position.Y + py), inner);
        }
        var tag = portrait.DisplayId + 1;
        if (tag < painter.FrameCount(NativePartyPanel.TagSheet)) {
            var (tagWidth, _) = painter.FrameSize(NativePartyPanel.TagSheet, tag);
            var (tx, ty) = NativePartyPanel.TagPosition(tagWidth);
            painter.DrawSprite(canvas, NativePartyPanel.TagSheet, tag, (int)inner.Position.X + tx, (int)inner.Position.Y + ty,
                clipRight: (int)inner.End.X, clipBottom: (int)inner.End.Y);
        }
        if (member.Life <= 0) {
            var red = nativeUi!.PaletteColor(painter.Palette, NativePartyPanel.DeadTintColor);
            canvas.DrawRect(inner, red with { A = 0.5f });
        }

        var mana = NativePartyPanel.Ticks(member.Mana, member.ManaMaximum);
        if (mana > 0)
            painter.Fill(canvas, new NativeUiRect(x, manaY, mana, NativePartyPanel.ManaBarHeight), NativePartyPanel.ManaColor);
        painter.DrawText(canvas, member.Name, new NativeUiRect(x, manaY + NativePartyPanel.ManaBarHeight, classicScreenWidth - x, 0),
            NativeUiFlags.ColorGold | NativeUiFlags.Outlined | NativeUiFlags.FontSize12, classicScreenWidth, height);
    }

    /** RenderClxSprite into a subregion: the part of the source that falls inside the clip rectangle. */
    private static void DrawClipped(CanvasItem canvas, Texture2D texture, Rect2 source, Vector2 position, Rect2 clip)
    {
        var target = new Rect2(position, source.Size).Intersection(clip);
        if (target.Size.X <= 0 || target.Size.Y <= 0) return;
        var from = new Rect2(source.Position + (target.Position - position), target.Size);
        canvas.DrawTextureRectRegion(texture, target, from);
    }
}
