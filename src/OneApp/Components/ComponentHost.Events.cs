using RecursiveAI.OneHtml.Mutation;
using R = OneRender.Interaction;
using U = OneUI.Components;

namespace OneApp.Components;

// The page's DOM events as the component model's payload classes: UI Events, Pointer Events, Touch Events, Input Events, the
// Clipboard API and HTML drag and drop. The engine raises the events; this turns each into the class a handler binds, and takes
// back what a handler decided (a drop effect, the data a drag carries, the text a copy puts on the clipboard).
internal sealed partial class ComponentHost
{
    // One data transfer for the whole drag, as in HTML's drag data store: dragstart fills it, the later events read it.
    private U.DataTransfer? _dragData;

    private U.DomEvent? Convert(R.DomEvent e, int target)
    {
        var type = e.Type;
        var payload = U.DomEvents.PayloadOf(type);
        if (payload is null)
        {
            return null;
        }

        if (payload == typeof(U.ResizeEvent))
        {
            var (width, height) = _screen?.ViewportCss ?? (0, 0);
            return new U.ResizeEvent(type) { Target = target, InnerWidth = width, InnerHeight = height };
        }

        if (payload == typeof(U.VisibilityChangeEvent))
        {
            return new U.VisibilityChangeEvent(type) { Target = target, Hidden = _screen?.PageHidden ?? false };
        }

        switch (e)
        {
            case R.DragEvent d:
                return ConvertDrag(d, type, target);
            case R.PointerEvent p:
                return new U.PointerEvent(type)
                {
                    Target = target,
                    Button = p.Button, Buttons = (int)p.Buttons, Detail = p.Detail,
                    ClientX = p.ClientX, ClientY = p.ClientY, PageX = p.PageX, PageY = p.PageY, ScreenX = p.ScreenX, ScreenY = p.ScreenY,
                    OffsetX = OffsetOf(e, p.ClientX, vertical: false), OffsetY = OffsetOf(e, p.ClientY, vertical: true),
                    RelatedTarget = IdOf(p.RelatedTarget), Modifiers = Mods(p.Modifiers),
                    PointerId = p.PointerId, PointerType = p.PointerType, IsPrimary = p.IsPrimary, Width = p.Width, Height = p.Height,
                    Pressure = p.Pressure, TangentialPressure = p.TangentialPressure, TiltX = (int)p.TiltX, TiltY = (int)p.TiltY, Twist = (int)p.Twist,
                };
            case R.WheelEvent w:
                return new U.WheelEvent(type)
                {
                    Target = target,
                    Button = w.Button, Buttons = (int)w.Buttons, Detail = w.Detail,
                    ClientX = w.ClientX, ClientY = w.ClientY, PageX = w.PageX, PageY = w.PageY, ScreenX = w.ScreenX, ScreenY = w.ScreenY,
                    OffsetX = OffsetOf(e, w.ClientX, vertical: false), OffsetY = OffsetOf(e, w.ClientY, vertical: true),
                    Modifiers = Mods(w.Modifiers), DeltaX = w.DeltaX, DeltaY = w.DeltaY, DeltaZ = w.DeltaZ, DeltaMode = (U.WheelDeltaMode)(byte)w.DeltaMode,
                };
            case R.MouseEvent m:
                return new U.MouseEvent(type)
                {
                    Target = target,
                    Button = m.Button, Buttons = (int)m.Buttons, Detail = m.Detail,
                    ClientX = m.ClientX, ClientY = m.ClientY, PageX = m.PageX, PageY = m.PageY, ScreenX = m.ScreenX, ScreenY = m.ScreenY,
                    OffsetX = OffsetOf(e, m.ClientX, vertical: false), OffsetY = OffsetOf(e, m.ClientY, vertical: true),
                    RelatedTarget = IdOf(m.RelatedTarget), Modifiers = Mods(m.Modifiers),
                };
            case R.KeyboardEvent k:
                return new U.KeyboardEvent(type)
                {
                    Target = target, Key = k.Key, Code = k.Code, Repeat = k.Repeat, IsComposing = k.IsComposing,
                    Location = k.Location is >= 0 and <= 3 ? (U.KeyLocation)k.Location : U.KeyLocation.Standard, Modifiers = Mods(k.Modifiers),
                };
            case R.TouchEvent t:
                return new U.TouchEvent(type)
                {
                    Target = target, Modifiers = Mods(t.Modifiers),
                    Touches = Points(t.Touches), TargetTouches = Points(t.TargetTouches), ChangedTouches = Points(t.ChangedTouches),
                };
            case R.CompositionEvent c:
                return new U.CompositionEvent(type) { Target = target, Data = c.Data };
        }

        if (payload == typeof(U.ClipboardEvent))
        {
            var data = new U.DataTransfer();
            if (e is R.ClipboardEvent { ClipboardData: { } held })
            {
                // The clipboard's formats and files as the host gave them (paste); empty for copy and cut, which a handler fills.
                foreach (var format in held.Types)
                {
                    if (format != "Files")
                    {
                        data.SetData(format, held.GetData(format));
                    }
                }

                foreach (var file in held.Files)
                {
                    data.AddFile(new U.DataTransferFile(file.Name, file.Type, file.Size, file.Open) { Path = file.Handle as string });
                }
            }
            else if (type == "paste" && _page?.Clipboard?.GetText() is { Length: > 0 } text)
            {
                data.SetData("text/plain", text);
            }

            return new U.ClipboardEvent(type) { Target = target, ClipboardData = data };
        }

        if (payload == typeof(U.InputEvent))
        {
            var value = "";
            var isChecked = false;
            var node = e.Target.Node;
            if (!node.IsNull && node.LocalName is "input" or "textarea")
            {
                value = _page!.GetValue(node);
                isChecked = _page.IsChecked(node);
            }
            else if (!node.IsNull && node.LocalName is "select")
            {
                value = SelectedOptionValue(node);
            }

            var input = e as R.InputEvent;
            return new U.InputEvent(type)
            {
                Target = target, Value = value, Checked = isChecked,
                InputType = input?.InputType ?? "", Data = input?.Data, IsComposing = input?.IsComposing ?? false,
            };
        }

        if (payload == typeof(U.FocusEvent))
        {
            var related = e is R.FocusEvent f ? IdOf(f.RelatedTarget) : 0;
            return new U.FocusEvent(type) { Target = target, RelatedTarget = related };
        }

        return new U.DomEvent(type) { Target = target };
    }

