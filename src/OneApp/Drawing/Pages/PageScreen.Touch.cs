using RecursiveAI.OneHtml.Css;
using OnePlatform;
using OneApp.Mobile;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Touch, the back gesture and the soft keyboard's effect on the page: the part of the page's input that phones and tablets add.
internal sealed partial class PageScreen
{
    private TouchGestures? _touch;

    private TouchGestures Touches => _touch ??= new TouchGestures(new TouchSurface(this)) { LongPressMilliseconds = PlatformInput.LongPressTimeout.TotalMilliseconds };

    private double TouchWake(double now) => _touch?.NextWake(now) ?? double.PositiveInfinity;

    private void AdvanceTouch(double nowMs) => _touch?.Advance(nowMs);

    /// <summary>A finger touched down at a device position.</summary>
    internal void TouchDown(int id, float x, float y, float pressure = 0.5f, OnePlatform.PointerKind kind = OnePlatform.PointerKind.Touch)
    {
        NoteContact(pressure, kind);
        Touches.Down(id, Cx(x), Cy(y), _now);
    }

    // Whether touch-action lets two fingers at this point zoom, which also governs the window's own pinch zoom.
    internal bool AllowsPinch(float x, float y) => (TouchActionAt(Cx(x), Cy(y)) & TouchPans.Pinch) != 0;

    // Pointer Events, touch-action: the values from the element at the point up to its nearest scroll container, each narrowing the last.
    private TouchPans TouchActionAt(double x, double y)
    {
        var allowed = TouchPans.All;
        if (Interactive is not { } p)
        {
            return allowed;
        }

        for (var node = p.ElementFromPoint(x, y); !node.IsNull && node.IsElement; node = node.Parent)
        {
            var styled = p.Page.Styled.FindBySource(node.Index);
            if (!styled.IsValid)
            {
                continue;
            }

            allowed &= PansOf(ComputedStyleSerializer.Get(styled, "touch-action"));
            if (ComputedStyleSerializer.Get(styled, "overflow-x") is "auto" or "scroll" or "hidden" || ComputedStyleSerializer.Get(styled, "overflow-y") is "auto" or "scroll" or "hidden")
            {
                break;
            }
        }

        return allowed;
    }

    private static TouchPans PansOf(string? touchAction)
    {
        if (touchAction is null or "" or "auto" or "manipulation")
        {
            return TouchPans.All;
        }

        var allowed = TouchPans.None;
        foreach (var word in touchAction.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            allowed |= word switch
            {
                "pan-x" => TouchPans.Left | TouchPans.Right,
                "pan-left" => TouchPans.Left,
                "pan-right" => TouchPans.Right,
                "pan-y" => TouchPans.Up | TouchPans.Down,
                "pan-up" => TouchPans.Up,
                "pan-down" => TouchPans.Down,
                "pinch-zoom" => TouchPans.Pinch,
                _ => TouchPans.None,
            };
        }

        return allowed;
    }

    // What the device said about the contact, for the pointer events the page raises: a pen is a "pen" with its own pressure.
    private double _contactPressure = 0.5;
    private string _contactType = "touch";

    private void NoteContact(float pressure, OnePlatform.PointerKind kind)
    {
        _contactPressure = pressure > 0 ? pressure : 0.5;
        _contactType = kind == OnePlatform.PointerKind.Pen ? "pen" : "touch";
    }

    /// <summary>A finger moved to a device position.</summary>
    internal void TouchMove(int id, float x, float y, float pressure = 0, OnePlatform.PointerKind kind = OnePlatform.PointerKind.Touch)
    {
        if (pressure > 0)
        {
            NoteContact(pressure, kind);
        }

        Touches.Move(id, Cx(x), Cy(y), _now);
    }

    /// <summary>A finger lifted at a device position.</summary>
    internal void TouchUp(int id, float x, float y) => Touches.Up(id, Cx(x), Cy(y), _now);

    /// <summary>The system took a finger away.</summary>
    internal void TouchCancel(int id) => Touches.Cancel(id);

    /// <summary>
    /// The back gesture or button. When a dialog or popover would answer a close request (HTML, close watchers) the engine gets one; when a menu
    /// or list box is open, the page gets Escape, which is what closes them for a keyboard user too. Either way the result is true. False means nothing of the page's was open and the app may leave.
    /// </summary>
    internal bool Back()
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        if (p.HasCloseWatcher)
        {
            Apply(p.RequestClose());
            return true;
        }

