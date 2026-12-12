using System.Globalization;
using System.Text;
using System.Text.Json;
using OnePlatform;
using RecursiveAI.OneHtml.Selectors;
using OneRender.Interaction;
using RecursiveAI.OneHtml;


namespace OneApp.Harness;

/// <summary>
/// The harness verbs of one app. Coordinates and sizes in arguments and results are CSS pixels of the window's client area (device pixels
/// divided by the window's scale); captures are in device pixels. Every verb runs on the UI thread.
/// </summary>
internal sealed partial class Verbs
{
    public const string Instructions =
        "Drives one running OneApp window the way a person does: input goes through the window's event queue, so hover, focus, transitions and listeners run as usual. "
        + "Coordinates are CSS pixels of the window's client area. Elements are chosen with CSS selectors; 'index' picks the nth match (default 0). "
        + "Errors carry a code: invalid_argument, no_match, not_visible, obscured, no_focus, timeout, unavailable, no_window.";

    private readonly AppHost _host;

    public Verbs(AppHost host)
    {
        _host = host;
        All =
        [
            OnWindow(Query), OnWindow(PageText), Windows, OnWindow(Status), OnWindow(Accessibility),
            OnWindow(Click), OnWindow(DoubleClick), OnWindow(Hover), OnWindow(CursorVerb), OnWindow(TypeText), OnWindow(Press), OnWindow(Drag), OnWindow(DropIn), OnWindow(DragOut), OnWindow(SelectionVerb), ClipboardVerb, OnWindow(Wheel), OnWindow(Pen), OnWindow(Compose), OnWindow(Focus), OnWindow(Tap), OnWindow(Swipe), OnWindow(Pinch), OnWindow(Touchpad), OnWindow(LongPress), OnWindow(EditMenuVerb), OnWindow(SpellingVerb), OnWindow(AutofillVerb), OnWindow(AutofillFillVerb),
            OnWindow(Capture), OnWindow(ExportPdf), OnWindow(ZoomVerb), OnWindow(FindVerb), OnWindow(PrintVerb), OnWindow(ComponentState), OnWindow(MediaVerb), OnWindow(ElementVerb),
            OnWindow(LayoutVerb), OnWindow(ComputedStyleVerb), OnWindow(FontsVerb), OnWindow(AppearanceVerb), OnWindow(LayoutCheck), Reload,
            OnWindow(Wait), Resize, OnWindow(WindowStateVerb), Displays, CloseWindow, OnWindow(KeepAbove), OnWindow(GpuSimulateLoss), Quit, MenuBar, NativeDialog, PressHotkey, Notifications, OpenedUrls, SecretGet, OpenedFiles,
            UrlOpen, DocumentOpen, OnWindow(RouteVerb), LifecycleVerb, OnWindow(TaskbarVerb), PermissionVerb, AutostartVerb,
            PowerVerb, SpeechVerb, UpdateVerb, MemoryVerb,
        ];
    }

    public IReadOnlyList<Verb> All { get; }

    // ---- shared helpers -------------------------------------------------------------------------------------------------------------

    // The window the running verb acts on: the one its 'window' argument names, else the first main window. Verbs run one at a time on the UI thread.
    private AppWindow? _target;

    private AppWindow W => _target ?? _host.DefaultWindow;

    private const string WindowProp = "\"window\":{\"type\":[\"string\",\"integer\"],\"description\":\"Which window to act on: an id from 'windows', 'main' (the first main window, the default) or 'focused'. Menu popups and dialogs have ids too.\"}";

    // Adds the optional 'window' argument to a verb, and points the verb at that window while it runs.
    private Verb OnWindow(Verb verb) => verb with
    {
        InputSchema = verb.InputSchema.Replace("\"properties\":{}", "\"properties\":{" + WindowProp + "}", StringComparison.Ordinal)
            .Replace("\"properties\":{\"", "\"properties\":{" + WindowProp + ",\"", StringComparison.Ordinal),
        Run = a =>
        {
            var previous = _target;
            _target = ResolveWindow(a.WindowName());
            try
            {
                return verb.Run(a);
            }
            finally
            {
                _target = previous;
            }
        },
    };

