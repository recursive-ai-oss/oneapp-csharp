# The window while Windows runs its own loop for it. With real input from SendInput: a letter typed with no input method reports isComposing false;
# Alt+Space opens the system menu and the app still answers the harness; a drag on the window's right edge resizes it and the page is redrawn and the
# harness answers while the button is held. Captures of the app's window only go to cap\. Run from the repository root in an interactive session;
# Verify and the CLI are built beside it (..\art\bin).
param([string]$Out = 'cap')
$ErrorActionPreference = 'Continue'
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName System.Drawing
Add-Type -MemberDefinition '[DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int rop); [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);' -Name Gdi -Namespace Cap
$art = "$root\..\art\bin"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$cap = Join-Path $root $Out; New-Item -ItemType Directory -Force $cap | Out-Null
$p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3
$h = [RealInput]::Window($p.Id)
"hwnd $h  " + [RealInput]::Client($h) + "  foreground=" + [RealInput]::ForegroundHard($h)

# One harness call, answered or not within the time given: the call runs in a job so a stalled app cannot stall this script.
function Ask($seconds, [string[]]$a) {
  $j = Start-Job { param($c, $i, $x) & $c @x --app $i 2>&1 | Out-String } -ArgumentList $cli, $info, $a
  if (Wait-Job $j -Timeout $seconds) { $r = (Receive-Job $j).Trim(); Remove-Job $j; "answered: " + $r.Substring(0, [Math]::Min(120, $r.Length)) }
  else { Stop-Job $j; Remove-Job $j -Force; "NO ANSWER in $seconds s" }
}
function Snap($name) {
  $w = [RealInput]::WindowRect($h); $l = $w[0]; $t = $w[1]; $r = $w[2]; $b = $w[3]
  $bmp = New-Object System.Drawing.Bitmap ($r - $l), ($b - $t)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $dc = $g.GetHdc(); $sc = [Cap.Gdi]::GetDC([IntPtr]::Zero)
  [void][Cap.Gdi]::BitBlt($dc, 0, 0, $r - $l, $b - $t, $sc, $l, $t, 0x40CC0020); [void][Cap.Gdi]::ReleaseDC([IntPtr]::Zero, $sc); $g.ReleaseHdc($dc); $g.Dispose()
  $bmp.Save("$cap\$name.png"); $bmp.Dispose()
  "  capture $name.png  window $l,$t ${r}x$b"
}

"=== a letter with no input method"
[RealInput]::ImeOpen($h, $false)
$b = ((& $cli query '#name' --app $info | ConvertFrom-Json).matches[0].bounds)
[RealInput]::ClickClient($h, [int]($b.x + 20), [int]($b.y + $b.height / 2)); Start-Sleep 1
[RealInput]::Letters('a'); Start-Sleep 1
"log: " + ((& $cli call page_text '{\"selector\":\"#fulllog\"}' --app $info | ConvertFrom-Json).text -replace "`n", ' | ')
"value: " + ((& $cli query '#name' --app $info | ConvertFrom-Json).matches[0].text)

"=== Alt+Space (system menu loop)"
[RealInput]::Foreground($h)
[RealInput]::Chord(0x12, 0x20); Start-Sleep 1
Ask 10 @('call', 'page_text', '{\"selector\":\"h1\"}')
Snap 'menu-open'
[RealInput]::Key(0x1B); Start-Sleep 1
Ask 10 @('call', 'page_text', '{\"selector\":\"h1\"}')

"=== drag the right edge (the middle of the edge, well above the taskbar)"
$w = [RealInput]::WindowRect($h)
$x = $w[2] - 3; $y = $w[1] + 400
"before: " + [RealInput]::Client($h)
Snap 'drag-0-before'
[RealInput]::MouseDownAt($x, $y)
for ($i = 1; $i -le 20; $i++) { [RealInput]::MoveTo($x + 10 * $i, $y) }
Start-Sleep 1
"mid-drag: " + [RealInput]::Client($h)
Ask 10 @('call', 'page_text', '{\"selector\":\"h1\"}')
Ask 10 @('query', '#page')
Snap 'drag-1-mid'
[RealInput]::MouseUp(); Start-Sleep 1
"after: " + [RealInput]::Client($h)
Snap 'drag-2-after'
Stop-Process -Id $p.Id -Force
