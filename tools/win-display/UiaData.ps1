# Uses samples\AccessibleData the way a screen-reader user does, through the UI Automation client API and real keyboard input, and prints what the
# client reads and hears for each step: typed text, a focus move, a table cell edit, a row added and removed, a link added, a label renamed and a
# live region. After each step it prints what the accessibility bridge says it cost (the app's `status`: looks that patched the picture, looks that
# built it again, objects worked out), so the same run at 1000, 20000 and 100000 rows shows whether an edit costs more as the page grows.
#   tools\win-display\UiaData.ps1 [-Rows 2] [-Out capuia] [-Quick]
# Run from the repository root in an interactive session, with the .NET SDK on the path. -Quick skips reading the whole tree (for big tables).
param([int]$Rows = 2, [string]$Out = 'capuia', [switch]$Quick)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = (Get-Location).Path
. "$root\tools\win-display\RealInput.ps1"
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
$art = Join-Path (Split-Path $root -Parent) 'art'
$env:ONEAPP_ARTIFACTS = $art
if (Test-Path "$root\.nodefeed") { $env:RestoreAdditionalProjectSources = "$root\.nodefeed" }
dotnet build samples\AccessibleData -c Debug --nologo -v quiet -clp:NoSummary
if ($LASTEXITCODE) { throw 'build failed' }
dotnet build src\OneApp.Cli -c Debug --nologo -v quiet -clp:NoSummary
if ($LASTEXITCODE) { throw 'cli build failed' }
$exe = (Get-ChildItem "$art" -Recurse -Filter AccessibleData.exe | Where-Object { $_.FullName -match 'debug' } | Select-Object -First 1).FullName
$cli = (Get-ChildItem "$art" -Recurse -Filter oneapp.exe | Where-Object { $_.FullName -match 'debug' } | Select-Object -First 1).FullName
$info = "$root\h.json"; Remove-Item $info -ea 0
$env:ONEAPP_HARNESS = 'tcp:0'; $env:ONEAPP_HARNESS_INFO = $info
$p = Start-Process $exe -ArgumentList @('--rows', "$Rows") -PassThru
for ($i = 0; $i -lt 90 -and ([RealInput]::Window($p.Id) -eq [IntPtr]::Zero -or -not (Test-Path $info)); $i++) { Start-Sleep 1 }
Start-Sleep 3
function O { & $cli @args --app $info 2>&1 | Out-String }
$h = [RealInput]::Window($p.Id)
[void][RealInput]::ForegroundHard($h); Start-Sleep 1
New-Item -ItemType Directory -Force "$root\$Out" | Out-Null
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$rootEl = $AE::FromHandle($h)

