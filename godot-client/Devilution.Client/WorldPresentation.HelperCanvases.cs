namespace Devilution.Client;

public partial class WorldPresentation
{
    private bool showHelperOverlays;
    public bool ShowHelperOverlays {
        get => showHelperOverlays;
        set {
            if (showHelperOverlays == value) return;
            showHelperOverlays = value;
            // The preview retains its own commands; actor helpers live on each retained actor slot.
            QueueRedraw();
            retainedPreview?.QueueRedraw();
            foreach (var cell in retainedVisibleCells)
                foreach (var slot in cell.ActorSlots) slot.Canvas.QueueRedraw();
        }
    }
}
