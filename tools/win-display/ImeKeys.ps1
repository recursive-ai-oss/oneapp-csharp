# Tries the usual ways of switching the Japanese IME on and reports whether typed 'a' becomes hiragana.
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
$art = "$root\..\art\bin"; $prof = "$root\tools\win-display\ImeProfile.ps1"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -PassThru
Start-Sleep 9
function O { & $cli @args --app $info 2>&1 | Out-String }
$h = [RealInput]::Window($p.Id)
[RealInput]::Foreground($h); Start-Sleep 1
& powershell -STA -ExecutionPolicy Bypass -File $prof ja; Start-Sleep 2
$b = ((O query '#name') | ConvertFrom-Json).matches[0].bounds
[RealInput]::ClickClient($h, [int]($b.x + 20), [int]($b.y + $b.height / 2)); Start-Sleep 1
function Val { ((O query '#name') | ConvertFrom-Json).matches[0].text }
function Clear { [RealInput]::Chord(0x11, 0x41); [RealInput]::Key(0x08); Start-Sleep 1 }
$tests = [ordered]@{
  'none' = { };
  'Alt+`' = { [RealInput]::Chord(0x12, 0xC0) };
  'Ctrl+Space' = { [RealInput]::Chord(0x11, 0x20) };
  'VK_IME_ON 0x16' = { [RealInput]::Key(0x16) };
  'VK_KANJI 0x19' = { [RealInput]::Key(0x19) };
  'VK_CONVERT 0x1C' = { [RealInput]::Key(0x1C) };
  'VK_NONCONVERT 0x1D' = { [RealInput]::Key(0x1D) };
  'Shift+Alt+`' = { [RealInput]::Chord(0x10, 0xC0) };
}
foreach ($k in $tests.Keys) {
  & $tests[$k]; Start-Sleep 1
  [RealInput]::Letters('a'); Start-Sleep 1
  "$k -> value '" + (Val) + "' ime " + [RealInput]::ImeState($h) + " windows: " + ([RealInput]::ImeWindows() -replace "`r?`n", ';')
  [RealInput]::Key(0x1B); Clear
}
& powershell -STA -ExecutionPolicy Bypass -File $prof en
Stop-Process -Id $p.Id -Force
