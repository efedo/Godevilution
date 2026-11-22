namespace Devilution.Server.Tests;

internal static class LauncherFragmentSource
{
    // Let fragment tests extract shared functions and call the same helpers as the launcher.
    public const string LoadWithHelpers = """
        $launcherText = [IO.File]::ReadAllText($launcherPath)
        if ([IO.Path]::GetFileName($launcherPath) -eq 'run-local-client.ps1') {
            $clientDirectory = Split-Path $launcherPath -Parent
            $helpers = @(
                (Join-Path $clientDirectory 'LocalClient.ProfileHelpers.ps1'),
                (Join-Path $clientDirectory 'LocalClient.Server.ps1'),
                (Join-Path $clientDirectory 'LocalClient.ImportCache.ps1'),
                (Join-Path (Split-Path $clientDirectory -Parent) 'tools/TempHygiene.ps1')
            )
            foreach ($helper in $helpers) {
                $launcherText += [Environment]::NewLine + [IO.File]::ReadAllText($helper)
                . $helper
            }
        }
        """;
}
