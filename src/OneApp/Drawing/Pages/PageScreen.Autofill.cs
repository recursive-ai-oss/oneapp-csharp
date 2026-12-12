using OnePlatform;
using OnePlatform.Accessibility;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

// What the page tells the system's autofill and password manager: the fields of the form the person is in, as the HTML living standard defines
// them (the autocomplete attribute, 4.10.18.7), with the password and username roles worked out the way browsers work them out when the page
// names none. The window passes the list on and brings the system's fills back through AutofillFillField.
internal sealed partial class PageScreen
{
    private readonly Dictionary<ulong, int> _autofillIds = [];
    private readonly List<MutableNode> _autofillNodes = [];
    private ulong _autofillScope;
    private AutofillHint _autofillFocusedHint;
    private ulong _autofillSuppressed;

    /// <summary>Raised when the form the autofill session is about is submitted (the <c>submit</c> event reached the window, cancelled or not).</summary>
    internal event Action? AutofillSubmitted;

    /// <summary>The hint of the field that has focus, for the system keyboard's own suggestions; none when no field in a form does.</summary>
    internal AutofillHint AutofillFocusedHint => _autofillFocusedHint;

    // The window's submit listener: a page that handles the submission itself and cancels the event (a single-page login) still logged in, so the
    // system may still offer to remember it.
    private void WatchAutofill(InteractivePage page) =>
        page.Events.AddEventListener(EventTarget.Window, "submit", e =>
        {
            if (_autofillScope != 0 && e.Target.IsElement && FormKey(page, e.Target.Node) is var key && key == _autofillScope)
            {
                _autofillSuppressed = page.FocusedElement.IsNull ? 0 : page.MutableNodeOf(page.FocusedElement).Key;
                AutofillSubmitted?.Invoke();
            }
        });

    /// <summary>Forgets the session: the page was replaced or the focus left the form.</summary>
    internal void ResetAutofill()
    {
        _autofillScope = 0;
        _autofillFocusedHint = AutofillHint.None;
        _autofillSuppressed = 0;
    }

    /// <summary>
    /// The fields to describe to the system, or null when the person is not in a form. A form stays described while focus moves between its controls
    /// (its submit button included), so the system knows which form a submission belongs to.
    /// </summary>
    internal (IReadOnlyList<AutofillField> Fields, int FocusedId, ulong Form)? DescribeAutofill()
    {
        if (Interactive is not { } p)
        {
            return null;
        }

        var focused = p.FocusedElement;
        var focusedControl = !focused.IsNull && IsAutofillControl(focused);
        ulong scope;
        if (focusedControl)
        {
            scope = FormKey(p, focused);
        }
        else if (_autofillScope != 0 && !focused.IsNull && FormKey(p, focused) == _autofillScope && InsideForm(focused))
        {
            scope = _autofillScope;
        }
        else
        {
            ResetAutofill();
            return null;
        }

        var focusedKey = focused.IsNull ? 0 : p.MutableNodeOf(focused).Key;
        if (_autofillSuppressed != 0 && focusedKey == _autofillSuppressed && scope == _autofillScope)
        {
            // The form was just submitted and the focus has not moved: the session ended, and starts again only when the person goes to another field.
            return null;
        }

        _autofillSuppressed = 0;
        _autofillScope = scope;
        var controls = ControlsOf(p, scope);
        var passwords = controls.Count(n => TypeOf(p, n) == "password");
        var fields = new List<AutofillField>(controls.Count);
        var focusedId = 0;
        for (var i = 0; i < controls.Count && fields.Count < 500; i++)
        {
            var n = controls[i];
            var id = IdOf(p.MutableNodeOf(n));
            var field = FieldOf(p, n, id, i + 1 < controls.Count ? controls[i + 1] : default, passwords);
            fields.Add(field);
            if (focusedControl && n.Equals(focused))
            {
                focusedId = id;
                _autofillFocusedHint = field.Hint;
            }
        }

        if (!focusedControl)
        {
            _autofillFocusedHint = AutofillHint.None;
        }

        return (fields, focusedId, scope);
    }

