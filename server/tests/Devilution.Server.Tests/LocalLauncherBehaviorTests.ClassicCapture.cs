using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void ClassicCaptureUsesAFreshWindowedRosterSessionUnderTheProfile()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Get-ClassicCaptureLaunchArguments", "Get-ClassicCaptureOutputDirectory"], """
            $root = Split-Path (Split-Path $launcherPath -Parent) -Parent
            $profile = Join-Path $root '.local\native-profile'
            $launch = Get-ClassicCaptureLaunchArguments $profile 'Debug'
            $second = Get-ClassicCaptureLaunchArguments $profile 'Debug'
            $sessions = (Join-Path $profile 'sessions') + [IO.Path]::DirectorySeparatorChar
            if ($launch.Headless -or $launch.Multiplayer -or -not $launch.Automated -or
                $launch.AcceptancePhase -ne 'ClassicCapture' -or $launch.PersistenceMode -ne 'cohort' -or
                $launch.CathedralNativeTownProfileDirectory -ne $profile -or
                -not ([IO.Path]::GetFullPath($launch.SessionDirectory)).StartsWith($sessions + 'classic-capture-debug-', [StringComparison]::OrdinalIgnoreCase) -or
                $launch.SessionDirectory -eq $second.SessionDirectory -or
                $launch.TickRateHz -ne 20 -or $launch.QuitAfterSeconds -le 0) {
                throw 'The Classic capture must use a fresh bounded windowed roster session under its profile.'
            }
            $output = Get-ClassicCaptureOutputDirectory $root ([datetime]::new(2026, 12, 17, 9, 5, 7))
            if ($output -ne (Join-Path ([IO.Path]::GetFullPath($root)) '.local\captures\classic-20261217-090507')) {
                throw "Unexpected capture directory $output"
            }
            'PASS'
            """, "tools/run-classic-capture.ps1");
        Assert.Contains("PASS", RunGuard(script), StringComparison.Ordinal);
    }

    [Fact]
    public void ClassicCaptureCopiesItsEvidenceDeletesTheSessionAndKeepsOnlyTheLatestCapture()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Copy-ClassicCaptureEvidence", "Remove-OlderClassicCaptures"], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-ClassicCapture-' + [guid]::NewGuid().ToString('N'))
            try {
                $session = Join-Path $work 'profile\sessions\classic-capture-debug-1'
                New-Item -ItemType Directory -Path (Join-Path $session 'menu-worlds') -Force | Out-Null
                Set-Content -LiteralPath (Join-Path $session 'classiccapture.json') -Value '{"Passed":true}'
                Set-Content -LiteralPath (Join-Path $session '01-main-menu.png') -Value 'png'
                Set-Content -LiteralPath (Join-Path $session '01-main-menu-ref.png') -Value 'png'
                Set-Content -LiteralPath (Join-Path $session 'menu-worlds\save.json') -Value 'save'
                $captures = Join-Path $work 'captures'
                $older = Join-Path $captures 'classic-20261216-120000'
                $other = Join-Path $captures 'presentation'
                New-Item -ItemType Directory -Path $older, $other -Force | Out-Null
                $latest = Join-Path $captures 'classic-20261217-120000'
                if (-not (Copy-ClassicCaptureEvidence $session $latest)) { throw 'The evidence was not copied.' }
                if (Test-Path -LiteralPath $session) { throw 'The temporary session survived.' }
                $files = @(Get-ChildItem -LiteralPath $latest -File | ForEach-Object Name)
                if ($files.Count -ne 3 -or @('01-main-menu.png', '01-main-menu-ref.png', 'manifest.json' | Where-Object { $files -notcontains $_ }).Count -ne 0) { throw "Unexpected evidence: $($files -join ',')" }
                Remove-OlderClassicCaptures $latest
                if ((Test-Path -LiteralPath $older) -or -not (Test-Path -LiteralPath $latest) -or -not (Test-Path -LiteralPath $other)) {
                    throw 'Retention must keep only the latest Classic capture and leave other evidence alone.'
                }
                # A failed run without a manifest still deletes its session and copies nothing.
                $failed = Join-Path $work 'profile\sessions\classic-capture-debug-2'
                New-Item -ItemType Directory -Path $failed -Force | Out-Null
                if (Copy-ClassicCaptureEvidence $failed (Join-Path $captures 'classic-20261218-120000')) { throw 'Copied missing evidence.' }
                if (Test-Path -LiteralPath $failed) { throw 'The failed session survived.' }
                if (Copy-ClassicCaptureEvidence $failed $latest) { throw 'Copied from a missing session.' }
            } finally {
                if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
            }
            'PASS'
            """, "tools/run-classic-capture.ps1");
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void ClassicCaptureSharesThePresentationGuardAndTheNativeTownProfile()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness([], """
            $guard = $launcherAst.FindAll({ param($node)
                $node -is [System.Management.Automation.Language.IfStatementAst] -and
                $node.Extent.Text.Contains("throw 'PresentationCapture requires") }, $true) | Select-Object -First 1
            if ($null -eq $guard) { throw 'Presentation capture launch guard is missing.' }
            $presentationCapture = $false; $classicCapture = $true; $Automated = $true; $Headless = $false; $Multiplayer = $false
            $PersistenceMode = 'cohort'; $CharacterClassId = -1; $TickRateHz = 20
            $CathedralNativeTownProfileDirectory = 'profile'; $TestParticipantPath = $null
            . ([scriptblock]::Create($guard.Extent.Text))
            foreach ($invalid in @('headless', 'manual', 'multiplayer', 'accelerated')) {
                $Headless = $invalid -eq 'headless'; $Automated = $invalid -ne 'manual'; $Multiplayer = $invalid -eq 'multiplayer'
                $TickRateHz = if ($invalid -eq 'accelerated') { 200 } else { 20 }
                try { . ([scriptblock]::Create($guard.Extent.Text)); throw "Accepted $invalid." }
                catch { if ($_.Exception.Message -eq "Accepted $invalid.") { throw } }
            }
            $profileGuard = $launcherAst.FindAll({ param($node)
                $node -is [System.Management.Automation.Language.IfStatementAst] -and
                $node.Extent.Text.Contains("throw 'Class-bound native profiles require") }, $true) | Select-Object -First 1
            $cathedralNativeTown = $true; $cathedralClassNative = $false
            $nativeClassPhase = $false; $nativeMultiplayerPhase = $false; $questJourney = $false; $SessionMenuAcceptance = $false
            $AcceptancePhase = 'ClassicCapture'
            . ([scriptblock]::Create($profileGuard.Extent.Text))
            if (-not $launcherText.Contains("if (`$classicCapture) { 'Classic' } else { 'Debug' }")) {
                throw 'Only the Classic capture may ask the acceptance client for Classic.'
            }
            # The evidence check refuses a manifest whose run failed, even when screens were saved.
            $evidenceCheck = $launcherAst.FindAll({ param($node)
                $node -is [System.Management.Automation.Language.IfStatementAst] -and
                $node.Extent.Text.StartsWith('if (-not $evidence.Passed') -and
                $node.Extent.Text.Contains("throw 'Classic capture did not record") }, $true) | Select-Object -First 1
            if ($null -eq $evidenceCheck) { throw 'The Classic evidence check is missing.' }
            $evidence = [pscustomobject]@{ Passed = $true; Visible = $true; Interface = 'Classic'; Shots = @('main-menu') }
            . ([scriptblock]::Create($evidenceCheck.Extent.Text))
            $evidence.Passed = $false
            try { . ([scriptblock]::Create($evidenceCheck.Extent.Text)); throw 'Accepted a failed run.' }
            catch { if ($_.Exception.Message -eq 'Accepted a failed run.') { throw } }
            'PASS'
            """);
        Assert.Contains("PASS", RunGuard(script), StringComparison.Ordinal);
    }
}
