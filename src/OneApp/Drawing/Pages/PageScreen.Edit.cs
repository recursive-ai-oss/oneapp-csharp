using OneApp.Mobile;
using OneRender;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Rendering;

/// <summary>What the editing commands of a menu act on.</summary>
internal enum EditKind
{
    /// <summary>Nothing selected or focused that a menu applies to.</summary>
    None,

    /// <summary>A text field: an <c>input</c> of a text type, or a <c>textarea</c>.</summary>
    Field,

    /// <summary>The content of a <c>contenteditable</c> element.</summary>
    Editable,

    /// <summary>Selected static text.</summary>
    Text,

    /// <summary>A picture (<c>img</c>) under the pointer, with no text field or selection of its own to act on.</summary>
    Image,
}

/// <summary>The editing commands the edit menus and the clipboard keys share.</summary>
[Flags]
internal enum EditActions
{
    None = 0,
    Undo = 1,
    Redo = 2,
    Cut = 4,
    Copy = 8,
    Paste = 16,
    Delete = 32,
    SelectAll = 64,
    CopyImage = 128,
}

/// <summary>What a menu applies to: the kind, the field or editing host, and whether the user may change it.</summary>
internal readonly record struct EditContext(EditKind Kind, Node Control, bool ReadOnly);

/// <summary>Where the touch selection's handles stand and where its menu points, in device pixels.</summary>
internal readonly record struct TouchMenuState(EditActions Actions, RectF Anchor, bool CanShare);

// The editing commands a person reaches without the keyboard: the context menu on a right click, and on a phone the floating menu over a long-pressed
// word with its two drag handles. Both act through the same commands as Ctrl+C, Ctrl+V and the rest, so a menu and a key press never differ.
internal sealed partial class PageScreen
{
    private const float HandleRadius = 10;
    private const float HandleReach = 24;
    private static readonly PaintColor HandleColor = new(26 / 255f, 115 / 255f, 232 / 255f, 1f);

    private bool _contextMenuPrevented;
    private MutableNode _imageUnderMenu;
    private bool _touchSelecting;
    private bool _touchMenuVisible;
    private bool _handleDragging;
    private Node _touchControl;
    private (float X, float Y, float H) _startHandle;
    private (float X, float Y, float H) _endHandle;
    private int _handleAnchorOffset;
    private bool _handleStartMoving;
    private Node _handleAnchorNode;
    private Node _focusedAtTouchDown;
    private bool _longPressSelectedField;

    /// <summary>Whether the page's listeners cancelled the <c>contextmenu</c> event of the last right-button press (the app draws its own menu, or none).</summary>
    internal bool ContextMenuPrevented => _contextMenuPrevented;

    /// <summary>True while the touch selection shows its handles.</summary>
    internal bool TouchSelectionActive => _touchSelecting;

    /// <summary>
    /// The touch selection's menu while it should be showing: which commands it offers and the selection's bounds. Null when none should show
    /// (no touch selection, or a finger is dragging a handle or scrolling).
    /// </summary>
    internal TouchMenuState? TouchMenu { get; private set; }

    /// <summary>The start and end handles of the touch selection in device pixels (x, bottom of the line, line height), or null without one.</summary>
    internal ((float X, float Y, float H) Start, (float X, float Y, float H) End)? TouchHandles => _touchSelecting ? (Scaled(_startHandle), Scaled(_endHandle)) : null;

    private (float X, float Y, float H) Scaled((float X, float Y, float H) h) => ((h.X * _scale) + OriginX, (h.Y * _scale) + OriginY, h.H * _scale);

    // ---- what a menu or a key acts on --------------------------------------------------------------------------------------------------

    private static bool IsTextField(InteractivePage p, Node el)
    {
        if (el.IsNull || el.Kind != NodeKind.Element)
        {
            return false;
        }

        if (el.LocalName == "textarea")
        {
            return true;
        }

        if (el.LocalName != "input")
        {
            return false;
        }

        var type = p.GetAttribute(el, "type")?.Trim().ToLowerInvariant();
        return type is null or "" or "text" or "search" or "url" or "tel" or "email" or "password" or "number";
    }