        // A closed select or menu keeps its list in the page, hidden: only one that has a box is open.
        var anyOpen = false;
        foreach (var candidate in p.Page.Document.Root.QuerySelectorAll("[aria-modal=\"true\"], [role=\"menu\"], [role=\"listbox\"]"))
        {
            var box = p.Layout.GetBoundingClientRect(candidate);
            if (box.Width > 0 && box.Height > 0)
            {
                anyOpen = true;
                break;
            }
        }

        if (!anyOpen)
        {
            return false;
        }

        Key("Escape", "Escape", true, OneRender.Interaction.KeyModifiers.None);
        Key("Escape", "Escape", false, OneRender.Interaction.KeyModifiers.None);
        return true;
    }

    /// <summary>
    /// Scrolls the focused text field into view. The soft keyboard shrinks the window, and a field that was visible a moment ago may now sit
    /// under it, which is what a mobile browser prevents too.
    /// </summary>
    internal void KeepFocusVisible()
    {
        if (Interactive is { } p && !p.FocusedElement.IsNull && p.TryGetCaretRect(out _))
        {
            Apply(p.ScrollIntoView(p.FocusedElement) ? InputOutcome.Scrolled : InputOutcome.None);
        }
    }

    /// <summary>
    /// What the focused field asks of a soft keyboard, from its markup: <c>inputmode</c> first, then <c>type</c>, with <c>enterkeyhint</c> naming the
    /// action key (a textarea's is a new line). The HTML living standard defines the values; an unknown one means plain text.
    /// </summary>
    internal TextInputOptions TextInputOptions()
    {
        if (Interactive is not { } p || p.FocusedElement.IsNull)
        {
            return new TextInputOptions();
        }

        var el = p.FocusedElement;
        string? Attr(string name) => p.GetAttribute(el, name)?.Trim().ToLowerInvariant();
        var tag = el.TagName?.ToLowerInvariant();
        var type = Attr("type");
        var keyboard = Attr("inputmode") switch
        {
            "email" => KeyboardType.Email,
            "tel" => KeyboardType.Phone,
            "url" => KeyboardType.Url,
            "decimal" or "numeric" => KeyboardType.Number,
            "text" or "search" or "none" => KeyboardType.Text,
            _ => type switch
            {
                "email" => KeyboardType.Email,
                "tel" => KeyboardType.Phone,
                "url" => KeyboardType.Url,
                "number" => KeyboardType.Number,
                "password" => KeyboardType.Password,
                _ => KeyboardType.Text,
            },
        };
        if (type == "password")
        {
            keyboard = KeyboardType.Password;
        }

        var enter = Attr("enterkeyhint") switch
        {
            "enter" => ReturnKey.NewLine,
            "done" => ReturnKey.Done,
            "go" => ReturnKey.Go,
            "next" or "previous" => ReturnKey.Next,
            "search" => ReturnKey.Search,
            "send" => ReturnKey.Send,
            _ => tag == "textarea" ? ReturnKey.NewLine : type == "search" ? ReturnKey.Search : ReturnKey.Default,
        };
        return new TextInputOptions { Keyboard = keyboard, ReturnKey = enter, Autofill = _autofillFocusedHint };
    }

    private bool _pickerOpenAtTouchDown;

    /// <summary>
    /// Whether a tap on a date, time, datetime-local, month or week input opens its picker, as it does in a phone's browser. A person's finger cannot
    /// aim at the small segments of the desktop control and a phone shows no keyboard for it, so the whole field is the button. On by default on a phone.
    /// </summary>
    internal bool TouchOpensPickers { get; set; } = OnePlatform.RunningOn.Phone;

    // The tap that focused a temporal input opens the page's picker for it. A tap inside a picker that was already open for that input (choosing a
    // day, paging a month) is the popup's own and must not reopen it after the choice closed it.
    private InputOutcome OpenPickerForTap(InteractivePage p)
    {
        var focus = p.FocusedElement;
        if (!TouchOpensPickers || focus.IsNull || !focus.IsElement || p.IsPickerOpen(focus) || (_pickerOpenAtTouchDown && focus.Equals(_focusedAtTouchDown)))
        {
            return InputOutcome.None;
        }

        var type = p.GetAttribute(focus, "type")?.Trim().ToLowerInvariant();
        return string.Equals(focus.TagName, "input", StringComparison.OrdinalIgnoreCase) && type is "date" or "time" or "datetime-local" or "month" or "week"
            ? p.OpenPicker(focus)
            : InputOutcome.None;
    }

    private EdgeInsets _safeArea;
    private EnvironmentValues _environment = EnvironmentValues.Default;

    /// <summary>The environment variables the page reads with <c>env()</c>: the host's insets, in CSS pixels.</summary>
    internal EnvironmentValues Environment => _environment;

    /// <summary>
    /// Hands the page's safe-area insets to the engine, as what <c>env(safe-area-inset-top|right|bottom|left)</c> (and the <c>safe-area-max-inset-*</c>
    /// names) answers, in CSS pixels (CSS Environment Variables 1). Zero while the page is laid out inside the safe area (<c>viewport-fit=auto</c>), the real
    /// ones for <c>cover</c>. A page that exists restyles only the elements that read <c>env()</c>, so focus, scroll positions and typed values stay.
    /// </summary>
    internal void SetSafeArea(EdgeInsets insets)
    {
        _safeArea = insets;
        var scale = _scale > 0 ? _scale : 1f;
        string Css(int px) => (px / (double)scale).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "px";
        var values = EnvironmentValues.Default;
        foreach (var (side, px) in new[] { ("top", insets.Top), ("right", insets.Right), ("bottom", insets.Bottom), ("left", insets.Left) })
        {
            values = values.With("safe-area-inset-" + side, Css(px)).With("safe-area-max-inset-" + side, Css(px));
        }

        if (values.Equals(_environment))
        {
            return;
        }

        _environment = values;
        if (Interactive is { } page && Draw is not null)
        {
            var outcome = page.SetEnvironment(values);
            Apply(outcome == InputOutcome.None ? outcome : outcome | InputOutcome.Relaid);
            _changed = true;
        }
    }

    /// <summary>
    /// Whether the page draws under the system bars: its <c>&lt;meta name="viewport"&gt;</c> says <c>viewport-fit=cover</c> (CSS Round Display 1; the other
    /// values mean <c>auto</c>), or, when the document has no such tag, <paramref name="otherwise"/>.
    /// </summary>
    internal bool ViewportFitIsCover(bool otherwise)
    {
        if (Interactive is not { } p)
        {
            return otherwise;
        }

        // The window asks on every turn of its loop, and finding the tag walks the whole document, so a page of tens of thousands of elements
        // would pay for it at every caret blink and every keystroke. The answer only changes when the document is edited (typing in a field
        // changes page state, not the document), so it is kept for as long as the page, its document and the document's version are the same.
        var document = p.Page.Document;
        var version = p.MutableDocument?.Version ?? -1;
        if (!ReferenceEquals(p, _viewportFitPage) || !ReferenceEquals(document, _viewportFitDocument) || version != _viewportFitVersion
            || (version < 0 && p.Generation != _viewportFitGeneration) || p.HasPendingChanges)
        {
            _viewportFitPage = p;
            _viewportFitDocument = document;
            _viewportFitVersion = version;
            _viewportFitGeneration = p.Generation;
            ViewportFitScans++;
            _viewportFitCover = FindViewportFit(p);
        }

        return _viewportFitCover ?? otherwise;
    }

    /// <summary>How many times the document was searched for its viewport tag.</summary>
    internal int ViewportFitScans { get; private set; }

    private InteractivePage? _viewportFitPage;
    private int _viewportFitGeneration;
    private Document? _viewportFitDocument;
    private long _viewportFitVersion = -1;
    private bool? _viewportFitCover;

    private static bool? FindViewportFit(InteractivePage p)
    {
        foreach (var meta in p.Page.Document.Root.QuerySelectorAll("meta[name=viewport]"))
        {
            if (meta.GetAttribute("content") is not { } content)
            {
                continue;
            }

            foreach (var part in content.Split(',', ';', ' '))
            {
                var kv = part.Split('=', 2);
                if (kv.Length == 2 && kv[0].Trim().Equals("viewport-fit", StringComparison.OrdinalIgnoreCase))
                {
                    return kv[1].Trim().Equals("cover", StringComparison.OrdinalIgnoreCase);
                }
            }

            return false;
        }

        return null;
    }

    /// <summary>
    /// The colour of the page's canvas, which shows where no box paints and so behind the system bars when the page is laid out inside the safe area: the
    /// <c>html</c> element's background, else the <c>body</c>'s (CSS Backgrounds 3 section 2.11.2), else dark when the page opts into a dark colour scheme that
    /// the system shares, else white.
    /// </summary>
    internal (byte R, byte G, byte B) CanvasColor()
    {
        if (Interactive is not { } p)
        {
            return (255, 255, 255);
        }

        _ = p.Layout;
        var inner = p.Page;
        string? scheme = null;
        foreach (var selector in new[] { "html", "body" })
        {
            foreach (var el in inner.Document.Root.QuerySelectorAll(selector))
            {
                var styled = inner.Styled.FindBySource(el.Index);
                if (!styled.IsValid)
                {
                    continue;
                }

                if (selector == "html")
                {
                    scheme = OneRender.Style.ComputedStyleSerializer.Get(styled, "color-scheme", default);
                }

                if (OneRender.Style.ComputedStyleSerializer.Get(styled, "background-color", default) is { } css && TryParseRgb(css, out var r, out var g, out var b, out var a) && a >= 0.5)
                {
                    return ((byte)Math.Clamp(Math.Round(r), 0, 255), (byte)Math.Clamp(Math.Round(g), 0, 255), (byte)Math.Clamp(Math.Round(b), 0, 255));
                }
            }
        }

        var dark = scheme is not null && scheme.Contains("dark", StringComparison.Ordinal)
            && (!scheme.Contains("light", StringComparison.Ordinal) || _media.ColorScheme == RecursiveAI.OneHtml.Css.PrefersColorScheme.Dark);
        return dark ? ((byte)18, (byte)18, (byte)18) : ((byte)255, (byte)255, (byte)255);
    }

    /// <summary>
    /// Whether the page's colour at the top edge of the window is light (its first opaque background going up from the element there, white when
    /// there is none), by the contrast crossover luminance of 0.179, so that dark icons are chosen exactly when they read better than white ones.
    /// Null when there is no page or layout yet.
    /// </summary>
    internal bool? TopEdgeIsLight()
    {
        if (Interactive is not { } p || _scale <= 0 || _width <= 0)
        {
            return null;
        }

        _ = p.Layout;
        var inner = p.Page;
        var last = default(Node);
        for (var el = p.ElementFromPoint((_width / _scale) / 2, 1); !el.IsNull; el = el.Parent)
        {
            if (el.Kind != NodeKind.Element)
            {
                continue;
            }

            last = el;
            var styled = inner.Styled.FindBySource(el.Index);
            if (!styled.IsValid || OneRender.Style.ComputedStyleSerializer.Get(styled, "background-color", default) is not { } css || !TryParseRgb(css, out var r, out var g, out var b, out var a) || a < 0.5)
            {
                continue;
            }

            static double Lin(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return (0.2126 * Lin(r / 255.0)) + (0.7152 * Lin(g / 255.0)) + (0.0722 * Lin(b / 255.0)) > 0.179;
        }

        // No box paints there, so the page's canvas shows: dark when the page opts into a dark scheme (`color-scheme`) and the system is dark
        // (CSS Color Adjust 1 section 2), light otherwise.
        var scheme = !last.IsNull && inner.Styled.FindBySource(last.Index) is { IsValid: true } root ? OneRender.Style.ComputedStyleSerializer.Get(root, "color-scheme", default) : null;
        var darkCanvas = scheme is not null && scheme.Contains("dark", StringComparison.Ordinal)
            && (!scheme.Contains("light", StringComparison.Ordinal) || _media.ColorScheme == RecursiveAI.OneHtml.Css.PrefersColorScheme.Dark);
        return !darkCanvas;
    }

    // "rgb(r, g, b)" or "rgba(r, g, b, a)" as getComputedStyle writes a colour.
    private static bool TryParseRgb(string css, out double r, out double g, out double b, out double a)
    {
        (r, g, b, a) = (0, 0, 0, 1);
        var open = css.IndexOf('(', StringComparison.Ordinal);
        var close = css.LastIndexOf(')');
        if (open < 0 || close <= open || !css.StartsWith("rgb", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = css.AsSpan(open + 1, close - open - 1).ToString().Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4))
        {
            return false;
        }

        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (!double.TryParse(parts[0], ci, out r) || !double.TryParse(parts[1], ci, out g) || !double.TryParse(parts[2], ci, out b))
        {
            return false;
        }

        if (parts.Length == 4)
        {
            var alpha = parts[3];
            var percent = alpha.EndsWith('%');
            if (!double.TryParse(percent ? alpha[..^1] : alpha, ci, out a))
            {
                return false;
            }

            a = percent ? a / 100 : a;
        }

        return true;
    }

    private sealed class TouchSurface(PageScreen screen) : ITouchSurface
    {
        public TouchPans Allowed(double x, double y) => screen.TouchActionAt(x, y);

        public void Lift(int pointerId, double x, double y)
        {
            if (screen.Interactive is not { } p)
            {
                return;
            }

            // A drag is no tap. The engine would still click after it, which a canceled touchend keeps it from doing.
            screen._touchDown = false;
            EventListener noClick = static e => e.PreventDefault();
            p.Events.AddEventListener(EventTarget.Window, "touchend", noClick);
            try
            {
                Pointer(PointerAction.Up, pointerId, x, y);
            }
            finally
            {
                p.Events.RemoveEventListener(EventTarget.Window, "touchend", noClick);
            }
        }

        public void Pointer(PointerAction action, int pointerId, double x, double y)
        {
            if (screen.Interactive is not { } p)
            {
                return;
            }

            var tap = false;
            if (action is PointerAction.Down)
            {
                screen._touchDown = true;
                screen._focusedAtTouchDown = p.FocusedElement;
                screen._pickerOpenAtTouchDown = p.IsPickerOpen(p.FocusedElement);
                screen._touchMenuVisible = false;
                screen.TouchMenu = null;
            }
            else if (action is PointerAction.Up && screen._touchDown)
            {
                tap = true;
            }
            else if (action is PointerAction.Up or PointerAction.Cancel or PointerAction.Leave)
            {
                screen._touchDown = false;
            }

            var down = screen._touchDown;
            var outcome = p.HandlePointer(new PointerInput
            {
                Action = action,
                X = x,
                Y = y,
                Button = 0,
                Buttons = down ? MouseButtons.Primary : MouseButtons.None,
                Time = screen._now,
                PointerId = pointerId + 2,
                PointerType = screen._contactType,
                Pressure = down ? screen._contactPressure : 0,
            });
            if (tap)
            {
                var wasSelecting = screen._touchSelecting;
                var statics = screen._touchControl.IsNull;
                if (wasSelecting)
                {
                    screen.EndTouchSelection(collapse: false);
                    if (statics)
                    {
                        p.RemoveSelection();
                    }
                }
                else
                {
                    screen.TapOnCaret(p, x, y);
                    outcome |= screen.OpenPickerForTap(p);
                }
            }

            screen.Apply(outcome);
        }

        public bool LongPress(double x, double y)
        {
            if (!screen.TouchLongPress(x, y))
            {
                return false;
            }

            Haptics.Play(HapticKind.SelectionChanged);
            return true;
        }

        public void LongPressEnded(double x, double y) => screen.TouchLongPressEnded();

        public bool HandleAt(double x, double y) => screen.HandleHit(x, y);

        public bool ResizeHandleAt(double x, double y) => screen.Interactive is { } p && FingerOnResizeHandle(p, x, y);

        // The engine answers only for the pointer-sized square at a corner, while a finger takes a larger one (about 31 px): look for the corner
        // a few pixels toward the box's bottom corner (the left one in a right-to-left box), which a touch within the finger's square reaches.
        private static bool FingerOnResizeHandle(InteractivePage p, double x, double y)
        {
            for (var d = 0; d <= 16; d += 4)
            {
                if (p.IsOverResizeHandle(x + d, y + d) || p.IsOverResizeHandle(x - d, y + d))
                {
                    return true;
                }
            }

            return false;
        }

        public void HandleGrabbed()
        {
            screen._touchMenuVisible = false;
            screen.TouchMenu = null;
        }

        public void HandleDrag(double x, double y, bool done)
        {
            if (screen.Interactive is { } p)
            {
                screen.DragHandle(p, x, y, done);
            }
        }

        public bool Scroll(double x, double y, double dx, double dy)
        {
            if (screen.Interactive is not { } p)
            {
                return false;
            }

            var outcome = p.HandleWheel(new WheelInput { X = x, Y = y, DeltaX = dx, DeltaY = dy, Mode = WheelDeltaMode.Pixel, Time = screen._now });
            if ((outcome & InputOutcome.Scrolled) != 0 && screen._touchSelecting)
            {
                // The menu follows the selection, so it waits while the page moves under it.
                screen._touchMenuVisible = false;
                screen.TouchMenu = null;
            }

            screen.Apply(outcome);
            return (outcome & InputOutcome.Scrolled) != 0;
        }
    }

    private bool _touchDown;
}
