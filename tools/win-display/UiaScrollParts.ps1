# Reads samples\ScrollParts the way a screen reader does, through the UI Automation client API: the tree (control type, name, enabled, selected) at the start,
# after the Down button is invoked and after the last marker is invoked. The marker group and the buttons are siblings of the scroll container.
#   tools\win-display\UiaScrollParts.ps1 [-Links]
# Run from the repository root in an interactive session, with the .NET SDK on the path. It touches only the app it starts.
param([switch]$Links)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$art = Join-Path (Split-Path $root -Parent) 'art'
$env:ONEAPP_ARTIFACTS = $art
if (Test-Path "$root\.nodefeed") { $env:RestoreAdditionalProjectSources = "$root\.nodefeed" }
dotnet build samples\ScrollParts -c Debug --nologo -v quiet -clp:NoSummary
if ($LASTEXITCODE) { throw 'build failed' }
$exe = (Get-ChildItem "$art" -Recurse -Filter ScrollParts.exe | Where-Object { $_.FullName -match 'debug' } | Select-Object -First 1).FullName
$a = @("--normal"); if ($Links) { $a = @("--links") }
$p = Start-Process $exe -ArgumentList $a -PassThru
try {
    for ($i = 0; $i -lt 90 -and [RealInput]::Window($p.Id) -eq [IntPtr]::Zero; $i++) { Start-Sleep 1 }
    Start-Sleep 3
    $h = [RealInput]::Window($p.Id)
    $AE = [System.Windows.Automation.AutomationElement]
    $TS = [System.Windows.Automation.TreeScope]
    $win = $AE::FromHandle($h)
    function Dump($e, $d) {
        $sel = ''
        $o = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$o)) { $sel = if ($o.Current.IsSelected) { ' selected' } else { ' unselected' } }
        '{0}{1} "{2}"{3}{4}' -f ('  ' * $d), $e.Current.ControlType.ProgrammaticName.Replace('ControlType.', ''), $e.Current.Name, $(if ($e.Current.IsEnabled) { '' } else { ' disabled' }), $sel
        $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
        for ($c = $w.GetFirstChild($e); $c -ne $null; $c = $w.GetNextSibling($c)) { Dump $c ($d + 1) }
    }
    function Find($name) {
        $cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $name
        $win.FindFirst($TS::Descendants, $cond)
    }
    function Act($name) {
        "`n### invoke $name"
        $e = Find $name
        $o = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$o)) { $o.Invoke() }
        elseif ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$o)) { $o.Select() }
        else { 'no pattern to act with' }
        Start-Sleep 1
    }
    '### initial'; Dump $win 0
    Act 'Down'; Dump $win 0
    Act 'Four'; Dump $win 0
}
finally { if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id } }
