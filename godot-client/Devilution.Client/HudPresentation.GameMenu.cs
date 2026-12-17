using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/** The Classic in-game menu surface (gmenu_draw) over the game view, above the main panel. */
public partial class HudPresentation
{
    private NativeGameMenuCanvas? classicGameMenu;
    private NativeUiRect classicMainRect;

    internal bool NativeGameMenuActive => classicGameMenu?.Menu?.IsActive == true;

    /** Readies the menu surface with the level palette; null without the Classic panel or the gmenu art. */
    internal NativeGameMenu? PrepareNativeGameMenu(Action<NativeInterfaceCue> cue)
    {
        if (!ClassicInterface || nativePanel is null || nativeUi is null) return null;
        if (classicGameMenu is null) {
            classicGameMenu = new NativeGameMenuCanvas { Name = "NativeGameMenu", ZIndex = 2, Visible = false };
            classicGameMenu.UseAssets(nativeUi);
            nativePanel.AddChild(classicGameMenu);
            LayoutClassicGameMenu();
        }
        classicGameMenu.InterfaceCue = cue;
        try {
            if (!NativeGameMenuActive) classicGameMenu.Prepare(nativePalette, classicScreenWidth, classicMainRect.Y);
        } catch (InvalidOperationException error) {
            GD.PushError(error.Message);
            return null;
        }
        classicGameMenu.Show();
        return classicGameMenu.Menu;
    }

    /** gmenu_presskeys and gmenu_left_mouse run before the game's own keys and clicks. */
    internal bool HandleNativeGameMenuInput(InputEvent input)
        => NativeGameMenuActive && classicGameMenu!.HandleInput(input);

    private void LayoutClassicGameMenu()
    {
        if (classicGameMenu is null) return;
        classicGameMenu.Position = new Vector2(-classicMainRect.X, -classicMainRect.Y);
        if (classicGameMenu.Menu is { } menu) {
            menu.ScreenWidth = classicScreenWidth;
            menu.MainPanelY = classicMainRect.Y;
        }
        classicGameMenu.Size = new Vector2(classicScreenWidth, NativeMenuCanvasLayout.Height);
    }
}
