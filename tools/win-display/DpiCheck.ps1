# Sets the display scale (any step, including those Settings does not offer), starts Verify and checks, for each scale:
# the window's client size, the page's viewport and scale, real mouse clicks (SendInput) landing on the right element,
# UI Automation bounds, and a window capture in cap-dpi\. Always puts the scale back to what it was.
#   powershell -File tools\win-display\DpiCheck.ps1 150 200
# -HarnessClicks sends the clicks through the harness instead of SendInput, for a machine whose input desktop is not reachable (locked, screen saver).
param([int[]]$Scales = @(150, 200), [switch]$HarnessClicks)
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$art = "$root\..\art\bin"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$ds = "$root\tools\win-display\DisplayScale.ps1"
$original = [int](([regex]::Match((& $ds get), 'scale (\d+)%')).Groups[1].Value)
New-Item -ItemType Directory -Force "$root\cap-dpi" | Out-Null
$p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3   # a cold start can take longer than a fixed wait
function O { & $cli @args --app $info 2>&1 | Out-String }
function T($sel) { $j = '{\"selector\":\"' + $sel + '\"}'; (O call page_text $j).Trim() }
$h = [RealInput]::Window($p.Id)
try {
  foreach ($s in $Scales) {
    $f = $s / 100.0
    "=== $s%"
    & $ds set $s | Out-Null; Start-Sleep 5
    "scale now: " + (& $ds get) + "; " + [RealInput]::Client($h)
    [RealInput]::Foreground($h); Start-Sleep 1
    (O call windows).Trim().Substring(0, [Math]::Min(260, (O call windows).Trim().Length))
    "readout: " + (T '#scale')
    $b = ((O query '#pad') | ConvertFrom-Json).matches[0].bounds
    "pad bounds (css): $($b.x),$($b.y) $($b.width)x$($b.height)"
    $cx = [int](($b.x + 40) * $f); $cy = [int](($b.y + 10) * $f)
    if ($HarnessClicks) { O click '#pad' | Out-Null; "harness click on the pad -> " + (T '#hits') }
    else { [RealInput]::ClickClient($h, $cx, $cy); Start-Sleep 1
    "real click at device $cx,$cy -> expect pad offset about 40,10: " + (T '#hits') }
    $a = ((O query '#add') | ConvertFrom-Json).matches[0].bounds
    if ($HarnessClicks) { O click '#add' | Out-Null } else { [RealInput]::ClickClient($h, [int](($a.x + $a.width / 2) * $f), [int](($a.y + $a.height / 2) * $f)) }
    Start-Sleep 1
    "click on Add item -> " + (T '#status')
    $ae = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    $btn = $ae.FindFirst('Descendants', (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'Add item')))
    if ($btn) {
      $r = $btn.Current.BoundingRectangle; $o = [RealInput]::ClientToScreenPoint($h, 0, 0).Split(',')
      "UIA Add item rect (screen): $([int]$r.X),$([int]$r.Y) $([int]$r.Width)x$([int]$r.Height); expected about $([int]([int]$o[0] + $a.x * $f)),$([int]([int]$o[1] + $a.y * $f)) $([int]($a.width * $f))x$([int]($a.height * $f))"
    }
    O capture --source window --out "$root\cap-dpi\win-$s.png" | Out-Null
  }
}
finally {
  & $ds set $original | Out-Null; Start-Sleep 3
  "restored: " + (& $ds get)
  Stop-Process -Id $p.Id -Force
}
