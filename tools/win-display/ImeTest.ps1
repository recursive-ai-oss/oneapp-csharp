# Real composition with the Microsoft Japanese IME, driven with real keys, in Verify's input, textarea and contenteditable and in the find bar.
# For each field: "nihongo" (preedit), Space (conversion and the candidate list), Enter (commit), then "ka" and Escape (cancel). After each step
# the page's own event log, the windows the input method opened (class and rectangle) and a screen capture of the app window together with those
# windows are written to cap\. Run from the repository root in an interactive session; Verify and the CLI are built beside it (..\art\bin).
param([string[]]$Targets = @('name', 'area', 'rich', 'find'), [string]$Out = 'cap')
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName System.Drawing
Add-Type -MemberDefinition '[DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int rop); [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);' -Name Gdi -Namespace Cap
$art = "$root\..\art\bin"; $prof = "$root\tools\win-display\ImeProfile.ps1"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$cap = Join-Path $root $Out; New-Item -ItemType Directory -Force $cap | Out-Null
$p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3
function O { & $cli @args --app $info 2>&1 | Out-String }
function Txt($sel) { $j = '{\"selector\":\"' + $sel + '\"}'; (O call page_text $j).Trim() }
function Val($sel) { ((O query $sel) | ConvertFrom-Json).matches[0].text }
function Bounds($sel) { ((O query $sel) | ConvertFrom-Json).matches[0].bounds }
$h = [RealInput]::Window($p.Id)
"hwnd $h  " + [RealInput]::Client($h) + "  foreground=" + [RealInput]::ForegroundHard($h)
$base = [RealInput]::Windows()
& powershell -STA -ExecutionPolicy Bypass -File $prof ja; Start-Sleep 2
"state: " + [RealInput]::ImeState($h)

# New top-level windows since the baseline that are not the app's own: what the input method opened.
function ImeWins {
  [RealInput]::Windows() | Where-Object { ($base -notcontains $_) -and (($_ -split '\|')[2] -ne "$($p.Id)") }
}
function Snap($name) {
  $w = [RealInput]::WindowRect($h); $l = $w[0]; $t = $w[1]; $r = $w[2]; $b = $w[3]
  foreach ($x in ImeWins) {
    $m = [regex]::Match(($x -split '\|')[3], '^(-?\d+),(-?\d+) (\d+)x(\d+)$')
    if ($m.Success) { $l = [Math]::Min($l, [int]$m.Groups[1].Value); $t = [Math]::Min($t, [int]$m.Groups[2].Value); $r = [Math]::Max($r, [int]$m.Groups[1].Value + [int]$m.Groups[3].Value); $b = [Math]::Max($b, [int]$m.Groups[2].Value + [int]$m.Groups[4].Value) }
  }
  $bmp = New-Object System.Drawing.Bitmap ($r - $l), ($b - $t)
  # SRCCOPY | CAPTUREBLT: without CAPTUREBLT the input method's layered popup is left out of the copy.
  $g = [System.Drawing.Graphics]::FromImage($bmp); $dc = $g.GetHdc(); $sc = [Cap.Gdi]::GetDC([IntPtr]::Zero)
  [void][Cap.Gdi]::BitBlt($dc, 0, 0, $r - $l, $b - $t, $sc, $l, $t, 0x40CC0020); [void][Cap.Gdi]::ReleaseDC([IntPtr]::Zero, $sc); $g.ReleaseHdc($dc); $g.Dispose()
  $bmp.Save("$cap\$name.png"); $bmp.Dispose()
  "  capture $name.png  region $l,$t ${r}x$b"
}
function Step($tag, $name) {
  Start-Sleep 1
  "  [$tag] ime windows:"; ImeWins | ForEach-Object { "    $_" }
  Snap $name
}

foreach ($target in $Targets) {
  $n = $target; if ($target -ne 'find') { $target = '#' + $n }
  "=== $target"
  [RealInput]::Foreground($h)  # not the ALT tap again: a lone Alt in a OneApp window starts the system menu's modal loop
  if ($target -eq 'find') {
    [RealInput]::Chord(0x11, 0x46); Start-Sleep 1
    "find: " + (O call find '{}').Trim()
  } else {
    $b = Bounds $target
    "field bounds (client px, dip): $($b.x),$($b.y) $($b.width)x$($b.height)  client origin on screen: " + (([RealInput]::ClientOrigin($h)) -join ',')
    [RealInput]::ClickClient($h, [int]($b.x + 20), [int]($b.y + $b.height / 2)); Start-Sleep 1
    "focused: " + ((O query '*:focus') | ConvertFrom-Json).count
  }
  "state before: " + [RealInput]::ImeState($h)
  # The Kanji key toggles the input method; press it only when it is closed.
  if ((([RealInput]::ImeState($h)) -match 'imeOpen 0')) { [RealInput]::Key(0x19); Start-Sleep 1 }
  "state after kanji key: " + [RealInput]::ImeState($h)
  [RealInput]::Letters('nihongo'); Step 'preedit' "$n-1-preedit"
  if ($target -ne 'find') { "  value now: '" + (Val $target) + "'" }
  [RealInput]::Key(0x20); Step 'space' "$n-2-converted"
  [RealInput]::Key(0x20); Step 'space again' "$n-2b-candidates"
  [RealInput]::Key(0x0D); Step 'enter' "$n-3-committed"
  if ($target -ne 'find') { "  value after commit: '" + (Val $target) + "'" } else { "  find: " + (O call find '{}').Trim() }
  [RealInput]::Letters('ka'); Step 'ka' "$n-4-ka-preedit"
  [RealInput]::Key(0x1B); Step 'escape' "$n-5-cancelled"
  if ($target -ne 'find') { "  value after escape: '" + (Val $target) + "'"; "  event log:"; (((Txt '#fulllog') | ConvertFrom-Json).text -split ' (?=(?:name|area|rich) (?:composition|input|beforeinput|keydown|keyup))') | Where-Object { $_ -like "$n *" } | ForEach-Object { "    $_" } }
  else { "  find: " + (O call find '{}').Trim(); [RealInput]::Key(0x1B); Start-Sleep 1; "  find after esc: " + (O call find '{}').Trim() }
}
& powershell -STA -ExecutionPolicy Bypass -File $prof en
Stop-Process -Id $p.Id -Force
