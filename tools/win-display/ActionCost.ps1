# What the page itself costs for the edits UiaData.ps1 makes, with no screen reader attached: samples\AccessibleData is driven through the harness
# (click by selector) and each click's wall time is printed, so the time a screen reader's action takes can be split into the page's and the bridge's.
#   tools\win-display\ActionCost.ps1 [-Rows 100000]
# Run from the repository root in an interactive session, with the .NET SDK on the path.
param([int]$Rows = 100000)
$ErrorActionPreference = 'Continue'
$root = (Get-Location).Path
$art = Join-Path (Split-Path $root -Parent) 'art'
$env:ONEAPP_ARTIFACTS = $art
if (Test-Path "$root\.nodefeed") { $env:RestoreAdditionalProjectSources = "$root\.nodefeed" }
dotnet build samples\AccessibleData -c Debug --nologo -v quiet -clp:NoSummary
dotnet build src\OneApp.Cli -c Debug --nologo -v quiet -clp:NoSummary
$exe = (Get-ChildItem "$art" -Recurse -Filter AccessibleData.exe | Where-Object { $_.FullName -match 'debug' } | Select-Object -First 1).FullName
$cli = (Get-ChildItem "$art" -Recurse -Filter oneapp.exe | Where-Object { $_.FullName -match 'debug' } | Select-Object -First 1).FullName
$info = "$root\h2.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -ArgumentList @('--rows', "$Rows") -PassThru
for ($i = 0; $i -lt 90 -and -not (Test-Path $info); $i++) { Start-Sleep 1 }
Start-Sleep 5
Write-Output "=== rows=$Rows, no screen reader"
foreach ($sel in '#edit', '#add', '#remove', '#rename', '#add', '#remove') {
  $t = Measure-Command { & $cli click $sel --app $info 2>&1 | Out-Null }
  "click $sel : {0:0} ms" -f $t.TotalMilliseconds
}
Stop-Process -Id $p.Id -Force