    // The value of a select (HTML 4.10.7): that of its selected option, which is the option's value attribute or else its text with white space collapsed.
    private string SelectedOptionValue(RecursiveAI.OneHtml.Node select)
    {
        var index = _page!.GetSelectedIndex(select);
        if (index < 0)
        {
            return "";
        }

        var options = new List<RecursiveAI.OneHtml.Node>();
        CollectOptions(select, options);
        if (index >= options.Count)
        {
            return "";
        }

        var option = options[index];
        return _page.GetAttribute(option, "value") ?? string.Join(' ', (_page.GetTextContent(option) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static void CollectOptions(RecursiveAI.OneHtml.Node parent, List<RecursiveAI.OneHtml.Node> into)
    {
        for (var c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.LocalName is "option")
            {
                into.Add(c);
            }
            else if (c.LocalName is "optgroup")
            {
                CollectOptions(c, into);
            }
        }
    }

    // What a handler decided that the engine acts on: the text of a copy it took over, and a drag's data and drop effect.
    private void TakeBack(R.DomEvent e, U.DomEvent ui)
    {
        switch (e, ui)
        {
            case (_, U.ClipboardEvent c) when e.Type is "copy" or "cut" && ui.DefaultPrevented:
                // Clipboard API: a handler that cancels copy supplies the clipboard's content itself, in every format it set.
                if (e is R.ClipboardEvent { ClipboardData: { } held })
                {
                    foreach (var format in c.ClipboardData.Types)
                    {
                        if (format != "Files")
                        {
                            held.SetData(format, c.ClipboardData.GetData(format));
                        }
                    }

                    foreach (var file in c.ClipboardData.Files)
                    {
                        held.AddFile(new R.DataTransferFile(file.Name, file.MimeType, file.Size, file.Open, file.Path));
                    }
                }
                else if (c.ClipboardData.GetData("text/plain") is { Length: > 0 } text)
                {
                    _page?.Clipboard?.SetText(text);
                }

                break;
            case (R.DragEvent d, U.DragEvent u) when d.DataTransfer is { } store:
                if (e.Type == "dragstart")
                {
                    store.ClearData();
                    foreach (var format in u.DataTransfer.Types)
                    {
                        store.SetData(format, u.DataTransfer.GetData(format));
                    }

                    store.EffectAllowed = EffectsName(u.DataTransfer.EffectAllowed, allowed: true);
                }
                else if (e.Type is "dragenter" or "dragover")
                {
                    store.DropEffect = EffectsName(u.DataTransfer.DropEffect, allowed: false);
                }

                if (e.Type == "dragend")
                {
                    _dragData = null;
                }

                break;
        }
    }

    // True while the window runs a drag from another program through the page (the engine has ended its own drag session before it fires drop).
    internal bool OutsideDrag { get; set; }

    // How an operating-system drag that began in this page ended, for the dragend that follows it.
    internal U.DragEffects? OsDropEffect { get; set; }

    private U.DragEvent ConvertDrag(R.DragEvent d, string type, int target)
    {
        if (OutsideDrag)
        {
            return ConvertOutsideDrag(d, type, target);
        }

        var store = d.DataTransfer;
        if (type == "dragstart" || _dragData is null)
        {
            _dragData = new U.DataTransfer();
        }

        var data = _dragData;
        if (store is not null)
        {
            // The engine's store is what the page itself holds (an outside drag arrives only here); show a handler every format in it.
            foreach (var format in store.Types)
            {
                if (format != "Files" && !data.Types.Contains(format))
                {
                    data.SetData(format, store.GetData(format));
                }
            }

            if (type != "dragstart")
            {
                data.EffectAllowed = EffectsOf(store.EffectAllowed);
            }

            data.DropEffect = EffectsOf(store.DropEffect);
        }

        if (type == "dragend" && OsDropEffect is { } took)
        {
            data.DropEffect = took;
            OsDropEffect = null;
        }

        return new U.DragEvent(type)
        {
            Target = target, DataTransfer = data,
            Button = d.Button, Buttons = (int)d.Buttons, Detail = d.Detail,
            ClientX = d.ClientX, ClientY = d.ClientY, PageX = d.PageX, PageY = d.PageY, ScreenX = d.ScreenX, ScreenY = d.ScreenY,
            OffsetX = OffsetOf(d, d.ClientX, vertical: false), OffsetY = OffsetOf(d, d.ClientY, vertical: true),
            RelatedTarget = IdOf(d.RelatedTarget), Modifiers = Mods(d.Modifiers),
        };
    }

    // A drag from another program: the engine's data transfer for this event, as the component model's. The formats are listed on every event
    // (empty until the drop, as HTML hides the data), "Files" among them with a nameless stand-in until the files can be read.
    private U.DragEvent ConvertOutsideDrag(R.DragEvent d, string type, int target)
    {
        var data = new U.DataTransfer();
        if (d.DataTransfer is { } store)
        {
            foreach (var format in store.Types)
            {
                if (format != "Files")
                {
                    data.SetData(format, store.GetData(format));
                    continue;
                }

                var files = store.Files;
                if (files.Count == 0)
                {
                    data.AddFile(new U.DataTransferFile("", "", 0, () => Stream.Null));
                }

                foreach (var file in files)
                {
                    data.AddFile(new U.DataTransferFile(file.Name, file.Type, file.Size, file.Open) { Path = file.Handle as string });
                }
            }

            data.EffectAllowed = EffectsOf(store.EffectAllowed);
            data.DropEffect = EffectsOf(store.DropEffect);
        }

        return new U.DragEvent(type)
        {
            Target = target, DataTransfer = data,
            Button = d.Button, Buttons = (int)d.Buttons, Detail = d.Detail,
            ClientX = d.ClientX, ClientY = d.ClientY, PageX = d.PageX, PageY = d.PageY, ScreenX = d.ScreenX, ScreenY = d.ScreenY,
            OffsetX = OffsetOf(d, d.ClientX, vertical: false), OffsetY = OffsetOf(d, d.ClientY, vertical: true),
            RelatedTarget = IdOf(d.RelatedTarget), Modifiers = Mods(d.Modifiers),
        };
    }

    private static U.DragEffects EffectsOf(string name) => name switch
    {
        "copy" => U.DragEffects.Copy,
        "move" => U.DragEffects.Move,
        "link" => U.DragEffects.Link,
        "copyLink" => U.DragEffects.Copy | U.DragEffects.Link,
        "copyMove" => U.DragEffects.Copy | U.DragEffects.Move,
        "linkMove" => U.DragEffects.Link | U.DragEffects.Move,
        "none" => U.DragEffects.None,
        _ => U.DragEffects.All,
    };

    private static string EffectsName(U.DragEffects effects, bool allowed)
    {
        if (!allowed)
        {
            // dropEffect is one operation.
            return (effects & U.DragEffects.Copy) != 0 ? "copy" : (effects & U.DragEffects.Move) != 0 ? "move" : (effects & U.DragEffects.Link) != 0 ? "link" : "none";
        }

        return effects switch
        {
            U.DragEffects.None => "none",
            U.DragEffects.Copy => "copy",
            U.DragEffects.Move => "move",
            U.DragEffects.Link => "link",
            U.DragEffects.Copy | U.DragEffects.Link => "copyLink",
            U.DragEffects.Copy | U.DragEffects.Move => "copyMove",
            U.DragEffects.Link | U.DragEffects.Move => "linkMove",
            _ => "all",
        };
    }

    private int IdOf(R.EventTarget t)
    {
        if (_page is null || !t.IsElement)
        {
            return 0;
        }

        try
        {
            return _ids.TryGetValue(_page.MutableNodeOf(t.Node).Key, out var id) ? id : 0;
        }
        catch (ArgumentException)
        {
            return 0;
        }
    }

    private List<U.TouchPoint> Points(IReadOnlyList<R.Touch> touches)
    {
        if (touches.Count == 0)
        {
            return [];
        }

        var list = new List<U.TouchPoint>(touches.Count);
        foreach (var t in touches)
        {
            list.Add(new U.TouchPoint
            {
                Identifier = t.Identifier, Target = IdOf(t.Target),
                ClientX = t.ClientX, ClientY = t.ClientY, PageX = t.PageX, PageY = t.PageY, ScreenX = t.ScreenX, ScreenY = t.ScreenY,
                RadiusX = t.RadiusX, RadiusY = t.RadiusY, RotationAngle = t.RotationAngle, Force = t.Force,
            });
        }

        return list;
    }

    // CSSOM View: offsetX/Y are the position within the target's padding box; the first client rectangle stands in for it.
    private double OffsetOf(R.DomEvent e, double client, bool vertical)
    {
        if (_page is null || !e.Target.IsElement)
        {
            return client;
        }

        try
        {
            System.Span<OneRender.Layout.Rect> one = stackalloc OneRender.Layout.Rect[1];
            return _page.Layout.GetClientRects(e.Target.Node, one) > 0 ? client - (vertical ? one[0].Y : one[0].X) : client;
        }
        catch (ArgumentException)
        {
            return client;
        }
    }

    internal static U.EventModifiers Mods(R.KeyModifiers m)
    {
        var r = U.EventModifiers.None;
        if ((m & R.KeyModifiers.Shift) != 0)
        {
            r |= U.EventModifiers.Shift;
        }

        if ((m & R.KeyModifiers.Control) != 0)
        {
            r |= U.EventModifiers.Control;
        }

        if ((m & R.KeyModifiers.Alt) != 0)
        {
            r |= U.EventModifiers.Alt;
        }

        if ((m & R.KeyModifiers.Meta) != 0)
        {
            r |= U.EventModifiers.Meta;
        }

        return r;
    }
}
