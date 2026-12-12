# A person's path through "Open with" on Windows. Run from the repository root in Windows PowerShell:
#   tools\documents-proof-windows.ps1 -Step user    oneapp install --unpackaged of samples\Notes, then a .note file is opened through the shell twice
#   tools\documents-proof-windows.ps1 -Step msix    the same app as a signed MSIX (-Pfx a trusted certificate), its file type read back from the installed package,
#                                                   files opened through the package's program id, the way Open with does
# It removes what it created: the install, the registry keys, the package and its work folder. Needs the .NET SDK.
param(
    [Parameter(Mandatory)][ValidateSet('user', 'msix')][string]$Step,
    [string]$Work = (Join-Path $env:USERPROFILE 'documents-proof'),
    [string]$Pfx,
    [string]$PfxPassword = 'test'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$appId = 'dev.oneapp.notes'
$cli = Join-Path $Work 'cli\oneapp.dll'
$project = Join-Path $root 'samples\Notes'
$log = Join-Path $Work 'app.log'
$proofFile = Join-Path $env:USERPROFILE '.notes-proof'
New-Item -ItemType Directory -Force -Path $Work, (Join-Path $Work 'files') | Out-Null
$feed = Join-Path $root '.nodefeed'
if (Test-Path $feed) { $env:RestoreAdditionalProjectSources = $feed }
function Oa { & dotnet $cli @args }
function Log($m) { Write-Output "== $m" }
function Wait-Log($text, $seconds = 40) {
    for ($i = 0; $i -lt $seconds * 2; $i++) { if ((Test-Path $log) -and (Select-String -Path $log -Pattern $text -Quiet)) { return $true }; Start-Sleep -Milliseconds 500 }
    $false
}
function Stop-Logged {
    if (Test-Path $log) { (Get-Content $log) | ForEach-Object { ($_ -split ' ')[0] } | Sort-Object -Unique | ForEach-Object { Stop-Process -Id $_ -ErrorAction SilentlyContinue } }
}

Log 'build the tool'
dotnet build (Join-Path $root 'src\OneApp.Cli') -c Release -o (Join-Path $Work 'cli') --nologo -v quiet -clp:NoSummary
if ($LASTEXITCODE) { throw 'build failed' }
Set-Content -Path (Join-Path $Work 'files\one.note') -Value 'first note'
Set-Content -Path (Join-Path $Work 'files\two.note') -Value 'second note'
Set-Content -Path $proofFile -Value @("ONEAPP_SAMPLE_LOG=$log")
Remove-Item $log -ErrorAction SilentlyContinue
$one = Join-Path $Work 'files\one.note'
$two = Join-Path $Work 'files\two.note'

"before: .note key present $(Test-Path 'HKCU:\Software\Classes\.note'), program id key present $(Test-Path "HKCU:\Software\Classes\$appId.document")"
try {
    if ($Step -eq 'user') {
        Log 'install per user'
        Oa install $project --unpackaged --no-aot
        "program id key: $(Test-Path "HKCU:\Software\Classes\$appId.document")"
        "extension default: $((Get-ItemProperty 'HKCU:\Software\Classes\.note').'(default)') content type: $((Get-ItemProperty 'HKCU:\Software\Classes\.note').'Content Type')"
        "open command: $((Get-ItemProperty "HKCU:\Software\Classes\$appId.document\shell\open\command").'(default)')"
        Log 'open a note through the shell (cold start)'
        Start-Process $one
        if (-not (Wait-Log 'document one.note')) { throw 'the first note did not arrive' }
        Log 'open another while the app runs'
        Start-Process $two
        if (-not (Wait-Log 'document two.note')) { throw 'the second note did not arrive' }
        Get-Content $log
        "processes that logged: $(@((Get-Content $log) | ForEach-Object { ($_ -split ' ')[0] } | Sort-Object -Unique).Count)"
    }
    else {
        if (-not $Pfx) { throw 'the msix step needs -Pfx of a certificate the machine trusts' }
        $env:ONEAPP_WINDOWS_CERT_PASSWORD = $PfxPassword
        Log 'package and install the MSIX'
        $out = Join-Path $Work 'msix'; New-Item -ItemType Directory -Force $out | Out-Null
        Oa package $project --format msix --cert $Pfx --output $out
        $file = (Get-ChildItem $out -Filter *.msix | Select-Object -First 1).FullName
        Add-AppxPackage -Path $file
        $pkg = Get-AppxPackage -Name $appId
        "installed: $($pkg.PackageFullName)"
        $manifest = Get-Content (Join-Path $pkg.InstallLocation 'AppxManifest.xml') -Raw
        ([regex]::Matches($manifest, '<uap3:FileTypeAssociation[\s\S]*?</uap3:FileTypeAssociation>') | ForEach-Object { $_.Value }) -join "`n"
        Log "open files with the package's own program id, the route Open with takes (ShellExecuteEx with a class)"
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ShellOpen
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO
    {
        public int cbSize; public uint fMask; public IntPtr hwnd; public string lpVerb; public string lpFile; public string lpParameters; public string lpDirectory;
        public int nShow; public IntPtr hInstApp; public IntPtr lpIDList; public string lpClass; public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIcon; public IntPtr hProcess;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
    public static void Open(string progId, string path)
    {
        var info = new SHELLEXECUTEINFO { cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)), fMask = 0x1, lpVerb = "open", lpFile = path, lpClass = progId, nShow = 1 };
        if (!ShellExecuteEx(ref info)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
}
'@
        # Installing the package listed its program id under the extension's Open with list.
        $progId = (Get-Item 'Registry::HKEY_CLASSES_ROOT\.note\OpenWithProgids').GetValueNames() | Where-Object { $_ -like 'AppX*' } | Select-Object -First 1
        "package program id $progId"
        [ShellOpen]::Open($progId, $one)
        if (-not (Wait-Log 'document one.note')) { throw 'the first note did not arrive' }
        [ShellOpen]::Open($progId, $two)
        if (-not (Wait-Log 'document two.note')) { throw 'the second note did not arrive' }
        Get-Content $log
        "processes that logged: $(@((Get-Content $log) | ForEach-Object { ($_ -split ' ')[0] } | Sort-Object -Unique).Count)"
    }
}
finally {
    Stop-Logged
    Remove-Item $proofFile -ErrorAction SilentlyContinue
    if ($Step -eq 'user') {
        Oa uninstall $appId
        "after uninstall: program id key $(Test-Path "HKCU:\Software\Classes\$appId.document"), .note key present $(Test-Path 'HKCU:\Software\Classes\.note')"
    }
    else {
        Get-AppxPackage -Name $appId | Remove-AppxPackage
        "package removed: $(-not (Get-AppxPackage -Name $appId))"
    }
}
