using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task VerifyNativeDepthHudAsync(Main main, string directory, string phase)
    {
        if (System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI") != "1") return;
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        Require(hud.HasNativeHud, "The depth journey requires the imported native HUD.");
        var character = (Button)hud.FindChild("NativeCharacterButton", true, false);
        var sheet = (Control)hud.FindChild("NativeCharacterSheet", true, false);
        var map = (Button)hud.FindChild("NativeAutomapButton", true, false);
        Require(!sheet.IsVisibleInTree() && !hud.NativeAutomapVisible, "Native character and automap must start closed.");

        await Click(() => character.GetGlobalRect().GetCenter());
        var characterOpened = sheet.IsVisibleInTree();
        await Click(() => character.GetGlobalRect().GetCenter());
        var characterClosed = !sheet.IsVisibleInTree();

        var draws = hud.NativeAutomapDrawCount;
        await Click(() => map.GetGlobalRect().GetCenter());
        await Until(() => hud.NativeAutomapVisible && hud.NativeAutomapDrawCount > draws,
            "The native automap control did not render the admitted level.");
        var mapOpened = hud.NativeAutomapVisible;
        var tileDraws = hud.NativeAutomapDrawCount - draws;
        await Click(() => map.GetGlobalRect().GetCenter());
        WriteEvidence(directory, phase.ToLowerInvariant() + "-native-hud.json",
            NativeHudJourneyEvidence.Capture(hud.HasNativeHud, characterOpened, characterClosed, mapOpened,
                !hud.NativeAutomapVisible, tileDraws));
    }
}
