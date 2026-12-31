[CmdletBinding()]
param(
    # A script of this repository, its arguments and the file that receives all of its output.
    [Parameter(Mandatory)] [string]$Script,
    [string]$Arguments = '',
    [Parameter(Mandatory)] [string]$Log
)

# Runs an automated windowed script on its own hidden Windows desktop. Its windows cannot appear on the user's desktop,
# take focus or reach the mouse; Godot moves an off-screen window back onto the screen, so a position is not enough.
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
public static class HiddenDesktop {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct StartupInfo {
        public int cb; public string reserved, desktop, title;
        public int x, y, xSize, ySize, xChars, yChars, fill, flags; public short show, reserved2; public IntPtr reserved3, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr process, thread; public int processId, threadId; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit,
        uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    public static int Run(string name, string command, string directory) {
        const uint GenericAll = 0x10000000, NoWindow = 0x08000000;
        IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        try {
            var startup = new StartupInfo { cb = Marshal.SizeOf(typeof(StartupInfo)), desktop = "winsta0\\" + name };
            ProcessInfo process;
            if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, NoWindow, IntPtr.Zero, directory, ref startup, out process))
                throw new Win32Exception();
            try {
                uint code;
                WaitForSingleObject(process.process, 0xFFFFFFFF);
                GetExitCodeProcess(process.process, out code);
                return unchecked((int)code);
            } finally { CloseHandle(process.thread); CloseHandle(process.process); }
        } finally { CloseDesktop(desktop); }
    }
}
'@
$path = (Resolve-Path -LiteralPath $Script).ProviderPath
$logPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Log)
$body = "& '{0}' {1} *> '{2}'; exit `$LASTEXITCODE" -f $path.Replace("'", "''"), $Arguments, $logPath.Replace("'", "''")
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($body))
$shell = Join-Path $PSHOME ([IO.Path]::GetFileName((Get-Process -Id $PID).Path))
exit [HiddenDesktop]::Run('godevilution-' + [guid]::NewGuid().ToString('N'),
    "`"$shell`" -NoProfile -ExecutionPolicy Bypass -EncodedCommand $encoded", (Split-Path -Parent $PSScriptRoot))
