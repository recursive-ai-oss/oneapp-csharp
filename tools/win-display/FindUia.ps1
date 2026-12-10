# Reads the find bar with a UI Automation client: opens it with Ctrl+F, types a query with real keys, then walks the window's UIA tree and prints
# the bar's search landmark, its text field (name, value, focus), the match count and the buttons, presses Next through the Invoke pattern, and listens
# for the focus and live-region events a screen reader would hear. Run from the repository root in an interactive session.
param([string]$Query = 'item', [string]$Out = 'capuia')
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
$art = "$root\..\art\bin"
$exe = (Resolve-Path "$art\Verify\debug\Verify.exe").Path
$cli = (Resolve-Path "$art\OneApp.Cli\debug\oneapp.exe").Path
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -PassThru
for ($i = 0; $i -lt 60 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }; Start-Sleep 3
function O { & $cli @args --app $info 2>&1 | Out-String }
$h = [RealInput]::Window($p.Id)
[void][RealInput]::ForegroundHard($h); Start-Sleep 1
$AE = [System.Windows.Automation.AutomationElement]
$root_el = $AE::FromHandle($h)

# The handlers are compiled code: UI Automation calls them on its own threads, which have no PowerShell runspace.
Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, WindowsBase -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Windows.Automation;

public static class UiaListen
{
    public static readonly List<string> Log = new List<string>();
    static string Describe(AutomationElement e) { try { return e.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") + " '" + e.Current.Name + "'"; } catch { return "(gone)"; } }
    public static void Start(AutomationElement root)
    {
        Automation.AddAutomationFocusChangedEventHandler((s, e) => { lock (Log) Log.Add("focus -> " + Describe((AutomationElement)s)); });
        Automation.AddAutomationEventHandler(AutomationEvent.LookupById(20024), root, TreeScope.Subtree, (s, e) => { lock (Log) Log.Add("live region changed: " + Describe((AutomationElement)s)); });
        Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Subtree, (s, e) => { lock (Log) Log.Add("property " + e.Property.ProgrammaticName.Replace("AutomationElementIdentifiers.", "") + " of " + Describe((AutomationElement)s) + " = '" + e.NewValue + "'"); },
            AutomationElement.NameProperty, ValuePattern.ValueProperty, AutomationElement.HasKeyboardFocusProperty);
        Automation.AddStructureChangedEventHandler(root, TreeScope.Subtree, (s, e) => { lock (Log) Log.Add("structure " + e.StructureChangeType + " of " + Describe((AutomationElement)s)); });
    }
    public static string[] Snapshot() { lock (Log) { var a = Log.ToArray(); Log.Clear(); return a; } }
    public static void Stop() { Automation.RemoveAllEventHandlers(); }
}
'@
[UiaListen]::Start($root_el)

function Dump($el, $depth, $max) {
  if ($depth -gt $max) { return }
  $c = $el.Current
  $val = ''
  $vp = $null
  if ($el.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$vp)) { $val = " value='" + $vp.Current.Value + "'" }
  $pats = ($el.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers.Pattern', '' }) -join ','
  $r = $c.BoundingRectangle
  ("  " * $depth) + $c.ControlType.ProgrammaticName.Replace('ControlType.', '') + " '" + $c.Name + "'" + $val + " focus=" + $c.HasKeyboardFocus + " focusable=" + $c.IsKeyboardFocusable + " rect=" + [int]$r.X + "," + [int]$r.Y + " " + [int]$r.Width + "x" + [int]$r.Height + " [" + $pats + "] landmark=" + $c.LocalizedControlType + " live=" + $(try { $el.GetCurrentPropertyValue([System.Windows.Automation.AutomationElement]::LiveSettingProperty) } catch { '?' })
  $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
  for ($k = $w.GetFirstChild($el); $k -ne $null; $k = $w.GetNextSibling($k)) { Dump $k ($depth + 1) $max }
}

[RealInput]::Chord(0x11, 0x46); Start-Sleep 2
"=== find bar open, empty: " + (O call find '{}').Trim()
Dump $root_el 0 6 | Where-Object { $_ -match 'Find|search|Search|Previous|Next|Close|match|Document|Window' } | Select-Object -First 30
[RealInput]::Letters($Query); Start-Sleep 2
"=== after typing '$Query': " + (O call find '{}').Trim()
"--- events heard while typing:"; [UiaListen]::Snapshot() | Select-Object -First 25
$all = Dump $root_el 0 6
$all | Select-Object -First 60

# The bar's own controls, found by name, as a screen reader's cursor would reach them.
$cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Next match'
$next = $root_el.FindFirst([System.Windows.Automation.TreeScope]::Subtree, $cond)
"=== Next match button: " + $(if ($next) { $next.Current.ControlType.ProgrammaticName + " rect=" + $next.Current.BoundingRectangle } else { 'NOT FOUND' })
if ($next) {
  $ip = $next.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $ip.Invoke(); Start-Sleep 1
  "after Invoke(Next): " + (O call find '{}').Trim()
  "--- events heard:"; [UiaListen]::Snapshot() | Select-Object -First 25
}
$cond = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), 'Find in page'
$fields = $root_el.FindAll([System.Windows.Automation.TreeScope]::Subtree, $cond)
"=== elements named 'Find in page': " + $fields.Count
foreach ($f in $fields) { "  " + $f.Current.ControlType.ProgrammaticName + " value=" + $(try { $f.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { '(no value)' }) + " focus=" + $f.Current.HasKeyboardFocus + " rect=" + $f.Current.BoundingRectangle }
$fld = $fields | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit' } | Select-Object -First 1
if ($fld) {
  "=== set the field's value through UIA to 'fox'"
  $fld.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('fox'); Start-Sleep 1
  "after SetValue: " + (O call find '{}').Trim()
}
Start-Sleep 1
"=== events heard"
[UiaListen]::Snapshot() | Select-Object -First 60
[UiaListen]::Stop()
New-Item -ItemType Directory -Force "$root\$Out" | Out-Null
O capture --source window --out "$root\$Out\find-uia.png" | Out-Null
[RealInput]::Key(0x1B)
Stop-Process -Id $p.Id -Force