    private AppWindow ResolveWindow(string? name)
    {
        if (name is null or "" or "main")
        {
            return _host.DefaultWindow;
        }

        if (name == "focused")
        {
            return _host.Windows.FirstOrDefault(w => !w.IsClosed && w.Window.IsFocused) ?? _host.DefaultWindow;
        }

        if (int.TryParse(name, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return _host.FindWindow(id) ?? throw new HarnessException("no_window", $"No open window has id {id}. Call 'windows' to list them.");
        }

        throw HarnessException.Invalid($"'window' must be a window id, 'main' or 'focused' (got '{name}').");
    }

    private double ViewportWidth => W.Window.Width / (double)Scale;

    private double ViewportHeight => W.Window.Height / (double)Scale;

    // The page's device pixels per CSS pixel: the display's scale, the system's text scale and the window's zoom, as the page was laid out with.
    // Where the page starts in the window (device pixels): non-zero only on a phone, whose page is laid out inside the safe area.
    private float OriginX => W.Screen.OriginX;

    private float OriginY => W.Screen.OriginY;

    private float Scale => W.Screen.Size.Scale > 0 ? W.Screen.Size.Scale : W.Window.Scale > 0 ? W.Window.Scale : 1f;

    private InteractivePage Page
    {
        get
        {
            if (W.IsClosed || _host.IsClosed)
            {
                throw new HarnessException("no_window", "The window is closed.");
            }

            if (W.Page is null)
            {
                _host.Step(0);
            }

            return W.Page ?? throw new HarnessException("unavailable", "The page is not laid out yet.");
        }
    }

    // CSSOM View: bringing an element into view is a real scroll of its containers, so the window shows it as it does after a wheel step.
    // The page's own call only moves the scroll positions; the retained display list is patched here, and the next frame draws it.
    private void ScrollIntoViewShown(Node el)
    {
        if (Page.ScrollIntoView(el))
        {
            W.Screen.NoteScrolled();
            W.Screen.Sync();
        }
    }

    // Runs the loop long enough for queued input to reach the page and for the resulting restyle to be drawn.
    private void Settle()
    {
        _host.Step(0);
        _host.Step(0);
    }

    private List<Node> FindAll(string selector)
    {
        try
        {
            return Page.Page.Document.Root.QuerySelectorAll(selector);
        }
        catch (SelectorSyntaxException ex)
        {
            throw HarnessException.Invalid($"'{selector}' is not a CSS selector this engine can parse: {ex.Message}");
        }
    }

    private Node Find(string selector, int index, out int matches)
    {
        var all = FindAll(selector);
        matches = all.Count;
        if (all.Count == 0)
        {
            throw new HarnessException("no_match", $"No element matches '{selector}'.");
        }

        if (index >= all.Count)
        {
            throw new HarnessException("no_match", $"'{selector}' matches {all.Count} element(s); index {index} is out of range.");
        }

        return all[index];
    }

    private OneRender.Layout.Rect? BoxOf(Node n)
    {
        var r = Page.Layout.GetBoundingClientRect(n);
        return r.Width > 0 && r.Height > 0 ? r : null;
    }

    private bool IsVisible(Node n)
    {
        var r = BoxOf(n);
        return r is { } b && b.X < ViewportWidth && b.Y < ViewportHeight && b.X + b.Width > 0 && b.Y + b.Height > 0;
    }

    private bool IsHittable(Node n)
    {
        if (BoxOf(n) is not { } b)
        {
            return false;
        }

        var (x, y) = AimPoint(n) ?? (b.X + (b.Width / 2), b.Y + (b.Height / 2));
        var hit = Page.ElementFromPoint(x, y);
        return !hit.IsNull && (hit == n || n.Contains(hit));
    }

    private static string Collapse(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c))
            {
                space = sb.Length > 0;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static bool IsTextControl(Node n) => n.LocalName is "input" or "textarea";

    // What a person reads in an element: a text control's value, otherwise its text with whitespace collapsed.
    private string TextOf(Node n) => IsTextControl(n) ? Page.GetValue(n) : Collapse(Page.GetTextContent(n));

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    private static string Describe(Node n) =>
        n.LocalName + (n.Id.Length > 0 ? "#" + n.Id : string.Empty) + (n.ClassName.Length > 0 ? "." + string.Join('.', n.ClassName.Split(' ', StringSplitOptions.RemoveEmptyEntries)) : string.Empty);

    private void WriteElement(Utf8JsonWriter w, Node n, bool full)
    {
        var page = Page;
        w.WriteStartObject();
        w.WriteString("tag", n.LocalName);
        w.WriteString("id", n.Id);
        w.WriteStartArray("classes");
        foreach (var c in n.ClassName.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            w.WriteStringValue(c);
        }

        w.WriteEndArray();
        w.WriteString("text", Clip(TextOf(n), full ? 2000 : 200));
        if (full)
        {
            w.WriteStartObject("attributes");
            foreach (var a in n.Attributes)
            {
                w.WriteString(a.QualifiedName, Clip(a.Value.ToString(), 500));
            }

            w.WriteEndObject();
        }

        if (BoxOf(n) is { } b)
        {
            w.WriteStartObject("bounds");
            w.WriteNumber("x", Math.Round(b.X, 2));
            w.WriteNumber("y", Math.Round(b.Y, 2));
            w.WriteNumber("width", Math.Round(b.Width, 2));
            w.WriteNumber("height", Math.Round(b.Height, 2));
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("bounds");
        }

        w.WriteBoolean("visible", IsVisible(n));
        w.WriteBoolean("hittable", IsHittable(n));
        w.WriteBoolean("focused", page.FocusedElement == n);
        w.WriteBoolean("hovered", page.HoveredElement == n);
        w.WriteBoolean("active", page.ActiveElement == n);
        w.WriteBoolean("disabled", n.HasAttribute("disabled"));
        if (IsTextControl(n))
        {
            w.WriteString("value", page.GetValue(n));
        }
        else if (n.LocalName == "select")
        {
            // The position of the chosen option (-1 for none), since a select has no text value of its own to show.
            w.WriteNumber("selectedIndex", page.GetSelectedIndex(n));
        }

        if (n.LocalName == "input" && n.GetAttribute("type") is "checkbox" or "radio")
        {
            w.WriteBoolean("checked", page.IsChecked(n));
        }

        w.WriteEndObject();
    }

    // ---- schema helpers -------------------------------------------------------------------------------------------------------------

    private static string Schema(string properties, string required = "") =>
        "{\"type\":\"object\",\"properties\":{" + properties + "}" + (required.Length > 0 ? ",\"required\":[" + required + "]" : string.Empty) + ",\"additionalProperties\":false}";

    private static string Prop(string name, string type, string description, string extra = "") =>
        $"\"{name}\":{{\"type\":\"{type}\",\"description\":\"{description}\"{extra}}}";

    private static string Props(params string[] props) => string.Join(',', props);

    private const string SelectorProp = "\"selector\":{\"type\":\"string\",\"description\":\"CSS selector of the element.\"}";
    private const string IndexProp = "\"index\":{\"type\":\"integer\",\"minimum\":0,\"description\":\"Which match to use when the selector matches several (default 0).\"}";

    private static string OneOf(string name, string description, params string[] values) =>
        $"\"{name}\":{{\"type\":\"string\",\"description\":\"{description}\",\"enum\":[{string.Join(',', values.Select(v => "\"" + v + "\""))}]}}";
}
