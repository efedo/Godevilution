using System.Diagnostics;
using System.Text;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class HellProfileLauncherTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();
    [Fact(SkipUnless = nameof(IsWindows), Skip = "Requires Windows PowerShell.")]
    [Trait("Category", "Slow")]
    public async Task LauncherAdmitsOptionalHellDirectoryAndPassesItAsAContentOverlay()
    {
        var repository = HellMetadataTestFixture.RepositoryRoot();
        var root = Directory.CreateTempSubdirectory("hell-launcher-").FullName;
        var script = "$repository = '" + repository.Replace("'", "''", StringComparison.Ordinal) + "'\r\n"
            + "$root = '" + root.Replace("'", "''", StringComparison.Ordinal) + "'\r\n" + """
            $ErrorActionPreference = 'Stop'
            . (Join-Path $repository 'tools/NativeTownProfile.ps1')
            # Isolate directory/overlay admission; pack and class validators have independent tests.
            function Assert-NoCathedralReparsePoint($path) {}
            function Get-CathedralNativeTownClassProfile($metadata, $allClass) { [pscustomobject]@{ Id=0; Symbol='warrior' } }
            function Assert-CathedralNativeTownCharacterStart($path, $profile, $allClass) {}
            function Assert-CathedralNativeTownPack($pack) {}
            function Assert-CathedralNativeTownSettings($path, $seed) {}
            function Get-FileSha256($path) { 'A'*64 }
            function Get-CathedralContentTreeHash($path) { 'A'*64 }
            $profileRoot = Join-Path $root 'profile'
            foreach ($name in @('content','native_cathedral_population','native_cathedral_runtime','native_town_geometry')) {
                [IO.Directory]::CreateDirectory((Join-Path $profileRoot $name)) | Out-Null
            }
            [IO.File]::WriteAllText((Join-Path $profileRoot 'cathedral-native-class-progression-playtest.json'), '{}')
            $classes = @($script:NativeTownClassFacts.Keys | ForEach-Object {
                $f = $script:NativeTownClassFacts[$_]
                [ordered]@{ classId=$f.Id; classSymbol=$_; heroBaseLifeMaximum=$f.Life; heroBaseManaMaximum=$f.Mana; heroLightRadius=$f.Light; heroIdleFrames=$f.Idle }
            })
            $metadata = [ordered]@{ formatVersion=6; adapterId='devilution.diablo.cathedral-native-all-class-town.v1'; classProfile=[pscustomobject]@{};
                townDirectory='native_town_geometry'; townPackId='godevilution.cathedral-native-town-geometry'; townPackVersion='1.0.0';
                townPackTreeHash=('A'*64); townCatalogFingerprint=('A'*64); townInitialSeed=0; contentManifestHash=('A'*64); classes=$classes }
            [IO.File]::WriteAllText((Join-Path $profileRoot 'cathedral-native-all-class-town-playtest.json'), ($metadata | ConvertTo-Json -Depth 12))
            $session = Join-Path $profileRoot 'sessions/run'
            $old = Get-CathedralNativeTownProfile $profileRoot $session
            if ($old.HellRoot) { throw 'An old profile acquired a Hell overlay.' }
            $hell = Join-Path $profileRoot 'native_hell_population'
            [IO.File]::WriteAllText($hell, 'not a directory')
            $rejected=$false
            try { Get-CathedralNativeTownProfile $profileRoot $session | Out-Null } catch { $rejected=$_.Exception.Message -eq 'The Hell metadata sidecar must be a directory.' }
            if (-not $rejected) { throw 'A malformed present Hell sidecar was ignored.' }
            [IO.File]::Delete($hell)
            [IO.Directory]::CreateDirectory($hell) | Out-Null
            $new = Get-CathedralNativeTownProfile $profileRoot $session
            if ($new.HellRoot -cne $hell) { throw 'The Hell pack was not passed to the launcher.' }
            $tokens=$null; $errors=$null
            $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $repository 'godot-client/run-local-client.ps1'),[ref]$tokens,[ref]$errors)
            if ($errors) { throw 'The launcher does not parse.' }
            $overlay=$ast.FindAll({ param($n) $n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Extent.Text.Contains('$cathedralNativeTownProfile.HellRoot') },$true)
            if (-not ($overlay | Where-Object { $_.Extent.Text.Contains('--content-overlay') })) { throw 'The server would not receive the Hell sidecar.' }
            "Hell directory and optional server overlay admitted."
            """;
        var path = Path.Combine(root, "check.ps1"); File.WriteAllText(path, script, new UTF8Encoding(false));
        using var child = new Process { StartInfo = new("powershell.exe") { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true } };
        child.StartInfo.ArgumentList.Add("-NoProfile"); child.StartInfo.ArgumentList.Add("-NonInteractive");
        child.StartInfo.ArgumentList.Add("-ExecutionPolicy"); child.StartInfo.ArgumentList.Add("Bypass");
        child.StartInfo.ArgumentList.Add("-File"); child.StartInfo.ArgumentList.Add(path);
        var started = false;
        try {
            started = child.Start(); Assert.True(started);
            var stdout = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var stderr = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(45));
            await child.WaitForExitAsync(timeout.Token);
            Assert.True(child.ExitCode == 0, await stdout + "\n" + await stderr);
        } finally {
            if (started && !child.HasExited) { child.Kill(); child.WaitForExit(5000); }
            Directory.Delete(root, true);
        }
    }
}
