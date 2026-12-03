using OnePlatform;
using OneApp.Mobile;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Touch, the back gesture and the soft keyboard's effect on the page: the part of the page's input that phones and tablets add.
internal sealed partial class PageScreen
{
    private TouchGestures? _touch;

    private TouchGestures Touches => _touch ??= new TouchGestures(new TouchSurface(this));

    private double TouchWake(double now) => _touch?.NextWake(now) ?? double.PositiveInfinity;

    private void AdvanceTouch(double nowMs) => _touch?.Advance(nowMs);

    /// <summary>A finger touched down at a device position.</summary>
    internal void TouchDown(int id, float x, float y) => Touches.Down(id, x / _scale, y / _scale, _now);

    /// <summary>A finger moved to a device position.</summary>
    internal void TouchMove(int id, float x, float y) => Touches.Move(id, x / _scale, y / _scale, _now);

    /// <summary>A finger lifted at a device position.</summary>
    internal void TouchUp(int id, float x, float y) => Touches.Up(id, x / _scale, y / _scale, _now);

    /// <summary>The system took a finger away.</summary>
    internal void TouchCancel(int id) => Touches.Cancel(id);

    /// <summary>
    /// The back gesture or button. When a dialog, menu or list box is open, the page gets Escape, which is what closes them for a keyboard
    /// user too, and the result is true. False means nothing of the page's was open and the app may leave.
    /// </summary>
    internal bool Back()
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var open = p.Page.Document.Root.QuerySelector("[aria-modal=\"true\"], [role=\"menu\"], [role=\"listbox\"]");
        if (open.IsNull)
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
        return new TextInputOptions { Keyboard = keyboard, ReturnKey = enter };
    }

    private EdgeInsets _safeArea;

    /// <summary>
    /// Publishes the window's safe area (the part the system bars and display cut-outs cover) to the page as the custom properties
    /// <c>--safe-area-inset-top</c>, <c>-right</c>, <c>-bottom</c> and <c>-left</c> on the root element, in CSS pixels, so a page can keep clear of them with
    /// <c>padding-top: var(--safe-area-inset-top, 0px)</c>. They are 0 where the system has none.
    /// </summary>
    internal void SetSafeArea(EdgeInsets insets)
    {
        if (_components is not { } root || (insets == _safeArea && _safeAreaApplied))
        {
            return;
        }

        _safeArea = insets;
        _safeAreaApplied = true;
        string Css(int px) => ((double)px / _scale).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "px";
        root.SetRootStyle("--safe-area-inset-top", Css(insets.Top));
        root.SetRootStyle("--safe-area-inset-right", Css(insets.Right));
        root.SetRootStyle("--safe-area-inset-bottom", Css(insets.Bottom));
        root.SetRootStyle("--safe-area-inset-left", Css(insets.Left));
    }

    private bool _safeAreaApplied;

    private sealed class TouchSurface(PageScreen screen) : ITouchSurface
    {
        public void Pointer(PointerAction action, int pointerId, double x, double y)
        {
            if (screen.Interactive is not { } p)
            {
                return;
            }

            if (action is PointerAction.Down)
            {
                screen._touchDown = true;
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
                PointerType = "touch",
                Pressure = down ? 0.5 : 0,
            });
            screen.Apply(outcome);
        }

        public bool Scroll(double x, double y, double dx, double dy)
        {
            if (screen.Interactive is not { } p)
            {
                return false;
            }

            var outcome = p.HandleWheel(new WheelInput { X = x, Y = y, DeltaX = dx, DeltaY = dy, Mode = WheelDeltaMode.Pixel, Time = screen._now });
            screen.Apply(outcome);
            return (outcome & InputOutcome.Scrolled) != 0;
        }
    }

    private bool _touchDown;
}
