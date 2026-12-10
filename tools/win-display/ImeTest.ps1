# Real composition with the Microsoft Japanese IME in Verify's input and contenteditable; captures in cap5\.
$ErrorActionPreference = 'Continue'
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
$art = "$root\..\art\bin"; $prof = "$root\tools\win-display\ImeProfile.ps1"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3   # a cold start can take longer than a fixed wait
function O { & $cli @args --app $info 2>&1 | Out-String }
function Txt($sel) { $j = '{\"selector\":\"' + $sel + '\"}'; $o = (O call page_text $j).Trim(); if ($o.Length -gt 200) { $o.Substring(0,200) } else { $o } }
New-Item -ItemType Directory -Force "$root\cap5" | Out-Null
$h = [RealInput]::Window($p.Id)
"hwnd $h  " + [RealInput]::Client($h)
[RealInput]::Foreground($h); Start-Sleep 1
& powershell -STA -ExecutionPolicy Bypass -File $prof ja; Start-Sleep 2; "state: " + [RealInput]::ImeState($h)
foreach ($target in @('#name', '#rich')) {
  "=== $target"
  $r = O query $target
  $b = ($r | ConvertFrom-Json).matches[0].bounds
  [RealInput]::ClickClient($h, [int]($b.x + 20), [int]($b.y + $b.height / 2)); Start-Sleep 1
  "focus: " + ((O query ':focus') | ConvertFrom-Json).matches[0].id
  [RealInput]::Foreground($h); Start-Sleep 1; "state before: " + [RealInput]::ImeState($h); [RealInput]::Key(0x19); Start-Sleep 1; "state after kanji key: " + [RealInput]::ImeState($h)
  [RealInput]::Letters('nihongo'); Start-Sleep 1
  "after letters: " + (Txt '#comp')
  O capture --source window --out "$root\cap5\$($target.TrimStart('#'))-1-preedit.png" | Out-Null
  [RealInput]::Key(0x20); Start-Sleep 1      # Space: convert, opens the candidate list
  "after space: " + (Txt '#comp')
  "ime windows:"; [RealInput]::ImeWindows()
  O capture --source window --out "$root\cap5\$($target.TrimStart('#'))-2-candidates.png" | Out-Null
  [RealInput]::Key(0x0D); Start-Sleep 1      # Enter: commit
  "after enter: " + (Txt '#comp')
  O capture --source window --out "$root\cap5\$($target.TrimStart('#'))-3-committed.png" | Out-Null
  "value: " + ((O query $target) | ConvertFrom-Json).matches[0].text
  # second composition cancelled with Escape
  [RealInput]::Letters('ka'); Start-Sleep 1
  "ka preedit: " + (Txt '#comp')
  [RealInput]::Key(0x1B); Start-Sleep 1
  "after esc: " + (Txt '#comp') + " value: " + ((O query $target) | ConvertFrom-Json).matches[0].text
}
& powershell -STA -ExecutionPolicy Bypass -File $prof en
Stop-Process -Id $p.Id -Force
