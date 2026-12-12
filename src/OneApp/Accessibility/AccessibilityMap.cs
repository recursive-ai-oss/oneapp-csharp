using OnePlatform.Accessibility;

namespace OneApp.Accessibility;

/// <summary>Turns one node of the picture of a page into the platform-neutral <see cref="AccessibleNode"/> a window's provider hands out.</summary>
internal static class AccessibilityMap
{
    // A platform client finds a table's row by its position among the table's children (a grid pattern's row 5 is the fifth child), so a caption, which the
    // page lists first, is offered after the rows: the rows then stand where their numbers say, and the caption's text is the table's name anyway.
    internal static bool CaptionFirst(AtspiNode n) => n.Role == Atspi.Table && n.ChildCount > 1 && n.ChildAt(0) is { Role: Atspi.Caption };

    /// <summary>The place in the picture's list of the child a client counts at <paramref name="at"/>.</summary>
    internal static int PictureIndex(AtspiNode n, int at) => CaptionFirst(n) ? (at == n.ChildCount - 1 ? 0 : at + 1) : at;

    /// <summary>The place a client counts for the child at <paramref name="picture"/> in the picture's list.</summary>
    internal static int ClientIndex(AtspiNode n, int picture) => CaptionFirst(n) ? (picture == 0 ? n.ChildCount - 1 : picture - 1) : picture;

    /// <summary>The ids of a node's children as a view over the picture's own list, so describing a table does not copy a list of its rows or make them all.</summary>
    private sealed class ChildIds(AtspiNode parent) : IReadOnlyList<int>
    {
        public int this[int index] => parent.ChildAt(PictureIndex(parent, index))?.Id ?? throw new ArgumentOutOfRangeException(nameof(index));

        public int Count => parent.ChildCount;