    /// <summary>
    /// Gives a field the text the system filled in, as a person's edit: the value is set, then <c>input</c> and <c>change</c> run so the page's
    /// listeners see it as they see typing. Fields the page has disabled or made read-only are left alone.
    /// </summary>
    internal void AutofillFillField(int id, string text)
    {
        if (Interactive is not { } page || (uint)(id - 1) >= (uint)_autofillNodes.Count)
        {
            return;
        }

        var handle = _autofillNodes[id - 1];
        Complete(page, p =>
        {
            if (handle.IsNull || !handle.IsConnected || p.NodeOf(handle) is not { IsNull: false } field || !IsAutofillControl(field)
                || field.HasAttribute("disabled") || field.HasAttribute("readonly") || KindOf(p, field) is not (AutofillFieldKind.Text or AutofillFieldKind.Date))
            {
                return InputOutcome.None;
            }

            var outcome = p.SetValue(field, text);
            var target = EventTarget.Of(field);
            p.Events.Dispatch(new InputEvent("input", true, false) { }, target);
            p.Events.Dispatch(new DomEvent("change", true, false), target);
            return outcome | InputOutcome.EditChanged;
        });
    }

    /// <summary>The element a described field's id stands for, or the null node when the id is unknown or the element is gone.</summary>
    internal Node AutofillNodeOf(int id)
    {
        if (Interactive is not { } page || (uint)(id - 1) >= (uint)_autofillNodes.Count)
        {
            return default;
        }

        var handle = _autofillNodes[id - 1];
        return handle.IsNull || !handle.IsConnected ? default : page.NodeOf(handle);
    }

    private int IdOf(MutableNode node)
    {
        if (_autofillIds.TryGetValue(node.Key, out var known))
        {
            return known;
        }

        _autofillNodes.Add(node);
        return _autofillIds[node.Key] = _autofillNodes.Count;
    }

    private static bool InsideForm(Node n)
    {
        for (var a = n; !a.IsNull; a = a.Parent)
        {
            if (a.IsElement && a.LocalName == "form")
            {
                return true;
            }
        }

        return false;
    }

    // The form a control belongs to (the form attribute names one by id, else the nearest ancestor form); controls with none share the document's.
    private static Node FormOf(InteractivePage p, Node control)
    {
        if (control.IsElement && control.GetAttribute("form") is { Length: > 0 } id)
        {
            var named = p.FindElement(id);
            return named.IsElement && named.LocalName == "form" ? named : default;
        }

        for (var a = control.Parent; !a.IsNull; a = a.Parent)
        {
            if (a.IsElement && a.LocalName == "form")
            {
                return a;
            }
        }

        return default;
    }

    private static ulong FormKey(InteractivePage p, Node n)
    {
        var form = FormOf(p, n);
        if (form.IsNull && n.IsElement && n.LocalName == "form")
        {
            form = n;
        }

        return form.IsNull ? 1 : p.MutableNodeOf(form).Key;
    }

    private static bool IsAutofillControl(Node n) => n.IsElement && n.LocalName is "input" or "textarea" or "select" && !SkippedType(n);

    private static bool SkippedType(Node n) =>
        n.LocalName == "input" && (n.GetAttribute("type")?.Trim().ToLowerInvariant() ?? "text") is "hidden" or "button" or "submit" or "reset" or "image" or "file" or "color" or "range";

    private static string TypeOf(InteractivePage p, Node n) =>
        n.LocalName == "input" ? n.GetAttribute("type")?.Trim().ToLowerInvariant() is { Length: > 0 } t ? t : "text" : n.LocalName;

    private static AutofillFieldKind KindOf(InteractivePage p, Node n) => TypeOf(p, n) switch
    {
        "checkbox" or "radio" => AutofillFieldKind.Toggle,
        "select" => AutofillFieldKind.List,
        "date" or "datetime-local" or "month" or "week" or "time" => AutofillFieldKind.Date,
        _ => AutofillFieldKind.Text,
    };

    // What a search of the whole document finds, kept while the document stays as it is: the form controls the system could fill, and each label's
    // text by the control it names. Describing the form runs after every change a person makes, and on a page of tens of thousands of elements
    // two document-wide searches per keystroke cost more than the keystroke. Typing changes a control's value, which is page state and not
    // the document, so the same lists answer for as long as the page, its document and the document's version are the same.
    private InteractivePage? _autofillCachePage;
    private Document? _autofillCacheDocument;
    private long _autofillCacheVersion = -1;
    private List<Node> _autofillControlCache = [];
    private Dictionary<string, string> _autofillLabelCache = [];

