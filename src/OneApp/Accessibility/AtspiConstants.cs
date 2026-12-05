namespace OneApp.Accessibility;

// Numbers and names from the AT-SPI2 specification: the Role and StateType enumerations, and the interface and signal names.
internal static class Atspi
{
    public const string RootPath = "/org/a11y/atspi/accessible/root";
    public const string PathPrefix = "/org/a11y/atspi/accessible/";
    public const string NullPath = "/org/a11y/atspi/null";

    public const string IAccessible = "org.a11y.atspi.Accessible";
    public const string IApplication = "org.a11y.atspi.Application";
    public const string IComponent = "org.a11y.atspi.Component";
    public const string ICache = "org.a11y.atspi.Cache";
    public const string CachePath = "/org/a11y/atspi/cache";
    public const string IAction = "org.a11y.atspi.Action";
    public const string IText = "org.a11y.atspi.Text";
    public const string IEditableText = "org.a11y.atspi.EditableText";
    public const string IValue = "org.a11y.atspi.Value";
    public const string ISelection = "org.a11y.atspi.Selection";
    public const string ITable = "org.a11y.atspi.Table";
    public const string ITableCell = "org.a11y.atspi.TableCell";
    public const string IHypertext = "org.a11y.atspi.Hypertext";
    public const string IHyperlink = "org.a11y.atspi.Hyperlink";
    public const string IImage = "org.a11y.atspi.Image";
    public const string IEventObject = "org.a11y.atspi.Event.Object";
    public const string IEventWindow = "org.a11y.atspi.Event.Window";
    public const string IEventFocus = "org.a11y.atspi.Event.Focus";

    // Relation types (RelationType).
    public const uint LabelFor = 1, LabelledBy = 2, ControllerFor = 3, ControlledBy = 4, FlowsTo = 10, FlowsFrom = 11, DescriptionFor = 17,
        DescribedBy = 18, Details = 19, DetailsFor = 20, ErrorMessage = 21, ErrorFor = 22;

    // Roles.
    public const uint Alert = 2, CheckBox = 7, CheckMenuItem = 8, ColumnHeader = 10, ComboBox = 11, Dialog = 16, Frame = 23, Image = 27, Label = 29,
        List = 31, ListItem = 32, Menu = 33, MenuBar = 34, MenuItem = 35, PageTab = 37, PageTabList = 38, Panel = 39, PasswordText = 40,
        PopupMenu = 41, ProgressBar = 42, PushButton = 43, RadioButton = 44, RadioMenuItem = 45, RowHeader = 47, ScrollBar = 48, Separator = 50, Slider = 51,
        SpinButton = 52, StatusBar = 54, Table = 55, TableCell = 56, TableColumnHeader = 57, TableRowHeader = 58, ToggleButton = 62, ToolBar = 63,
        ToolTip = 64, Tree = 65, Unknown = 67, Window = 69, Header = 71, Footer = 72, Paragraph = 73, Application = 75, Entry = 79, Caption = 81,
        DocumentFrame = 82, Heading = 83, Section = 85, Form = 87, Link = 88, TableRow = 90, TreeItem = 91, DocumentWeb = 95, ListBox = 98,
        Grouping = 99, Notification = 101, LevelBar = 103, BlockQuote = 105, Article = 109, Landmark = 110, Log = 111, Marquee = 112, Timer = 115,
        Static = 116, DescriptionList = 121, DescriptionTerm = 122, DescriptionValue = 123, Mark = 127;

    // States (StateType).
    public const int Active = 1, Busy = 3, Checked = 4, Collapsed = 5, Editable = 7, Enabled = 8, Expandable = 9, Expanded = 10, Focusable = 11,
        Focused = 12, Horizontal = 14, Modal = 16, MultiLine = 17, MultiSelectable = 18, Pressed = 20, Resizable = 21, Selectable = 22, Selected = 23,
        Sensitive = 24, Showing = 25, SingleLine = 26, Vertical = 29, Visible = 30, Indeterminate = 32, Required = 33, InvalidEntry = 36,
        SelectableText = 38, Checkable = 41, HasPopup = 42, ReadOnly = 43;

    private static readonly string[] StateNames =
    [
        "invalid", "active", "armed", "busy", "checked", "collapsed", "defunct", "editable", "enabled", "expandable", "expanded", "focusable",
        "focused", "has-tooltip", "horizontal", "iconified", "modal", "multi-line", "multiselectable", "opaque", "pressed", "resizable",
        "selectable", "selected", "sensitive", "showing", "single-line", "stale", "transient", "vertical", "visible", "manages-descendants",
        "indeterminate", "required", "truncated", "animated", "invalid-entry", "supports-autocompletion", "selectable-text", "is-default",
        "visited", "checkable", "has-popup", "read-only",
    ];

    /// <summary>The name a state goes by in <c>StateChanged</c> events.</summary>
    public static string StateName(int state) => (uint)state < StateNames.Length ? StateNames[state] : "invalid";

    public static ulong Bit(int state) => 1UL << state;
}