    private static Node EditingHostOf(InteractivePage p, Node node)
    {
        for (var n = node; !n.IsNull; n = n.Parent)
        {
            if (n.Kind == NodeKind.Element && IsEditingAttribute(p, n))
            {
                return n;
            }
        }

        return default;
    }

    /// <summary>What an edit command applies to now: the focused field or editing host, else the selected page text.</summary>
    internal EditContext EditContextNow()
    {
        if (Interactive is not { } p)
        {
            return new EditContext(EditKind.None, default, true);
        }

        var focus = p.FocusedElement;
        if (!focus.IsNull)
        {
            if (IsTextField(p, focus))
            {
                return new EditContext(EditKind.Field, focus, p.GetAttribute(focus, "readonly") is not null);
            }

            var host = EditingHostOf(p, focus);
            if (!host.IsNull)
            {
                return new EditContext(EditKind.Editable, host, false);
            }
        }

        return p.DocumentSelection.RangeCount > 0 && !p.DocumentSelection.IsCollapsed && SelectedText().Length > 0
            ? new EditContext(EditKind.Text, default, true)
            : new EditContext(EditKind.None, default, true);
    }

    /// <summary>The text an edit context has selected, as Copy would put it on the clipboard (empty in a password field).</summary>
    internal string EditSelectedText(EditContext c)
    {
        if (Interactive is not { } p)
        {
            return "";
        }

        switch (c.Kind)
        {
            case EditKind.Field:
                return p.GetSelectedText();
            case EditKind.Editable:
                _collectEditable = true;
                try
                {
                    return Collect(p, null);
                }
                finally
                {
                    _collectEditable = false;
                }

            case EditKind.Text:
                return SelectedText();
            default:
                return "";
        }
    }

    private bool _collectEditable;

    /// <summary>Which commands apply right now in a context, as an enabled state: Cut and Delete need a selection, Paste needs text on the clipboard.</summary>
    internal EditActions AvailableEdit(EditContext c)
    {
        if (Interactive is not { } p || c.Kind == EditKind.None)
        {
            return EditActions.None;
        }

        if (c.Kind == EditKind.Image)
        {
            return ImagePixels(c.Control) is null ? EditActions.None : EditActions.CopyImage;
        }

        var selected = EditSelectedText(c).Length > 0;
        var available = EditActions.None;
        var hasContent = c.Kind switch
        {
            EditKind.Field => p.GetValue(c.Control).Length > 0,
            _ => true,
        };
        if (hasContent)
        {
            available |= EditActions.SelectAll;
        }

        if (selected)
        {
            available |= EditActions.Copy;
        }

        if (!c.ReadOnly && c.Kind is EditKind.Field or EditKind.Editable)
        {
            // Greyed when there is nothing to undo or redo, as in a browser's menu.
            if (p.CanUndo)
            {
                available |= EditActions.Undo;
            }

            if (p.CanRedo)
            {
                available |= EditActions.Redo;
            }

            if (selected)
            {
                available |= EditActions.Cut | EditActions.Delete;
            }

            if (!string.IsNullOrEmpty(Clipboard?.GetText()) || Clipboard is PlatformDataClipboard { HasImage: true })
            {
                available |= EditActions.Paste;
            }
        }

        return available;
    }