    /// <summary>How many times the document was searched for the autofill lists, for tests.</summary>
    internal int AutofillSearches { get; private set; }

    private void RefreshAutofillCache(InteractivePage p)
    {
        var version = p.MutableDocument?.Version ?? -1;
        var document = p.Page.Document;
        if (ReferenceEquals(p, _autofillCachePage) && ReferenceEquals(document, _autofillCacheDocument) && version >= 0 && version == _autofillCacheVersion)
        {
            return;
        }

        AutofillSearches++;
        _autofillCachePage = p;
        _autofillCacheDocument = document;
        _autofillCacheVersion = version;
        var controls = new List<Node>();
        foreach (var n in p.Page.Document.Root.QuerySelectorAll("input,textarea,select"))
        {
            if (IsAutofillControl(n) && !n.HasAttribute("disabled"))
            {
                controls.Add(n);
            }
        }

        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var l in p.Page.Document.Root.QuerySelectorAll("label"))
        {
            // The first label for a control that says something names it.
            if (l.GetAttribute("for") is { Length: > 0 } target && !labels.ContainsKey(target) && p.GetTextContent(l).Trim() is { Length: > 0 } text)
            {
                labels[target] = text;
            }
        }

        _autofillControlCache = controls;
        _autofillLabelCache = labels;
    }

    private List<Node> ControlsOf(InteractivePage p, ulong scope)
    {
        RefreshAutofillCache(p);
        var all = new List<Node>();
        foreach (var n in _autofillControlCache)
        {
            if (FormKey(p, n) == scope)
            {
                all.Add(n);
            }
        }

        return all;
    }

    private AutofillField FieldOf(InteractivePage p, Node n, int id, Node next, int passwords)
    {
        var type = TypeOf(p, n);
        var secret = type == "password";
        var hint = HintOf(p, n, type, next, passwords);
        var r = p.Layout.GetBoundingClientRect(n);
        var s = _scale > 0 ? _scale : 1;
        var bounds = new AccessibleRect((float)(r.X * s) + OriginX, (float)(r.Y * s) + OriginY, (float)Math.Max(0, r.Width * s), (float)Math.Max(0, r.Height * s));
        var kind = KindOf(p, n);
        return new AutofillField
        {
            Id = id,
            Kind = kind,
            Hint = hint,
            Bounds = bounds,
            Value = kind is AutofillFieldKind.Text or AutofillFieldKind.Date ? p.GetValue(n) : null,
            Label = LabelOf(p, n),
            IsSecret = secret,
            IsVisible = bounds.Width > 0 && bounds.Height > 0,
        };
    }

    // The autocomplete attribute when it says something; otherwise what a browser would infer: a password field is the current password (a new one
    // when the form asks twice), the text field before it is the username, an email or tel input is that.
    private static AutofillHint HintOf(InteractivePage p, Node n, string type, Node next, int passwords)
    {
        var token = AutofillToken.Parse(n.GetAttribute("autocomplete"));
        if (token.IsValid && token.Hint != AutofillHint.None)
        {
            // autocomplete="off" does not keep a password manager out of a password field: browsers ignore it there, and so does this.
            if (token.Hint != AutofillHint.Off || type != "password")
            {
                return token.Hint;
            }
        }

        if (type == "password")
        {
            return passwords >= 2 ? AutofillHint.NewPassword : AutofillHint.CurrentPassword;
        }

        if (type is "text" or "email" or "tel" && next is { IsNull: false } && TypeOf(p, next) == "password")
        {
            return AutofillHint.Username;
        }

        return type switch
        {
            "email" => AutofillHint.Email,
            "tel" => AutofillHint.Tel,
            "url" => AutofillHint.Url,
            _ => AutofillHint.None,
        };
    }

    private string? LabelOf(InteractivePage p, Node n)
    {
        if (n.GetAttribute("aria-label") is { Length: > 0 } aria)
        {
            return aria;
        }

        if (n.Id.Length > 0 && _autofillLabelCache.TryGetValue(n.Id, out var named))
        {
            return named;
        }

        for (var a = n.Parent; !a.IsNull; a = a.Parent)
        {
            if (a.IsElement && a.LocalName == "label")
            {
                return p.GetTextContent(a).Trim() is { Length: > 0 } text ? text : null;
            }
        }

        return n.GetAttribute("placeholder") is { Length: > 0 } hint ? hint : n.GetAttribute("name");
    }
}
