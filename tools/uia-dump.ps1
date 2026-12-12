<#
.SYNOPSIS
  Prints the UI Automation tree of a running window with the properties a screen reader reads.
.DESCRIPTION
  uia-dump.ps1 -ProcessId PID [-Depth 12]
  One line per element of the raw view: control type, name, then the properties that are set (localized control type, help text, heading
  level, landmark type, required, password, disabled, focusable, item status, value, toggle state and the patterns offered).
  Windows PowerShell 5.1 or later. It asks UI Automation's own client API (IUIAutomation), so properties newer than .NET's wrapper are shown.
#>
param([Parameter(Mandatory)][int]$ProcessId, [int]$Depth = 12)

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class UiaDump
{
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")]
    class CUIAutomation { }

    // Only the methods used are named; the others hold their place in the table.
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
    interface IUIAutomation
    {
        void CompareElements();
        void CompareRuntimeIds();
        void GetRootElement();
        [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
        void ElementFromPoint();
        void GetFocusedElement();
        void GetRootElementBuildCache();
        void ElementFromHandleBuildCache();
        void ElementFromPointBuildCache();
        void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        void ControlViewWalker();
        void ContentViewWalker();
        void RawViewWalker();
        void RawViewCondition();
        void ControlViewCondition();
        void ContentViewCondition();
        void CreateCacheRequest();
        [PreserveSig] int CreateTrueCondition([MarshalAs(UnmanagedType.IUnknown)] out object condition);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
    interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId();
        void FindFirst();
        [PreserveSig] int FindAll(int scope, [MarshalAs(UnmanagedType.IUnknown)] object condition, out IUIAutomationElementArray found);
        void FindFirstBuildCache();
        void FindAllBuildCache();
        void BuildUpdatedCache();
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, [MarshalAs(UnmanagedType.Struct)] out object value);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("14314595-b4bc-4055-95f2-58f2e42c9855")]
    interface IUIAutomationElementArray
    {
        [PreserveSig] int get_Length(out int length);
        [PreserveSig] int GetElement(int index, out IUIAutomationElement element);
    }

    static readonly string[] Types =
    {
        "Button", "Calendar", "CheckBox", "ComboBox", "Edit", "Hyperlink", "Image", "ListItem", "List", "Menu", "MenuBar", "MenuItem",
        "ProgressBar", "RadioButton", "ScrollBar", "Slider", "Spinner", "StatusBar", "Tab", "TabItem", "Text", "ToolBar", "ToolTip", "Tree",
        "TreeItem", "Custom", "Group", "Thumb", "DataGrid", "DataItem", "Document", "SplitButton", "Window", "Pane", "Header", "HeaderItem",
        "Table", "TitleBar", "Separator",
    };

    static readonly string[] Landmarks = { "Custom", "Form", "Main", "Navigation", "Search" };

    static object Get(IUIAutomationElement e, int id)
    {
        object v;
        if (e.GetCurrentPropertyValue(id, out v) != 0) { return null; }
        // A property the provider does not have comes back as UI Automation's own "not supported" object, which is a COM pointer.
        if (v == null || v is string || v is bool || v is int || v is double || v is float) { return v; }
        return null;
    }

    static string Text(IUIAutomationElement e, int id) { var v = Get(e, id) as string; return string.IsNullOrEmpty(v) ? null : v; }

    static bool Flag(IUIAutomationElement e, int id) { var v = Get(e, id); return v is bool && (bool)v; }

    public static string Dump(int processId, int maxDepth)
    {
        var hwnd = System.Diagnostics.Process.GetProcessById(processId).MainWindowHandle;
        var uia = (IUIAutomation)new CUIAutomation();
        IUIAutomationElement root;
        if (uia.ElementFromHandle(hwnd, out root) != 0) { throw new InvalidOperationException("no UI Automation element for the window"); }
        object cond;
        uia.CreateTrueCondition(out cond);
        var sb = new StringBuilder();
        Walk(root, cond, 0, maxDepth, sb);
        return sb.ToString();
    }

    static void Walk(IUIAutomationElement e, object cond, int depth, int maxDepth, StringBuilder sb)
    {
        var ct = Get(e, 30003) is int ? (int)Get(e, 30003) - 50000 : -1;
        sb.Append(' ', depth * 2).Append(ct >= 0 && ct < Types.Length ? Types[ct] : "?" + ct).Append(" '").Append(Get(e, 30005) as string ?? "").Append("' ");
        var lct = Text(e, 30004); if (lct != null) { sb.Append(" lct=").Append(lct); }
        var help = Text(e, 30013); if (help != null) { sb.Append(" help=").Append(help); }
        var full = Text(e, 30159); if (full != null) { sb.Append(" fullDescription=").Append(full); }
        var hl = Get(e, 30173); if (hl is int && (int)hl > 80050) { sb.Append(" headingLevel=").Append((int)hl - 80050); }
        var lm = Get(e, 30157); if (lm is int && (int)lm != 0) { sb.Append(" landmark=").Append((int)lm >= 80000 && (int)lm - 80000 < Landmarks.Length ? Landmarks[(int)lm - 80000] : lm.ToString()); }
        var lln = Text(e, 30158); if (lln != null) { sb.Append(" landmarkName=").Append(lln); }
        var live = Get(e, 30135); if (live is int && (int)live != 0) { sb.Append(" live=").Append((int)live); }
        if (Flag(e, 30025)) { sb.Append(" required"); }
        if (Flag(e, 30019)) { sb.Append(" password"); }
        var enabled = Get(e, 30010); if (enabled is bool && !(bool)enabled) { sb.Append(" disabled"); }
        if (Flag(e, 30009)) { sb.Append(" focusable"); }
        if (Flag(e, 30008)) { sb.Append(" focused"); }
        var status = Text(e, 30026); if (status != null) { sb.Append(" itemStatus=").Append(status); }
        if (Flag(e, 30043)) { sb.Append(" value='").Append(Get(e, 30045) as string).Append("'"); if (Flag(e, 30046)) { sb.Append(" readonly"); } }
        if (Flag(e, 30041)) { sb.Append(" toggle=").Append(Get(e, 30086)); }
        if (Flag(e, 30028)) { sb.Append(" expand=").Append(Get(e, 30070)); }
        if (Flag(e, 30036)) { sb.Append(" selected=").Append(Get(e, 30079)); }
        var pats = new List<string>();
        if (Flag(e, 30031)) { pats.Add("Invoke"); }
        if (Flag(e, 30043)) { pats.Add("Value"); }
        if (Flag(e, 30033)) { pats.Add("RangeValue"); }
        if (Flag(e, 30041)) { pats.Add("Toggle"); }
        if (Flag(e, 30028)) { pats.Add("ExpandCollapse"); }
        if (Flag(e, 30036)) { pats.Add("SelectionItem"); }
        if (Flag(e, 30040)) { pats.Add("Text"); }
        if (pats.Count > 0) { sb.Append(" [").Append(string.Join(",", pats.ToArray())).Append("]"); }
        sb.AppendLine();
        if (depth >= maxDepth) { return; }
        IUIAutomationElementArray kids;
        if (e.FindAll(2, cond, out kids) != 0 || kids == null) { return; }
        int n; kids.get_Length(out n);
        for (var i = 0; i < n; i++)
        {
            IUIAutomationElement k;
            if (kids.GetElement(i, out k) == 0) { Walk(k, cond, depth + 1, maxDepth, sb); }
        }
    }
}
'@

[UiaDump]::Dump($ProcessId, $Depth)
