using Godot;

namespace Devilution.Client;

/**
 * The full-screen layer of the speedbook (SpellSelectFlag). It redraws every frame while open, as DrawSpellList
 * follows the mouse, and holds the pointer so clicks reach SetSpell instead of the world or the panels.
 */
internal sealed partial class NativeSpeedbookCanvas : Control
{
    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }
}