    /// <summary>
    /// True when the focused text field or editing host has an edit to take back (or to apply again, with <paramref name="redo"/>). The field's own history comes
    /// first for Undo and Redo, as in a browser; with none, the key belongs to the app's own history.
    /// </summary>
    internal bool TextHistoryAvailable(bool redo)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var c = EditContextNow();
        return c.Kind is EditKind.Field or EditKind.Editable && !c.ReadOnly && (redo ? p.CanRedo : p.CanUndo);
    }

    /// <summary>True when a text field or editing host that can be edited has focus: the engine takes the edit shortcuts there.</summary>
    internal bool EditableFocused
    {
        get
        {
            var c = EditContextNow();
            return c.Kind is EditKind.Field or EditKind.Editable && !c.ReadOnly;
        }
    }

    /// <summary>The commands a menu shows for a context, in order, with <see cref="EditActions.None"/> standing for a separator.</summary>
    internal static IReadOnlyList<EditActions> MenuLayout(EditContext c) => c.Kind switch
    {
        EditKind.Field or EditKind.Editable when !c.ReadOnly =>
        [
            EditActions.Undo, EditActions.Redo, EditActions.None, EditActions.Cut, EditActions.Copy, EditActions.Paste, EditActions.Delete, EditActions.None, EditActions.SelectAll,
        ],
        EditKind.None => [],
        EditKind.Image => [EditActions.CopyImage],
        _ => [EditActions.Copy, EditActions.None, EditActions.SelectAll],
    };

    /// <summary>The label of a command, and the shortcut the platform shows beside it.</summary>
    internal static (string Label, string Shortcut) Describe(EditActions a)
    {
        var mac = OperatingSystem.IsMacOS();
        var (label, key) = a switch
        {
            EditActions.Undo => ("Undo", "Z"),
            EditActions.Redo => ("Redo", mac ? "Shift+Z" : "Y"),
            EditActions.Cut => ("Cut", "X"),
            EditActions.Copy => ("Copy", "C"),
            EditActions.Paste => ("Paste", "V"),
            EditActions.Delete => ("Delete", ""),
            EditActions.CopyImage => ("Copy Image", ""),
            _ => ("Select All", "A"),
        };
        return (label, key.Length == 0 ? "" : (mac ? "Cmd+" : "Ctrl+") + key);
    }

    /// <summary>
    /// Runs an edit command on the field, editing host or selected text it applies to. Fields go through the engine's own commands (the same ones
    /// their keys run); an editing host gets the key chord, which is how the engine edits it.
    /// </summary>
    internal bool PerformEdit(EditActions action)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        if (action == EditActions.CopyImage)
        {
            return CopyImageUnderMenu();
        }

        var c = EditContextNow();
        InputOutcome outcome;
        switch (c.Kind)
        {
            case EditKind.Field:
                outcome = action switch
                {
                    EditActions.Undo => p.Undo(),
                    EditActions.Redo => p.Redo(),
                    EditActions.Cut => p.Cut(),
                    EditActions.Copy => p.Copy(),
                    EditActions.Paste => p.Paste(),
                    EditActions.Delete => p.HandleKey(new KeyInput { Down = true, Key = "Delete", Code = "Delete", Time = _now }),
                    EditActions.SelectAll => p.SelectAll(),
                    _ => InputOutcome.None,
                };
                break;
            case EditKind.Editable:
                if (action == EditActions.Copy)
                {
                    var text = EditSelectedText(c);
                    if (text.Length > 0)
                    {
                        Clipboard?.SetText(text);
                    }

                    outcome = InputOutcome.None;
                    break;
                }

                var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
                outcome = action switch
                {
                    EditActions.Undo => Chord(p, "z", command),
                    EditActions.Redo => Chord(p, "y", command),
                    EditActions.Cut => Chord(p, "x", command),
                    EditActions.Paste => Chord(p, "v", command),
                    EditActions.Delete => p.HandleKey(new KeyInput { Down = true, Key = "Delete", Code = "Delete", Time = _now }),
                    EditActions.SelectAll => SelectEditingHostContents(p, c.Control),
                    _ => InputOutcome.None,
                };
                break;
            case EditKind.Text:
                if (action == EditActions.Copy)
                {
                    CopySelection();
                }
                else if (action == EditActions.SelectAll)
                {
                    SelectAllText();
                }

                return true;
            default:
                return false;
        }

        _selectionDirty = true;
        Apply(outcome);
        return true;
    }

    private InputOutcome Chord(InteractivePage p, string key, KeyModifiers modifiers) =>
        p.HandleKey(new KeyInput { Down = true, Key = key, Code = "Key" + key.ToUpperInvariant(), Modifiers = modifiers, Time = _now });

    private static InputOutcome SelectEditingHostContents(InteractivePage p, Node host)
    {
        p.SelectAllChildren(host);
        return InputOutcome.None;
    }

    // ---- the context menu ------------------------------------------------------------------------------------------------------------

    private void NoteContextMenuRequest(PointerAction action, int button, InputOutcome outcome)
    {
        if (button == 2 && action == PointerAction.Down)
        {
            _contextMenuPrevented = (outcome & InputOutcome.DefaultPrevented) != 0;
        }
    }

    /// <summary>
    /// Gets the page ready for a context menu at a pointer position (device pixels): a text field or editing host under it takes focus, as it does
    /// for a browser's right click, keeping its caret and selection. Returns what the menu applies to.
    /// </summary>
    internal EditContext PrepareContextMenu(float x, float y)
    {
        if (Interactive is { } p)
        {
            var hit = p.ElementFromPoint(Cx(x), Cy(y));
            if (!hit.IsNull)
            {
                var target = IsTextField(p, hit) ? hit : EditingHostOf(p, hit);
                if (!target.IsNull && !target.Equals(p.FocusedElement) && !IsWithin(p.FocusedElement, target))
                {
                    Apply(p.Focus(target, FocusReason.PointingDevice));
                }
                else if (target.IsNull && !p.FocusedElement.IsNull
                    && (IsTextField(p, p.FocusedElement) || !EditingHostOf(p, p.FocusedElement).IsNull))
                {
                    // The menu belongs to what is under the pointer: a right click on other text takes focus off the field, as a click there would,
                    // so Copy and Select All act on the page text and not on the field that happened to have focus.
                    Apply(p.Blur());
                }

                PlaceCaretForMenu(p, Cx(x), Cy(y));
            }
        }

        _imageUnderMenu = default;
        var context = EditContextNow();
        if (Interactive is { } q && context.Kind is EditKind.None or EditKind.Text)
        {
            var under = q.ElementFromPoint(Cx(x), Cy(y));
            if (!under.IsNull && under.Kind == NodeKind.Element && string.Equals(under.TagName, "img", StringComparison.OrdinalIgnoreCase) && ImagePixels(under) is not null)
            {
                _imageUnderMenu = q.MutableNodeOf(under);
                return new EditContext(EditKind.Image, under, true);
            }
        }

        return context;
    }

    /// <summary>Whether the context menu last prepared was opened on a picture.</summary>
    internal bool ImageMenuOpen => !_imageUnderMenu.IsNull;

    // The decoded pixels of an img the page shows, or null while it has not loaded or comes from a source this app cannot read back.
    private RgbaImage? ImagePixels(Node img)
    {
        if (Interactive is not { } p || img.IsNull || _options.Images is not { } images || PageImageSource is not { } source)
        {
            return null;
        }

        string? address = null;
        try
        {
            if (_imageStates.TryGetValue(p.MutableNodeOf(img).Key, out var state))
            {
                address = state.Address;
            }
        }
        catch (ArgumentException)
        {
            return null;
        }

        address ??= p.GetAttribute(img, "src");
        if (string.IsNullOrEmpty(address) || !source.TryGetImage(address, out var info))
        {
            return null;
        }

        return images.Resolve(info.Handle);
    }

    /// <summary>Puts the picture the context menu was opened on on the clipboard as PNG. False when there is none or the clipboard cannot take it.</summary>
    private bool CopyImageUnderMenu()
    {
        // The menu answers after the page may have been laid out again, so the picture is found again from its stable handle.
        if (Interactive is not { } p || _imageUnderMenu.IsNull || !_imageUnderMenu.IsConnected || ImagePixels(p.NodeOf(_imageUnderMenu)) is not { } pixels
            || Clipboard is not PlatformDataClipboard system)
        {
            return false;
        }

        return system.SetImage(new CapturedFrame(pixels.Width, pixels.Height, pixels.Pixels, "image").ToPng());
    }

    // A right click inside a text field puts the caret under the pointer, unless the pointer is inside the field's current selection, which stays
    // (a browser's behaviour: the menu then acts on that selection). The point is in CSS pixels.
    private void PlaceCaretForMenu(InteractivePage p, double cx, double cy)
    {
        if (!p.TextControlCaretFromPoint(cx, cy, out var control, out var offset) || p.GetAttribute(control, "disabled") is not null)
        {
            return;
        }

        if (p.GetSelection(control, out var start, out var end) && start != end && offset >= start && offset <= end)
        {
            return;
        }

        Apply(p.SetSelection(control, offset, offset));
    }

    /// <summary>
    /// A request for a context menu from the keyboard (the Menu key, Shift+F10): fires <c>contextmenu</c> at the focused element, or the document,
    /// and says whether a listener cancelled it. The place to show the menu is <see cref="KeyboardMenuPoint"/>.
    /// </summary>
    internal bool DispatchKeyboardContextMenu()
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var target = p.FocusedElement.IsNull ? p.Page.Document.Root : p.FocusedElement;
        var e = new DomEvent("contextmenu", bubbles: true, cancelable: true);
        var proceed = p.Events.Dispatch(e, EventTarget.Of(target));
        Apply(InputOutcome.None);
        return proceed && !e.DefaultPrevented;
    }

    /// <summary>Where a menu asked for from the keyboard opens: under the caret, else under the focused element, else at the window's top left (device pixels).</summary>
    internal (float X, float Y) KeyboardMenuPoint()
    {
        if (Interactive is not { } p)
        {
            return (0, 0);
        }

        if (!p.FocusedElement.IsNull && p.TryGetCaretRect(out var caret))
        {
            return ((float)(caret.X * _scale) + OriginX, (float)((caret.Y + caret.Height) * _scale) + OriginY);
        }

        if (p.DocumentSelection.RangeCount > 0 && !p.DocumentSelection.IsCollapsed)
        {
            var rects = new List<RectF>();
            Collect(p, rects);
            if (rects.Count > 0)
            {
                var r = rects[^1];
                return (((r.X + r.Width) * _scale) + OriginX, ((r.Y + r.Height) * _scale) + OriginY);
            }
        }

        if (!p.FocusedElement.IsNull)
        {
            var b = p.Layout.GetBoundingClientRect(p.FocusedElement);
            return ((float)(b.X * _scale) + OriginX, (float)((b.Y + b.Height) * _scale) + OriginY);
        }

        return (0, 0);
    }

    // ---- touch selection --------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A finger rested at a point (CSS pixels). Selects the word under it, in a text field, an editing host or selectable page text, and shows the
    /// handles. In an empty field there is no word: the caret is placed and the menu offers Paste. False when nothing here takes a long press: not
    /// text, text the page keeps from being selected, or a page that cancelled <c>contextmenu</c>.
    /// </summary>
    internal bool TouchLongPress(double cx, double cy)
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var hit = p.ElementFromPoint(cx, cy);
        if (hit.IsNull)
        {
            return false;
        }

        var e = new DomEvent("contextmenu", bubbles: true, cancelable: true);
        var proceed = p.Events.Dispatch(e, EventTarget.Of(hit));
        if (!proceed || e.DefaultPrevented)
        {
            Apply(InputOutcome.None);
            return false;
        }

        var field = IsTextField(p, hit) ? hit : default;
        var host = field.IsNull ? EditingHostOf(p, hit) : default;
        bool done;
        if (!field.IsNull)
        {
            done = SelectWordInField(p, field);
        }
        else if (!host.IsNull)
        {
            done = SelectWordAtPoint(p, host, cx, cy, editing: true);
        }
        else if (ControlOf(p, hit) is { IsNull: false })
        {
            done = false;
        }
        else
        {
            done = SelectWordAtPoint(p, default, cx, cy, editing: false);
        }

        if (!done)
        {
            Apply(InputOutcome.None);
            return false;
        }

        _touchSelecting = true;
        _touchControl = field.IsNull ? host : field;
        _touchMenuVisible = false;
        _selectionDirty = true;
        RefreshTouchSelection(p);
        Apply(InputOutcome.None);
        return true;
    }

    // The finger is down on a field: the engine's press has already put the caret under it, so the word is the one around that caret.
    private bool SelectWordInField(InteractivePage p, Node field)
    {
        if (p.GetAttribute(field, "disabled") is not null || !p.GetSelection(field, out var start, out var end))
        {
            return false;
        }

        var value = p.GetValue(field);
        if (value.Length == 0)
        {
            return true;
        }

        var (from, to) = start == end ? WordAt(value, start) : (start, end);
        Quiet(p.SetSelection(field, from, to));
        _longPressSelectedField = to > from;
        return true;
    }

    private bool SelectWordAtPoint(InteractivePage p, Node host, double cx, double cy, bool editing)
    {
        if (!p.CaretPositionFromPoint(cx, cy, out var text, out var offset))
        {
            return editing;
        }

        var parent = text.Parent;
        var used = UsedUserSelect(parent);
        if (!editing && (used == UserSelect.None || InEditingHost(p, parent)))
        {
            return false;
        }

        if (used == UserSelect.All && !editing)
        {
            p.SelectAllChildren(OutermostAll(parent));
            return true;
        }

        var (from, to) = WordAt(text.Data, offset);
        if (to <= from)
        {
            p.CollapseSelection(text, offset);
            return editing;
        }

        p.SetBaseAndExtent(text, from, text, to);
        return true;
    }

    /// <summary>The finger that long-pressed lifted: the selection's menu comes up.</summary>
    internal void TouchLongPressEnded()
    {
        if (_touchSelecting)
        {
            _touchMenuVisible = true;
            RefreshTouchSelection(Interactive);
        }
    }

    // Brings the handles' places, the menu's anchor and the menu's commands up to date with the selection. A touch selection ends when its
    // selection collapses (except an empty field's caret, which keeps the Paste menu).
    private void RefreshTouchSelection(InteractivePage? p)
    {
        if (p is null || !_touchSelecting)
        {
            TouchMenu = null;
            return;
        }

        var context = EditContextNow();
        var selected = context.Kind != EditKind.None && EditSelectedText(context).Length > 0;
        var anyFieldCaret = !_touchControl.IsNull && context.Kind is EditKind.Field or EditKind.Editable && p.TryGetCaretRect(out _);
        if (!selected && !anyFieldCaret)
        {
            EndTouchSelection(collapse: false);
            return;
        }

        RectF anchor;
        if (selected && TryHandlePositions(p, context, out var start, out var end))
        {
            _startHandle = start;
            _endHandle = end;
            var top = Math.Min(start.Y - start.H, end.Y - end.H);
            var left = Math.Min(start.X, end.X);
            var right = Math.Max(start.X, end.X);
            anchor = new RectF((left * _scale) + OriginX, (top * _scale) + OriginY, Math.Max(1, (right - left) * _scale), Math.Max(1, (Math.Max(start.Y, end.Y) - top) * _scale));
        }
        else if (p.TryGetCaretRect(out var caret))
        {
            _startHandle = _endHandle = ((float)caret.X, (float)(caret.Y + caret.Height), (float)caret.Height);
            anchor = new RectF((float)(caret.X * _scale) + OriginX, (float)(caret.Y * _scale) + OriginY, 1, (float)(caret.Height * _scale));
        }
        else
        {
            return;
        }

        _hasRange = selected;
        var actions = AvailableEdit(context) & (EditActions.Cut | EditActions.Copy | EditActions.Paste | EditActions.SelectAll);
        TouchMenu = _touchMenuVisible && !_handleDragging ? new TouchMenuState(actions, anchor, selected && context.Kind != EditKind.None) : null;
    }

    private bool _hasRange;

    // What the page reported for selection changes made while this code measured or moved a field's caret. They have no input of their own to
    // carry the outcome, and a field that is not repainted keeps showing the old caret and no highlight, so the next Apply folds them in.
    private InputOutcome _quietOutcome;

    private void Quiet(InputOutcome outcome) => _quietOutcome |= outcome;

    // Where the selection starts and ends as the handles stand: (x, bottom of the line, line height) in CSS pixels.
    private bool TryHandlePositions(InteractivePage p, EditContext c, out (float X, float Y, float H) start, out (float X, float Y, float H) end)
    {
        start = end = default;
        if (c.Kind == EditKind.Field)
        {
            if (!p.GetSelection(c.Control, out var a, out var b) || a == b)
            {
                return false;
            }

            var (lo, hi) = (Math.Min(a, b), Math.Max(a, b));
            if (!CaretAt(p, c.Control, lo, out start) || !CaretAt(p, c.Control, hi, out end))
            {
                Quiet(p.SetSelection(c.Control, a, b));
                return false;
            }

            Quiet(p.SetSelection(c.Control, a, b));
            return true;
        }

        var rects = new List<RectF>();
        _collectEditable = c.Kind == EditKind.Editable;
        try
        {
            Collect(p, rects);
        }
        finally
        {
            _collectEditable = false;
        }

        if (rects.Count == 0)
        {
            return false;
        }

        var first = rects[0];
        var last = rects[^1];
        start = (first.X, first.Y + first.Height, first.Height);
        end = (last.X + last.Width, last.Y + last.Height, last.Height);
        return true;
    }

    private bool CaretAt(InteractivePage p, Node field, int offset, out (float X, float Y, float H) caret)
    {
        caret = default;
        Quiet(p.SetSelection(field, offset, offset));
        if (!p.TryGetCaretRect(out var r))
        {
            return false;
        }

        caret = ((float)r.X, (float)(r.Y + r.Height), (float)r.Height);
        return true;
    }

    /// <summary>Ends the touch selection: the handles and the menu go. With <paramref name="collapse"/> the selection collapses too (after Copy, Cut or Paste).</summary>
    internal void EndTouchSelection(bool collapse)
    {
        if (!_touchSelecting && TouchMenu is null)
        {
            return;
        }

        _touchSelecting = false;
        _touchMenuVisible = false;
        _handleDragging = false;
        TouchMenu = null;
        if (collapse && Interactive is { } p)
        {
            var c = EditContextNow();
            if (c.Kind == EditKind.Field && p.GetSelection(c.Control, out var a, out var b) && a != b)
            {
                Quiet(p.SetSelection(c.Control, Math.Max(a, b), Math.Max(a, b)));
            }
            else if (c.Kind is EditKind.Editable or EditKind.Text)
            {
                p.CollapseSelectionToEnd();
            }
        }

        _selectionDirty = true;
        _changed = true;
    }

    /// <summary>The finger that tapped a field's caret (no selection): the Paste menu comes up there, as Android's insertion handle and iOS's caret menu do.</summary>
    private void TapOnCaret(InteractivePage p, double cx, double cy)
    {
        var focus = p.FocusedElement;
        if (focus.IsNull || !focus.Equals(_focusedAtTouchDown) || !IsTextField(p, focus) || !p.TryGetCaretRect(out var caret)
            || !p.GetSelection(focus, out var a, out var b) || a != b || p.GetAttribute(focus, "readonly") is not null)
        {
            return;
        }

        if (Math.Abs(cx - caret.X) > HandleReach || cy < caret.Y - HandleReach || cy > caret.Y + caret.Height + HandleReach)
        {
            return;
        }

        if (string.IsNullOrEmpty(Clipboard?.GetText()))
        {
            return;
        }

        _touchSelecting = true;
        _touchControl = focus;
        _touchMenuVisible = true;
        RefreshTouchSelection(p);
    }

    private bool HandleHit(double cx, double cy)
    {
        if (!_touchSelecting || !_hasRange)
        {
            return false;
        }

        return Near(_startHandle, cx, cy) || Near(_endHandle, cx, cy);

        static bool Near((float X, float Y, float H) h, double x, double y)
        {
            var dx = x - h.X;
            var dy = y - (h.Y + HandleRadius);
            return (dx * dx) + (dy * dy) <= HandleReach * HandleReach;
        }
    }

    private void BeginHandleDrag(InteractivePage p, double cx, double cy)
    {
        // The handle nearer the finger moves; the other end stays as the selection's anchor.
        var toStart = Math.Pow(cx - _startHandle.X, 2) + Math.Pow(cy - (_startHandle.Y + HandleRadius), 2);
        var toEnd = Math.Pow(cx - _endHandle.X, 2) + Math.Pow(cy - (_endHandle.Y + HandleRadius), 2);
        _handleStartMoving = toStart <= toEnd;
        _handleDragging = true;
        TouchMenu = null;
        var c = EditContextNow();
        if (c.Kind == EditKind.Field && p.GetSelection(c.Control, out var a, out var b))
        {
            var (lo, hi) = (Math.Min(a, b), Math.Max(a, b));
            _handleAnchorOffset = _handleStartMoving ? hi : lo;
            // The fixed end stays; the finger's moves choose the other end by offset (see DragHandle).
        }
        else if (p.TryGetSelectionRange(out var sn, out var so, out var en, out var eo))
        {
            _handleAnchorNode = _handleStartMoving ? en : sn;
            _handleAnchorOffset = _handleStartMoving ? eo : so;
        }

        Apply(InputOutcome.None);
    }

    private void DragHandle(InteractivePage p, double cx, double cy, bool done)
    {
        if (!_handleDragging)
        {
            if (done)
            {
                // A touch on a handle that never moved leaves the selection as it is and brings the menu back.
                _touchMenuVisible = true;
                RefreshTouchSelection(p);
                Apply(InputOutcome.None);
                return;
            }

            BeginHandleDrag(p, cx, cy);
        }

        // The handle hangs below the line: the finger's point is the text just above it.
        var ty = cy - (HandleRadius + 2);
        var c = EditContextNow();
        if (c.Kind == EditKind.Field)
        {
            var box = p.Layout.GetBoundingClientRect(c.Control);
            var x = Math.Clamp(cx, box.X, box.X + box.Width);
            var y = Math.Clamp(ty, box.Y, box.Y + box.Height - 1);
            if (p.TextControlCaretFromPoint(x, y, out var hitControl, out var offset) && hitControl.Equals(c.Control))
            {
                Quiet(p.SetSelection(c.Control, Math.Min(offset, _handleAnchorOffset), Math.Max(offset, _handleAnchorOffset)));
            }
        }
        else if (TextPositionNear(p, cx, ty, out var text, out var offset) && !_handleAnchorNode.IsNull)
        {
            p.SetBaseAndExtent(_handleAnchorNode, _handleAnchorOffset, text, offset);
            KeepAllElementsWhole(p);
        }

        _selectionDirty = true;
        if (done)
        {
            _handleDragging = false;
            _touchMenuVisible = true;
        }

        RefreshTouchSelection(p);
        Apply(InputOutcome.None);
    }

    // ---- drawing -----------------------------------------------------------------------------------------------------------------------

    private void AddHandleRects(List<RectF> into)
    {
        if (!_touchSelecting || !_hasRange)
        {
            return;
        }

        foreach (var h in new[] { _startHandle, _endHandle })
        {
            into.Add(new RectF(h.X - 1, h.Y - h.H, 2, h.H));
            into.Add(new RectF(h.X - HandleRadius, h.Y, HandleRadius * 2, HandleRadius * 2));
        }
    }

    private void DrawHandles(DisplayList list, ref ulong id)
    {
        if (!_touchSelecting || !_hasRange)
        {
            return;
        }

        foreach (var h in new[] { _startHandle, _endHandle })
        {
            list.FillRect(new ItemId(id++), new RectF(h.X - 1, h.Y - h.H, 2, h.H), HandleColor);
            list.FillRoundedRect(new ItemId(id++), new RectF(h.X - HandleRadius, h.Y, HandleRadius * 2, HandleRadius * 2), CornerRadii.Uniform(HandleRadius), HandleColor);
        }
    }
}
