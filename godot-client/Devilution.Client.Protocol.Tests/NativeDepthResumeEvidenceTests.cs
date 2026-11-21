using Devilution.Client.Acceptance;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeDepthResumeEvidenceTests
{
    [Fact]
    public void ResumeRequiresOnlyTheEvidenceRequestedByTheJourney()
    {
        (string Name, bool RequireShrine, bool HasShrine, bool RequireDoor, uint Door, uint Source,
            ulong Tick, bool RequireTheme, bool HasTheme, string? Missing)[] cases = [
            ("missing shrine record", true, false, false, 0, 0, 0, false, false, "required shrine"),
            ("missing door record", false, false, true, 0, 0, 0, false, false, "required trapped door"),
            ("door identity without a source", false, false, true, 4, 0, 0, false, false, "required trapped door"),
            ("linked door without a firing tick", false, false, true, 4, 5, 0, false, false, "required trapped door"),
            ("missing theme record", false, false, false, 0, 0, 0, true, false, "required theme object"),
            ("complete theme evidence", false, false, false, 0, 0, 0, true, true, null),
            ("older checkpoint with optional evidence", false, false, false, 0, 0, 0, false, false, null),
            ("complete shrine and door evidence", true, true, true, 4, 5, 6, false, false, null),
        ];

        Assert.All(cases, row => {
            void Verify()
            {
                NativeDepthResumeEvidence.Verify(row.RequireShrine, row.HasShrine, row.RequireDoor,
                    row.Door, row.Source, row.Tick);
                NativeDepthResumeEvidence.VerifyThemeObject(row.RequireTheme, row.HasTheme);
            }

            if (row.Missing is null)
                Verify();
            else
                Assert.Contains(row.Missing, Assert.Throws<InvalidOperationException>(Verify).Message,
                    StringComparison.OrdinalIgnoreCase);
        });
    }
}
