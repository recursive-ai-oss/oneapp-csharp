# Proves that a button pressed on a Windows toast reaches a packaged OneApp app as AppShell.NotificationActivated, with the app already running
# and with it closed. The app is tests/OneApp.ToastProof, given a sparse package identity (a loose manifest that points at the folder holding
# its exe, so Developer Mode is needed and no certificate). The script presses "Accept" with injected mouse input at the toast's place in the
# bottom-right corner and prints the app's log. Run it in the interactive desktop session. It removes the package when it ends.
#
#   buttons.ps1 -App C:\path\to\published\app [-Out C:\path]
param([Parameter(Mandatory)][string]$App, [string]$Out = 'C:\oneapp\toastapp')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force $Out | Out-Null
$pkgDir = "$Out\pkg"; $name = 'OneApp.ToastProof'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Shot($file) {
  $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.X, $b.Y, 0, 0, $bmp.Size)
  $bmp.Save("$Out\$file.png"); $bmp.Dispose()
}
Add-Type -Namespace W -Name M -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, System.UIntPtr e);'
$log = "$env:LOCALAPPDATA\toastproof-app.txt"
function WaitLog($pattern, $seconds) {
  for ($i = 0; $i -lt $seconds * 4; $i++) { if ((Test-Path $log) -and ((Get-Content $log -Raw) -match $pattern)) { return $true }; Start-Sleep -Milliseconds 250 }
  $false
}
# The toast sits in the bottom-right corner of the work area; "Accept" is the left of its two buttons (measured on a capture at 1280x800).
function PressAccept {
  $wa = [System.Windows.Forms.SystemInformation]::WorkingArea
  [W.M]::SetCursorPos($wa.Right - 283, $wa.Bottom - 45) | Out-Null; Start-Sleep -Milliseconds 400
  [W.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [W.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}
# Windows keeps a toast back from an app whose window has the focus, so another program takes it.
$script:other = $null
function TakeFocus { $script:other = Start-Process notepad -PassThru; Start-Sleep -Seconds 2 }
function StopApp {
  if ($script:other) { Stop-Process -Id $script:other.Id -Force -ErrorAction SilentlyContinue; $script:other = $null } Get-Process OneApp.ToastProof -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500 }
try {
  Copy-Item "$repo\assets\icon.png" "$App\logo.png" -Force
  New-Item -ItemType Directory -Force $pkgDir | Out-Null
  Copy-Item "$repo\assets\icon.png" "$pkgDir\logo.png" -Force
  @"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10" xmlns:uap10="http://schemas.microsoft.com/appx/manifest/uap/windows10/10" xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities" IgnorableNamespaces="uap uap10 rescap">
  <Identity Name="$name" Publisher="CN=OneApp Test" Version="1.0.0.0" ProcessorArchitecture="x64" />
  <Properties><DisplayName>Toast Proof</DisplayName><PublisherDisplayName>Test</PublisherDisplayName><Logo>logo.png</Logo><uap10:AllowExternalContent>true</uap10:AllowExternalContent></Properties>
  <Dependencies><TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" /></Dependencies>
  <Resources><Resource Language="en-us" /></Resources>
  <Applications>
    <Application Id="App" Executable="OneApp.ToastProof.exe" uap10:TrustLevel="mediumIL" uap10:RuntimeBehavior="win32App">
      <uap:VisualElements DisplayName="Toast Proof" Description="Notification action proof" BackgroundColor="transparent" Square150x150Logo="logo.png" Square44x44Logo="logo.png" />
    </Application>
  </Applications>
  <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
"@ | Set-Content "$pkgDir\AppxManifest.xml" -Encoding utf8
  Get-AppxPackage -Name $name | Remove-AppxPackage -ErrorAction SilentlyContinue
  Add-AppxPackage -Register "$pkgDir\AppxManifest.xml" -ExternalLocation $App
  $pkg = Get-AppxPackage -Name $name
  $aumid = "$($pkg.PackageFamilyName)!App"
  "package: $($pkg.PackageFullName)"
  Set-Content "$App\toastapp.args" '25'

  '== 1. the app is running when the button is pressed'
  Remove-Item $log -ErrorAction SilentlyContinue
  Start-Process "shell:AppsFolder\$aumid"
  Start-Sleep 2; TakeFocus
  if (-not (WaitLog 'NOTIFIED|FAILED' 20)) { 'no NOTIFIED line' }
  Start-Sleep 1; Shot 'running-toast'
  PressAccept
  [void](WaitLog 'ACTIVATED' 15); Start-Sleep 3
  Get-Content $log
  StopApp

  '== 2. the app is closed when the button is pressed'
  Remove-Item $log -ErrorAction SilentlyContinue
  Start-Process "shell:AppsFolder\$aumid"
  Start-Sleep 2; TakeFocus
  if (-not (WaitLog 'NOTIFIED|FAILED' 20)) { 'no NOTIFIED line' }
  Start-Sleep 1; Shot 'closed-toast'
  StopApp
  PressAccept
  [void](WaitLog 'ACTIVATED' 15); Start-Sleep 3
  Get-Content $log
}
catch { $_ | Out-String }
finally {
  StopApp
  Get-AppxPackage -Name $name | Remove-AppxPackage
  Remove-Item "$App\toastapp.args" -ErrorAction SilentlyContinue
  'cleaned up'
}
