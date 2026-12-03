# Walks a signed MSIX through install, upgrade and removal on a Windows machine, the way a person does it from the command line.
# Run from the repository root in Windows PowerShell, in the user's own desktop session. The signing certificate must be trusted in
# LocalMachine\TrustedPeople and its subject must be the publisher. Needs the .NET SDK and the C++ build tools (NativeAOT).
#
#   tools\msix-check.ps1 -Step build           builds the oneapp tool
#   tools\msix-check.ps1 -Step install -Version 1.0.0     packages samples\Installable, installs it with `oneapp install`
#   tools\msix-check.ps1 -Step install -Version 2.0.0     the same at a higher version: an upgrade in place
#   tools\msix-check.ps1 -Step launch -Version 1.0.0          starts the app from its Start-menu entry and reports what is installed
#   tools\msix-check.ps1 -Step remove          `oneapp uninstall`, then reports what is left
#
# The certificate comes from ONEAPP_WINDOWS_CERT_B64 (the .pfx, base64) and ONEAPP_WINDOWS_CERT_PASSWORD; it is written to the work folder
# for the run and deleted when the step ends.
param(
    [Parameter(Mandatory)][ValidateSet('build', 'install', 'launch', 'remove')][string]$Step,
    [string]$Version = '1.0.0',
    [string]$Work = (Join-Path $env:USERPROFILE 'msix-check'),
    [string]$Out
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root 'captures' }
$cli = Join-Path $Work 'cli\oneapp.dll'
$project = Join-Path $root 'samples\Installable'
$appId = 'org.recursiveai.Installable'
New-Item -ItemType Directory -Force -Path $Work, $Out | Out-Null

function Report {
    $pkg = Get-AppxPackage -Name $appId
    if ($pkg) { "package: $($pkg.PackageFullName) version=$($pkg.Version) publisher=$($pkg.Publisher)" } else { 'package: none' }
    $start = Get-StartApps | Where-Object { $_.Name -like 'Installable*' }
    if ($start) { "start entry: $($start.Name) -> $($start.AppID)" } else { 'start entry: none' }
    # A packaged app's writes under %LOCALAPPDATA% land in its package's private copy; the unpackaged location is listed too.
    $places = @(Join-Path $env:LOCALAPPDATA "$appId\launches.txt")
    if ($pkg) { $places += Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalCache\Local\$appId\launches.txt" }
    foreach ($f in $places) { if (Test-Path $f) { "count file $f = $(Get-Content $f)" } else { "count file $f : none" } }
}

switch ($Step) {
    'build' {
        dotnet build (Join-Path $root 'src\OneApp.Cli') -c Release -o (Join-Path $Work 'cli') --nologo -v quiet -clp:NoSummary
        if ($LASTEXITCODE) { throw "build failed: $LASTEXITCODE" }
    }
    'install' {
        $pfx = Join-Path $Work 'signing.pfx'
        [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:ONEAPP_WINDOWS_CERT_B64))
        try {
            $env:OneAppVersion = $Version
            # The sibling preview packages, when a folder of them sits next to the script's repository root (tmpfeed).
            $feed = Join-Path $root 'tmpfeed'
            if (Test-Path $feed) { $env:RestoreAdditionalProjectSources = $feed }
            $env:ONEAPP_WINDOWS_CERT = $pfx
            dotnet $cli install $project
            if ($LASTEXITCODE) { throw "oneapp install exited $LASTEXITCODE" }
        }
        finally { Remove-Item -Force $pfx -ErrorAction SilentlyContinue }
        Report
    }
    'launch' {
        Get-Process installable -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null }
        $app = Get-StartApps | Where-Object { $_.Name -like 'Installable*' } | Select-Object -First 1
        if (-not $app) { throw 'no Start-menu entry' }
        Start-Process "shell:AppsFolder\$($app.AppID)"
        Start-Sleep -Seconds 6
        # Pictures to look at: the app's own window (drawn by the window system even when another window covers it) and the whole screen.
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        Add-Type -Namespace Win -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r); public struct RECT { public int L, T, R, B; }'
        $proc = Get-Process installable -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
        if ($proc) {
            "window title: $($proc.MainWindowTitle)"
            $r = New-Object Win.Native+RECT
            [Win.Native]::GetWindowRect($proc.MainWindowHandle, [ref]$r) | Out-Null
            $w = New-Object Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
            $g = [Drawing.Graphics]::FromImage($w)
            [Win.Native]::PrintWindow($proc.MainWindowHandle, $g.GetHdc(), 2) | Out-Null
            $g.ReleaseHdc()
            $w.Save((Join-Path $Out "window-$Version.png"), [Drawing.Imaging.ImageFormat]::Png)
        }
        $b = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
        [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
        $bmp.Save((Join-Path $Out "screen-$Version.png"), [Drawing.Imaging.ImageFormat]::Png)
        Report
    }
    'remove' {
        dotnet $cli uninstall $appId
        if ($LASTEXITCODE) { throw "oneapp uninstall exited $LASTEXITCODE" }
        Report
    }
}
