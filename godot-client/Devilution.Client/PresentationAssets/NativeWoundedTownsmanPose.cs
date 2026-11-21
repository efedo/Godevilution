namespace Devilution.Client.PresentationAssets;

/** Native TownDead holds the current frame during quest text, then shows the first CEL frame. */
public struct NativeWoundedTownsmanPose
{
    private double? heldTick;
    private bool slain;

    public double Advance(double tick, bool spoke, bool questTextOpen)
    {
        if (!spoke) {
            this = default;
            return tick;
        }
        if (!slain && questTextOpen)
            return heldTick ??= tick;
        slain = true;
        return 0;
    }
}