# The handlers are compiled code: UI Automation calls them on its own threads, which have no PowerShell runspace.
Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, WindowsBase -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Windows.Automation;
public static class UiaListen
{
    public static readonly List<string> Log = new List<string>();
    static string Describe(AutomationElement e) { try { return e.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") + " '" + e.Current.Name + "'"; } catch { return "(gone)"; } }
    static void Add(string s) { lock (Log) Log.Add(s); }
    public static void Start(AutomationElement root)
    {
        Automation.AddAutomationFocusChangedEventHandler((s, e) => Add("focus -> " + Describe((AutomationElement)s)));
        Automation.AddAutomationEventHandler(AutomationEvent.LookupById(20024), root, TreeScope.Subtree, (s, e) => Add("live region changed: " + Describe((AutomationElement)s)));
        Automation.AddAutomationEventHandler(AutomationEvent.LookupById(20035), root, TreeScope.Subtree, (s, e) => Add("notification: " + Describe((AutomationElement)s)));
        Automation.AddAutomationEventHandler(TextPattern.TextChangedEvent, root, TreeScope.Subtree, (s, e) => Add("text changed: " + Describe((AutomationElement)s)));
        Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Subtree, (s, e) => Add("property " + e.Property.ProgrammaticName.Replace("AutomationElementIdentifiers.", "") + " of " + Describe((AutomationElement)s) + " = '" + e.NewValue + "'"),
            AutomationElement.NameProperty, ValuePattern.ValueProperty, AutomationElement.HasKeyboardFocusProperty);
        Automation.AddStructureChangedEventHandler(root, TreeScope.Subtree, (s, e) => Add("structure " + e.StructureChangeType + " of " + Describe((AutomationElement)s)));
    }
    public static string[] Snapshot() { lock (Log) { var a = Log.ToArray(); Log.Clear(); return a; } }
    public static void Stop() { Automation.RemoveAllEventHandlers(); }
}
'@

# The first look builds the whole picture once (a page of 100000 rows takes a while); wait for it.
$main = $null
$sw = [Diagnostics.Stopwatch]::StartNew()
for ($i = 0; $i -lt 40 -and -not $main; $i++) {
  # The element is resolved again on each try: a first look that outlasts the platform layer's 5 s wait leaves the first element unusable.
  try { $rootEl = $AE::FromHandle($h); $main = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetFirstChild($rootEl); if (-not $main) { "  attempt ${i}: null after $($sw.Elapsed.TotalSeconds) s" } } catch { "  attempt ${i}: " + $_.Exception.Message + " after $($sw.Elapsed.TotalSeconds) s" }
  if (-not $main) { Start-Sleep 1 }
}
Write-Output "first read ready after $($sw.Elapsed.TotalSeconds) s"
# The listeners come after the first read: a client that subscribes first makes the first look wait behind its own subscriptions.
[UiaListen]::Start($rootEl)
function Dump($el, $depth, $max) {
  if ($depth -gt $max) { return }
  $c = $el.Current
  $val = ''
  $vp = $null
  if ($el.TryGetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern, [ref]$vp)) { $val = " value='" + $vp.Current.Value + "'" }
  $pats = ($el.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName -replace 'PatternIdentifiers.Pattern', '' }) -join ','
  ("  " * $depth) + $c.ControlType.ProgrammaticName.Replace('ControlType.', '') + " '" + $c.Name + "'" + $val + " focus=" + $c.HasKeyboardFocus + " [" + $pats + "]"
  $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker
  $n = 0
  for ($k = $w.GetFirstChild($el); $k -ne $null -and $n -lt 12; $k = $w.GetNextSibling($k)) { Dump $k ($depth + 1) $max; $n++ }
}
function Find($name, $type) {
  $c = New-Object System.Windows.Automation.PropertyCondition ($AE::NameProperty), $name
  if ($type) { $c = New-Object System.Windows.Automation.AndCondition $c, (New-Object System.Windows.Automation.PropertyCondition ($AE::ControlTypeProperty), $type) }
  # Children of the page's main group: reaching the field or a button must not walk a table of tens of thousands of rows, as a real client would not.
  $main.FindFirst($TS::Children, $c)
}
function Last { $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker; $k = $w.GetLastChild($main); $k.Current.ControlType.ProgrammaticName + " '" + $k.Current.Name + "' (last child of the page)"; if (-not $k.Current.Name) { $c = $w.GetFirstChild($k); if ($c) { "  inside it: " + $c.Current.ControlType.ProgrammaticName + " '" + $c.Current.Name + "'" } } }
function Table {
  # An action that takes the page seconds (a table of 100000 rows laid out again) can leave the next question unanswered for a while, as it does a person's screen reader: ask again.
  for ($i = 0; $i -lt 30; $i++) {
    try { $t = Find 'Orders' ([System.Windows.Automation.ControlType]::Table); if ($t) { if ($i) { "(table answered after $i retries)" | Out-Host }; return $t } } catch { }
    if ($i -eq 2) { try { "(children of the page: " + (($main.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.ControlType.ProgrammaticName + " '" + $_.Current.Name + "'" }) -join ', ') + ")" | Out-Host } catch { "(children of the page: $($_.Exception.GetType().Name))" | Out-Host } }
    Start-Sleep 1
  }
}
function CellOf($row) { $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker; $c = $w.GetFirstChild($row); if ($c) { $c.Current.ControlType.ProgrammaticName + " '" + $c.Current.Name + "'" } else { 'NONE' } }
# The table's children are what the page has: the caption, the head's row group, then the rows (an implicit body is no object of its own). The last child is
# a row; the first row is the first child of the same type.
function LastRow { [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetLastChild((Table)) }
function FirstRow { $w = [System.Windows.Automation.TreeWalker]::ControlViewWalker; $t = Table; $last = $w.GetLastChild($t); $k = $w.GetFirstChild($t); while ($k -and $k.Current.ControlType.Id -ne $last.Current.ControlType.Id) { $k = $w.GetNextSibling($k) }; $k }
function Work { $s = (O status | ConvertFrom-Json); $a = $s.accessibility; "bridge: state=$($a.state) patches=$($a.patches) rebuilds=$($a.rebuilds) objectsBuilt=$($a.objectsBuilt) $($a.lastRebuild)" }
$script:last = $null
function Step($title, [scriptblock]$act) {
  Write-Output ""
  Write-Output "=== $title"
  [void][UiaListen]::Snapshot()
  $b = (O status | ConvertFrom-Json).accessibility
  & $act
  Start-Sleep -Milliseconds 1500
  $a = (O status | ConvertFrom-Json).accessibility
  Write-Output "--- events heard:"
  [UiaListen]::Snapshot() | Select-Object -First 25 | ForEach-Object { "  $_" }
  Write-Output ("--- cost of this step: patches +{0} rebuilds +{1} objectsBuilt +{2} {3}" -f ($a.patches - $b.patches), ($a.rebuilds - $b.rebuilds), ($a.objectsBuilt - $b.objectsBuilt), $a.lastRebuild)
}
function Press($name) {
  $e = Find $name ([System.Windows.Automation.ControlType]::Button)
  if (-not $e) { "(button '$name' not found)"; return }
  $sw = [Diagnostics.Stopwatch]::StartNew()
  try { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); "invoked '$name' in {0:0} ms" -f $sw.Elapsed.TotalMilliseconds }
  catch { "invoking '$name' failed after {0:0} ms: {1}" -f $sw.Elapsed.TotalMilliseconds, $_.Exception.InnerException.GetType().Name }
}