        public IEnumerator<int> GetEnumerator()
        {
            for (var i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static AccessibleNode ToNode(AtspiNode n)
    {
        var role = RoleOf(n);
        var hasRange = (n.Interfaces & AtspiInterfaces.Value) != 0;
        var isCell = role is AccessibleRole.Cell or AccessibleRole.ColumnHeader or AccessibleRole.RowHeader;
        return new AccessibleNode
        {
            Id = n.Id,
            ParentId = n.Parent is { IsFrame: false, IsApplication: false } p ? p.Id : 0,
            Role = role,
            Name = n.Name.Length > 0 ? n.Name : null,
            Description = n.Description.Length > 0 ? n.Description : null,
            Placeholder = n.Placeholder.Length > 0 ? n.Placeholder : null,
            Value = n.FieldValue.Length > 0 ? n.FieldValue : null,
            NumberValue = hasRange ? n.ValueNow : double.NaN,
            Minimum = n.ValueMin,
            Maximum = n.ValueMax,
            States = StatesOf(n),
            Actions = ActionsOf(n),
            Bounds = new AccessibleRect(n.Box.X, n.Box.Y, n.Box.W, n.Box.H),
            Children = new ChildIds(n),
            RowCount = n.TreeRowCount > 0 && role == AccessibleRole.Table ? n.TreeRowCount : -1,
            ColumnCount = n.TreeColumnCount > 0 && role == AccessibleRole.Table ? n.TreeColumnCount : -1,
            RowIndex = n.TreeRowIndex > 0 && (isCell || role == AccessibleRole.Row) ? n.TreeRowIndex - 1 : -1,
            ColumnIndex = n.TreeColumnIndex > 0 && isCell ? n.TreeColumnIndex - 1 : -1,
            RowSpan = isCell ? Math.Max(1, n.RawRowSpan) : 1,
            ColumnSpan = isCell ? Math.Max(1, n.RawColumnSpan) : 1,
            Level = n.Level,
            Live = LiveOf(n),
            Text = (n.IsTextControl || n.IsEditingHost) ? AtspiBridge.TextOf(n) : null,
            SelectionStart = (n.IsTextControl || n.IsEditingHost) ? n.SelectionStart : 0,
            SelectionEnd = (n.IsTextControl || n.IsEditingHost) ? n.SelectionEnd : 0,
        };
    }

    // What the page's tree says about a live region, stated outright so a platform client never has to guess it from the role: the snapshot's
    // Live already folds in aria-live and the implied settings of alert, status and log. A node with a live role that aria-live="off" switched off
    // is Off; anything else not live leaves the choice to the role.
    internal static AccessibleLive LiveOf(AtspiNode n) => n.Live switch
    {
        2 => AccessibleLive.Assertive,
        1 => AccessibleLive.Polite,
        _ => n.AriaRole is "alert" or "status" ? AccessibleLive.Off : AccessibleLive.Default,
    };

    public static AccessibleStates StatesOf(AtspiNode n)
    {
        var s = AccessibleStates.None;
        Set(ref s, n, Atspi.Focusable, AccessibleStates.Focusable);
        Set(ref s, n, Atspi.Focused, AccessibleStates.Focused);
        Set(ref s, n, Atspi.Selected, AccessibleStates.Selected);
        Set(ref s, n, Atspi.Selectable, AccessibleStates.Selectable);
        Set(ref s, n, Atspi.Checked, AccessibleStates.Checked);
        Set(ref s, n, Atspi.Indeterminate, AccessibleStates.Mixed);
        Set(ref s, n, Atspi.Expandable, AccessibleStates.Expandable);
        Set(ref s, n, Atspi.Expanded, AccessibleStates.Expanded);
        Set(ref s, n, Atspi.ReadOnly, AccessibleStates.ReadOnly);
        Set(ref s, n, Atspi.Required, AccessibleStates.Required);
        Set(ref s, n, Atspi.InvalidEntry, AccessibleStates.Invalid);
        Set(ref s, n, Atspi.Busy, AccessibleStates.Busy);
        Set(ref s, n, Atspi.MultiLine, AccessibleStates.Multiline);
        Set(ref s, n, Atspi.Modal, AccessibleStates.Modal);
        if (!n.Has(Atspi.Enabled))
        {
            s |= AccessibleStates.Disabled;
        }

        if (n.Role == Atspi.PasswordText)
        {
            s |= AccessibleStates.Password;
        }

        // A pressed toggle button is a check in the platform's terms.
        if (n.Has(Atspi.Pressed))
        {
            s |= AccessibleStates.Checked;
        }

        if (n.Role == Atspi.Static)
        {
            s &= ~AccessibleStates.Multiline;
        }

        return s;
    }

    public static AccessibleActions ActionsOf(AtspiNode n)
    {
        var a = AccessibleActions.None;
        if ((n.Interfaces & AtspiInterfaces.Action) != 0)
        {
            a |= AccessibleActions.Press;
        }

        if (n.Has(Atspi.Focusable) && n.Has(Atspi.Enabled))
        {
            a |= AccessibleActions.Focus;
        }

        if ((n.Interfaces & AtspiInterfaces.Value) != 0 && n.AriaRole is "slider" or "spinbutton")
        {
            a |= AccessibleActions.Increment | AccessibleActions.Decrement;
        }

        if ((n.Interfaces & AtspiInterfaces.EditableText) != 0)
        {
            a |= AccessibleActions.SetValue;
        }

        if ((n.IsTextControl || n.IsEditingHost))
        {
            a |= AccessibleActions.SetSelection;
        }

        if (n.Has(Atspi.Expandable) && (n.Interfaces & AtspiInterfaces.Action) != 0)
        {
            a |= n.Has(Atspi.Expanded) ? AccessibleActions.Collapse : AccessibleActions.Expand;
        }

        return a;
    }

    // WAI-ARIA roles to the platform-neutral roles, following the same Core-AAM tables as the AT-SPI mapping.
    public static AccessibleRole RoleOf(AtspiNode n)
    {
        var multiline = n.Has(Atspi.MultiLine);
        // A contenteditable host with no role of its own is a text area to a screen reader on every system (AXTextArea, a UIA Edit with the text
        // patterns, ROLE_TEXT-style editable text): it has a caret, a selection and editable text, which a generic group does not tell. An author's
        // own role (a textbox, a combobox, a heading) still wins.
        if (n.IsEditingHost && n.AriaRole is "" or "generic" or "none" or "presentation" or "group" or "paragraph" or "StaticText")
        {
            return AccessibleRole.TextArea;
        }

        return n.AriaRole switch
        {
            "button" => n.Role == Atspi.ToggleButton ? AccessibleRole.ToggleButton : n.Has(Atspi.HasPopup) ? AccessibleRole.MenuButton : AccessibleRole.Button,
            "link" => AccessibleRole.Link,
            "heading" => AccessibleRole.Heading,
            "textbox" => multiline ? AccessibleRole.TextArea : AccessibleRole.TextField,
            "searchbox" => AccessibleRole.SearchField,
            "checkbox" => AccessibleRole.CheckBox,
            "switch" => AccessibleRole.Switch,
            "radio" => AccessibleRole.RadioButton,
            "radiogroup" => AccessibleRole.RadioGroup,
            "combobox" => AccessibleRole.ComboBox,
            "listbox" => AccessibleRole.ListBox,
            "option" => AccessibleRole.Option,
            "list" => AccessibleRole.List,
            "listitem" => AccessibleRole.ListItem,
            "img" or "image" or "graphics-symbol" => AccessibleRole.Image,
            "paragraph" => AccessibleRole.Paragraph,
            "StaticText" => AccessibleRole.StaticText,
            "document" => AccessibleRole.Document,
            "article" => AccessibleRole.Article,
            "main" => AccessibleRole.Main,
            "banner" => AccessibleRole.Banner,
            "navigation" => AccessibleRole.Navigation,
            "complementary" => AccessibleRole.Complementary,
            "contentinfo" => AccessibleRole.ContentInfo,
            "region" => AccessibleRole.Region,
            "search" => AccessibleRole.Search,
            "form" => AccessibleRole.Form,
            "separator" => AccessibleRole.Separator,
            "slider" => AccessibleRole.Slider,
            "spinbutton" => AccessibleRole.SpinButton,
            "progressbar" => AccessibleRole.ProgressBar,
            "meter" => AccessibleRole.Meter,
            "scrollbar" => AccessibleRole.ScrollBar,
            "tab" => AccessibleRole.Tab,
            "tablist" => AccessibleRole.TabList,
            "tabpanel" => AccessibleRole.TabPanel,
            "table" or "grid" or "treegrid" => AccessibleRole.Table,
            "row" => AccessibleRole.Row,
            "cell" or "gridcell" => AccessibleRole.Cell,
            "columnheader" => AccessibleRole.ColumnHeader,
            "rowheader" => AccessibleRole.RowHeader,
            "menu" => AccessibleRole.Menu,
            "menubar" => AccessibleRole.MenuBar,
            "menuitem" => AccessibleRole.MenuItem,
            "menuitemcheckbox" => AccessibleRole.MenuItemCheckBox,
            "menuitemradio" => AccessibleRole.MenuItemRadio,
            "toolbar" => AccessibleRole.Toolbar,
            "tooltip" => AccessibleRole.Tooltip,
            "tree" => AccessibleRole.Tree,
            "treeitem" => AccessibleRole.TreeItem,
            "dialog" => AccessibleRole.Dialog,
            "alertdialog" => AccessibleRole.AlertDialog,
            "alert" => AccessibleRole.Alert,
            "status" => AccessibleRole.Status,
            "group" or "figure" => AccessibleRole.Group,
            // A live region that has no role of its own (a div with aria-live, role log) is still a node of its own: a bare generic one is
            // left out of the control tree by the platform bridges, and its change events would have nowhere to land.
            _ => n.Live > 0 ? AccessibleRole.Group : AccessibleRole.Generic,
        };
    }

    private static void Set(ref AccessibleStates s, AtspiNode n, int atspiState, AccessibleStates flag)
    {
        if (n.Has(atspiState))
        {
            s |= flag;
        }
    }
}
