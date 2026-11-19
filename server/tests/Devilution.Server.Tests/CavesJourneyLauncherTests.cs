using System.Diagnostics;
using System.Text;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class CavesJourneyLauncherTests
{
    [Fact]
    public async Task DeepJourneyRequiresAnExplicitOptionAndEnforcesHellArtWithoutLaunchingGodot()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("caves-journey-launcher-").FullName;
        try {
            var script = "param([string]$repositoryRoot)\n" + """
                $ErrorActionPreference='Stop'
                $tokens=$null; $errors=$null
                $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $repositoryRoot 'tools/test-godot-native-depth-progression.ps1'),[ref]$tokens,[ref]$errors)
                if ($errors) { throw 'The journey launcher does not parse.' }
                $function=@($ast.FindAll({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Assert-NativeDepthJourneyDestination'},$true))
                if ($function.Count -ne 1) { throw 'The destination guard is missing.' }
                Invoke-Expression $function[0].Extent.Text
                $derive=@($ast.FindAll({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Resolve-NativeDepthJourneySection'},$true))
                if ($derive.Count -ne 1) { throw 'The shared section derivation is missing.' }
                Invoke-Expression $derive[0].Extent.Text
                foreach ($section in @('Cathedral','Catacombs','Caves','Hell')) {
                    $start=@{Cathedral=1;Catacombs=5;Caves=9;Hell=13}[$section]
                    $plan=Resolve-NativeDepthJourneySection $section 4 $false 1 $false $false $false $false $false
                    if ($plan.StartDepth -ne $start -or $plan.TargetDepth -ne ($start+3) -or $plan.FirstFightDepth -ne $start) { throw 'Wrong section defaults.' }
                }
                $legacy=Resolve-NativeDepthJourneySection '' 12 $true 1 $true $false $false $false $false
                if ($legacy.Name -ne 'Caves' -or $legacy.StartDepth -ne 9 -or $legacy.FirstFightDepth -ne 9) { throw 'Legacy depth options did not scope to Caves.' }
                $refused=$false
                try { Resolve-NativeDepthJourneySection 'Hell' 16 $true 13 $true $false $false $true $false } catch { $refused=$true }
                if (-not $refused) { throw 'Required shrine was admitted in the wrong section.' }
                $heroGuard=@($ast.FindAll({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Assert-NativeDepthHeroWarpFlags'},$true))
                if ($heroGuard.Count -ne 1) { throw 'The saved-hero warp guard is missing.' }
                Invoke-Expression $heroGuard[0].Extent.Text
                Set-StrictMode -Version Latest
                Assert-NativeDepthHeroWarpFlags ([pscustomobject]@{classSymbol='warrior'}) 0
                Assert-NativeDepthHeroWarpFlags ([pscustomobject]@{townWarpUnlocks=3}) 2
                Assert-NativeDepthHeroWarpFlags ([pscustomobject]@{townWarpUnlocks=7}) 4
                foreach ($case in @(@([pscustomobject]@{},1), @([pscustomobject]@{townWarpUnlocks=8},0))) {
                    $refused=$false
                    try { Assert-NativeDepthHeroWarpFlags $case[0] $case[1] } catch { $refused=$true }
                    if (-not $refused) { throw 'An unavailable/corrupt hero warp was admitted.' }
                }
                Set-StrictMode -Off
                Assert-NativeDepthJourneyDestination $true $false 8 1
                Assert-NativeDepthJourneyDestination $true $true 12 1
                Assert-NativeDepthJourneyDestination $true $true 16 1
                foreach ($case in @(@($true,$false,12,1), @($false,$true,12,1), @($true,$true,17,1), @($true,$true,12,13))) {
                    $refused=$false
                    try { Assert-NativeDepthJourneyDestination $case[0] $case[1] $case[2] $case[3] } catch { $refused=$true }
                    if (-not $refused) { throw 'An invalid Caves journey was admitted.' }
                }
                $target=@($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'TargetDepth' })[0]
                $range=@($target.Attributes | Where-Object { $_.TypeName.Name -eq 'ValidateRange' })[0]
                if ($range.PositionalArguments[1].Value -ne 16) { throw 'TargetDepth binding must permit L16.' }
                . (Join-Path $repositoryRoot 'tools/NativeMonsterPack.ps1')
                $journey=[pscustomobject]@{ NativeMonsterArt=@(13..16 | ForEach-Object {
                    [pscustomobject]@{ LevelId=$_; Entities=1; Fallbacks=0; NativeDraws=1; NativeTypes=@(105); ExemptedTypes=@(); Kills=1; NativeCorpseDraws=1 }
                }) }
                Assert-NativeDepthMonsterEvidence $journey 13 16
                $journey.NativeMonsterArt[3].Fallbacks=1
                $refused=$false
                try { Assert-NativeDepthMonsterEvidence $journey 13 16 } catch { $refused=$true }
                if (-not $refused) { throw 'Hell placeholder evidence must be refused.' }
                "Deep destination and art guards passed."
                """;
            var path = Path.Combine(root, "guard.ps1");
            File.WriteAllText(path, script, new UTF8Encoding(false));
            using var child = new Process { StartInfo = new("powershell.exe") { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true } };
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path, CavesMetadataTestFixture.RepositoryRoot() }) child.StartInfo.ArgumentList.Add(arg);
            child.Start();
            var stdout = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var stderr = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            try { await child.WaitForExitAsync(timeout.Token); }
            finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); } }
            Assert.True(child.ExitCode == 0, await stdout + "\n" + await stderr);
        } finally { Directory.Delete(root, true); }
    }
}
