# Checks the password field of the Verify sample from a UI Automation client, as a password manager or screen reader meets it:
# the control is a password Edit, its value reads empty, the Value pattern takes a set, the page hears the set as typing, and the value
# still reads empty afterwards. Only the length of what the page received is shown by the sample, never the text.
#   powershell -File tools\win-display\PasswordCheck.ps1
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$art = "$root\..\art\bin"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -PassThru
$failed = 0
function Check($name, $ok) { if ($ok) { "PASS $name" } else { "FAIL $name"; $script:failed = 1 } }
function O { & $cli @args --app $info 2>&1 | Out-String }
try {
  for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3
  $h = [RealInput]::Window($p.Id)
  $win = [System.Windows.Automation.AutomationElement]::FromHandle($h)
  $pw = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::IsPasswordProperty, $true)
  $field = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $pw)
  Check "a password element is in the tree" ($null -ne $field)
  if ($null -ne $field) {
    Check "it is an Edit" ($field.Current.ControlType -eq [System.Windows.Automation.ControlType]::Edit)
    $vp = $field.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    Check "the value reads empty" ($vp.Current.Value -eq '')
    Check "the value pattern is not read-only" (-not $vp.Current.IsReadOnly)
    $vp.SetValue('made-up-credential')
    Start-Sleep 2
    $len = (O call page_text '{\"selector\":\"#secretlen\"}').Trim()
    "page says: $len"
    Check "the page heard the set as typing" ($len -match 'password length: 18')
    Check "the value still reads empty" ($vp.Current.Value -eq '')
  }
} finally {
  if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }
}
if ($failed -eq 0) { "ALL PASS" } else { "SOME FAILED"; exit 1 }