Write-Output "=== rows=$Rows pid=$($p.Id)"
if (-not $Quick) { Write-Output "=== the tree as first read"; Dump $rootEl 0 5 | Select-Object -First 70 }
[void][UiaListen]::Snapshot()
Write-Output (Work)

function Timed($label, [scriptblock]$b) { $sw = [Diagnostics.Stopwatch]::StartNew(); $r = & $b; "{0}: {1} ({2:0} ms)" -f $label, $r, $sw.Elapsed.TotalMilliseconds }
Step 'read the table through the Grid, Table, GridItem and TableItem patterns' {
  $t = Table; if (-not $t) { '(table not found)'; return }
  $g = $t.GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern)
  "grid: $($g.Current.RowCount) rows x $($g.Current.ColumnCount) columns"
  $tp = $t.GetCurrentPattern([System.Windows.Automation.TablePattern]::Pattern)
  "column headers: " + (($tp.Current.GetColumnHeaders() | ForEach-Object { "'" + $_.Current.Name + "'" }) -join ', ') + " row or column major: $($tp.Current.RowOrColumnMajor)"
  foreach ($rc in @(@(1, 1), @(([int]($g.Current.RowCount / 2)), 0), @(($g.Current.RowCount - 1), 1))) {
    Timed "GetItem($($rc[0]),$($rc[1]))" {
      $c = $g.GetItem($rc[0], $rc[1]); $gi = $c.GetCurrentPattern([System.Windows.Automation.GridItemPattern]::Pattern)
      $ti = $c.GetCurrentPattern([System.Windows.Automation.TableItemPattern]::Pattern)
      "'" + $c.Current.Name + "' row=" + $gi.Current.Row + " col=" + $gi.Current.Column + " span=" + $gi.Current.RowSpan + "x" + $gi.Current.ColumnSpan + " header='" + (($ti.Current.GetColumnHeaderItems() | ForEach-Object { $_.Current.Name }) -join ',') + "' grid=" + $gi.Current.ContainingGrid.Current.Name
    }
  }
}
Step 'focus the name field through UIA, then type "ab" with real keys' {
  $f = Find 'Name' ([System.Windows.Automation.ControlType]::Edit); if (-not $f) { "(field not found)"; return }
  $f.SetFocus(); Start-Sleep -Milliseconds 500
  [RealInput]::Letters('ab')
  Start-Sleep -Milliseconds 500
  "field value now: '" + $f.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value + "'"
  "Text pattern: '" + $f.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetText(-1) + "'"
}
Step 'move focus with Shift+Tab (real key)' {
  [RealInput]::Chord(0x10, 0x09)
  Start-Sleep -Milliseconds 500
  "focused now: " + $AE::FocusedElement.Current.Name
}
Step 'edit a table cell (Invoke "Edit cell")' {
  Press 'Edit cell'
  "first row's first cell read back: " + (CellOf (FirstRow))
}
Step 'add a row (Invoke "Add row")' {
  Press 'Add row'
  "last row's first cell read back: " + (CellOf (LastRow))
  "status line: " + (Last)
}
Step 'remove a row (Invoke "Remove row")' {
  Press 'Remove row'
  "last row's first cell now: " + (CellOf (LastRow))
  "status line: " + (Last)
}
Step 'add a link (Invoke "Add link")' {
  Press 'Add link'
  $l = $main.FindAll($TS::Children, (New-Object System.Windows.Automation.PropertyCondition ($AE::ControlTypeProperty), ([System.Windows.Automation.ControlType]::Hyperlink)))
  "hyperlinks read back: " + (($l | ForEach-Object { "'" + $_.Current.Name + "'" }) -join ', ')
}
Step 'rename the label (Invoke "Rename label")' {
  Press 'Rename label'
  $f = Find 'Full name' ([System.Windows.Automation.ControlType]::Edit); "field named 'Full name': " + [bool]$f
}
if (-not $Quick) { Write-Output ""; Write-Output "=== the tree after all steps"; Dump $rootEl 0 5 | Select-Object -First 70 }
[UiaListen]::Stop()
O capture --source window --out "$root\$Out\data-$Rows.png" | Out-Null
Stop-Process -Id $p.Id -Force
