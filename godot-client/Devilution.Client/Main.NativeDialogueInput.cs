using Godot;

namespace Devilution.Client;

public partial class Main
{
    /** Native diablo.cpp closes quest text before handling Escape or a world click. */
    private bool TryDismissQuestText(InputEvent input)
        => (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
                or InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right, Pressed: true })
            && hud?.TryDismissNativeDialogue() == true;
}
