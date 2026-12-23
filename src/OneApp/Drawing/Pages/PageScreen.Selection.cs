using System.Text;
using OneRender;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// Selecting static page text with the pointer and copying it. The engine keeps the document selection (the Selection API) and answers where a
// point falls in the text; it paints and edits only the selection inside text controls and editing hosts. Everything about plain page text lives
// here: starting and extending the selection from the pointer, what text a selection means, painting it, and the copy shortcut.
internal sealed partial class PageScreen
{
    // The selected page text is painted by the engine from the page's ::selection rules (browsers' blue with white glyphs without one); the overlay
    // here carries only the touch handles.

    private const double MultiClickMilliseconds = 500;
    private const double MultiClickDistance = 4;
    private const int MaxWalkedNodes = 400_000;

    private readonly RetainedDisplayList _overlay = new();
    private bool _selectionRepaint;
    private readonly List<RectF> _scratchHandles = [];
    private readonly List<RectF> _overlayHandles = [];
    private readonly Dictionary<int, bool> _blockCache = [];
    private readonly Dictionary<int, (bool Clips, Rect Box)> _clipCache = [];
    private Rect[]? _rectBuffer;
    private bool _selecting;
    private bool _selectionDirty;
    private int _clickCount;
    private double _clickTime = double.NegativeInfinity;
    private float _clickX;
    private float _clickY;

    /// <summary>The system clipboard the page copies to and pastes from; null leaves copy and paste inert. Applied to each page this screen creates.</summary>
    internal ITextClipboard? Clipboard
    {
        get => _clipboard;
        set
        {
            _clipboard = value;
            if (Interactive is { } p)
            {
                p.Clipboard = value;
            }
        }
    }

    private ITextClipboard? _clipboard;

    /// <summary>What the touch selection handles are drawn from, or null when none is shown. It is drawn over the page's own list.</summary>
    internal DisplayList? Overlay { get; private set; }

    internal UserSelect UsedUserSelect(Node element) => Interactive is { } p ? UserSelectResolver.Used(p, element) : UserSelect.Text;

    // ---- the pointer ------------------------------------------------------------------------------------------------------------------

    /// <summary>Called after the page took a pointer press. Starts a selection when the press is on selectable text and nothing took it.</summary>
    private static bool IsInsideDraggable(Node n)
    {
        for (var e = n; !e.IsNull; e = e.Parent)
        {
            if (e.IsElement && e.GetAttribute("draggable") == "true")
            {
                return true;
            }
        }

        return false;
    }

    private void SelectionPress(InteractivePage p, float x, float y, KeyModifiers modifiers, InputOutcome outcome)
    {
        _selecting = false;
        if ((outcome & InputOutcome.DefaultPrevented) != 0)
        {
            return;
        }

        double cx = Cx(x), cy = Cy(y);
        if (p.HitsScrollbar(cx, cy))
        {
            // A press on a scrollbar (the page's or a scroller's) scrolls and leaves the selection alone, and the drag that follows moves the thumb
            // instead of extending a selection, as in a browser.
            return;
        }

        var hit = p.ElementFromPoint(cx, cy);
        if (IsInsideDraggable(hit))
        {
            // HTML: a press on a draggable element starts a drag, not a text selection.
            _selecting = false;
            return;
        }

        var control = hit.IsNull ? default : ControlOf(p, hit);
        if (!control.IsNull)
        {
            // Pressing a text field moves the selection into it. A button or a select leaves the page selection alone, as in a browser.
            if (control.LocalName is "input" or "textarea")
            {
                p.RemoveSelection();
            }

            return;
        }

        var shift = (modifiers & KeyModifiers.Shift) != 0;
        var near = Math.Abs(x - _clickX) <= MultiClickDistance && Math.Abs(y - _clickY) <= MultiClickDistance && _now - _clickTime <= MultiClickMilliseconds;
        _clickCount = near ? Math.Min(_clickCount + 1, 3) : 1;
        _clickTime = _now;
        _clickX = x;
        _clickY = y;
        if (!p.CaretPositionFromPoint(cx, cy, out var text, out var offset))
        {
            // A click on nothing clears the selection; Shift keeps it.
            if (!shift)
            {
                p.RemoveSelection();
            }

            return;
        }

        var parent = text.Parent;
        var used = UsedUserSelect(parent);
        if (used == UserSelect.None || InEditingHost(p, parent))
        {
            // The text opts out: a press on it neither selects nor clears (a toolbar can be clicked without losing what was selected). A press on
            // blank space that only snapped to such text is a click on nothing.
            if (!shift && !IsWithin(hit, parent))
            {
                p.RemoveSelection();
            }

            return;
        }

        if (used == UserSelect.All)
        {
            // A press into an `all` element selects all of it, and a drag from there keeps it whole. Shift extends the current selection instead.
            _selecting = true;
            if (shift && p.DocumentSelection.RangeCount > 0)
            {
                p.ExtendSelection(text, offset);
                KeepAllElementsWhole(p);
            }
            else
            {
                p.SelectAllChildren(OutermostAll(parent));
            }

            return;
        }

        _selecting = true;
        switch (_clickCount)
        {
            case 2:
                var (from, to) = WordAt(text.Data, offset, IsOverCharacterAt(p, text, offset, cx, cy));
                p.SetBaseAndExtent(text, from, text, to);
                break;
            case 3:
                SelectBlock(p, text);
                break;
            default:
                if (shift && p.DocumentSelection.RangeCount > 0)
                {
                    p.ExtendSelection(text, offset);
                    KeepAllElementsWhole(p);
                }
                else
                {
                    p.CollapseSelection(text, offset);
                }

                break;
        }
    }

    /// <summary>Called for a pointer move while a selection drag is on: moves the selection's focus to the text under the pointer.</summary>
    private void SelectionDrag(InteractivePage p, float x, float y)
    {
        if (p.IsDragging)
        {
            // A drag the page runs (HTML drag and drop) moves nothing in the selection.
            return;
        }

        double cx = Cx(x), cy = Cy(y);
        if (!TextPositionNear(p, cx, cy, out var text, out var offset))
        {
            return;
        }

        if (p.DocumentSelection.RangeCount == 0)
        {
            return;
        }

        p.ExtendSelection(text, offset);
        KeepAllElementsWhole(p);
    }

    // CSS UI 4 §6.1: a selection that reaches into a `user-select: all` element, at either end, includes the whole element. After the engine has
    // moved the focus to a text position, pull an end that sits inside such an element out to the element's edge on the side the selection grows.
    private void KeepAllElementsWhole(InteractivePage p)
    {
        var s = p.DocumentSelection;
        if (s.RangeCount == 0 || s.IsCollapsed)
        {
            return;
        }

        var anchorAll = AllElementOf(s.AnchorNode);
        var focusAll = AllElementOf(s.FocusNode);
        if (anchorAll.IsNull && focusAll.IsNull)
        {
            return;
        }

        if (!anchorAll.IsNull && anchorAll.Equals(focusAll))
        {
            p.SelectAllChildren(anchorAll);
            return;
        }

        var backward = s.IsBackward;
        var (an, ao) = anchorAll.IsNull ? (s.AnchorNode, s.AnchorOffset) : (anchorAll, backward ? ChildCount(anchorAll) : 0);
        var (fn, fo) = focusAll.IsNull ? (s.FocusNode, s.FocusOffset) : (focusAll, backward ? 0 : ChildCount(focusAll));
        p.SetBaseAndExtent(an, ao, fn, fo);
    }

    // The outermost `user-select: all` element a selection boundary node is in (the node itself when it is such an element), or the null node.
    private Node AllElementOf(Node node)
    {
        var element = node.Kind == NodeKind.Element ? node : node.Parent;
        return !element.IsNull && element.Kind == NodeKind.Element && UsedUserSelect(element) == UserSelect.All ? OutermostAll(element) : default;
    }

    private static int ChildCount(Node element)
    {
        var n = 0;
        for (var c = element.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            n++;
        }

        return n;
    }

    // The text position under a point; over blank space beside a line (past its end or before its start) the nearest position on that line, as
    // a drag past the end of a line selects to its end.
    private static bool TextPositionNear(InteractivePage p, double x, double y, out Node text, out int offset)
    {
        if (p.CaretPositionFromPoint(x, y, out text, out offset))
        {
            return true;
        }

        for (var step = 1; step <= 48; step++)
        {
            if (p.CaretPositionFromPoint(x - (step * 8), y, out text, out offset))
            {
                return true;
            }
        }

        for (var step = 1; step <= 48; step++)
        {
            if (p.CaretPositionFromPoint(x + (step * 8), y, out text, out offset))
            {
                return true;
            }
        }

        return false;
    }

    // The nearest element a press belongs to that keeps its own selection: a form control, or an editing host.
    private static Node ControlOf(InteractivePage p, Node element)
    {
        for (var n = element; !n.IsNull; n = n.Parent)
        {
            if (n.Kind != NodeKind.Element)
            {
                continue;
            }

            if (UserSelectResolver.IsControl(n.LocalName) || IsEditingAttribute(p, n))
            {
                return n;
            }
        }

        return default;
    }

    private static bool IsEditingAttribute(InteractivePage p, Node element) =>
        p.GetAttribute(element, "contenteditable") is { } v && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase);

    private static bool InEditingHost(InteractivePage p, Node node)
    {
        for (var n = node; !n.IsNull; n = n.Parent)
        {
            if (n.Kind == NodeKind.Element && IsEditingAttribute(p, n))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWithin(Node node, Node ancestor)
    {
        for (var n = node; !n.IsNull; n = n.Parent)
        {
            if (n.Equals(ancestor))
            {
                return true;
            }
        }

        return false;
    }

    private Node OutermostAll(Node element)
    {
        var top = element;
        for (var n = element.Parent; !n.IsNull && n.Kind == NodeKind.Element && UsedUserSelect(n) == UserSelect.All; n = n.Parent)
        {
            top = n;
        }

        return top;
    }

    private void SelectBlock(InteractivePage p, Node text)
    {
        var block = BlockOf(p, text);
        if (block.IsNull || block.LocalName is "body" or "html")
        {
            p.SetBaseAndExtent(text, 0, text, text.Data.Length);
            return;
        }

        var children = 0;
        for (var c = block.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            children++;
        }

        p.SetBaseAndExtent(block, 0, block, children);
    }

    // Whether the point is on the character that follows a caret position, which is then what a double click picks, punctuation included.
    private bool IsOverCharacterAt(InteractivePage p, Node text, int offset, double x, double y)
    {
        var data = text.Data;
        if (offset >= data.Length || char.IsWhiteSpace(data[offset]))
        {
            return false;
        }

        var end = offset + (offset + 1 < data.Length && char.IsSurrogatePair(data[offset], data[offset + 1]) ? 2 : 1);
        var boxes = _rectBuffer ??= new Rect[256];
        var count = Math.Min(p.Layout.GetRangeClientRects(text, offset, text, end, boxes), boxes.Length);
        for (var i = 0; i < count; i++)
        {
            var r = boxes[i];
            if (x >= r.X && x <= r.X + r.Width && y >= r.Y && y <= r.Y + r.Height)
            {
                return true;
            }
        }

        return false;
    }

    // The word under a caret position. A caret between two characters belongs to the one that is part of a word, so a press on the right half of a
    // word's last letter still picks that word. When the pointer is on the
    // character after the caret, that character decides.
    internal static (int From, int To) WordAt(ReadOnlySpan<char> s, int offset, bool onNext = false)
    {
        if (s.Length == 0)
        {
            return (0, 0);
        }

        offset = Math.Clamp(offset, 0, s.Length);
        int at;
        if (offset < s.Length && (onNext || IsWordChar(s, offset)))
        {
            at = offset;
        }
        else if (offset > 0 && IsWordChar(s, offset - 1))
        {
            at = offset - 1;
        }
        else
        {
            at = offset < s.Length ? offset : offset - 1;
        }

        var kind = Kind(s, at);
        var from = at;
        var to = at + 1;
        while (from > 0 && Kind(s, from - 1) == kind)
        {
            from--;
        }

        while (to < s.Length && Kind(s, to) == kind)
        {
            to++;
        }

        return (from, to);

        static int Kind(ReadOnlySpan<char> t, int i) => IsWordChar(t, i) ? ScriptRun(t[i]) : char.IsWhiteSpace(t[i]) ? 1 : 2;

        // Japanese text is cut where its writing systems change (kanji, hiragana, katakana), the nearest a word list-free rule gets to a dictionary's words.
        static int ScriptRun(char ch) => ch switch
        {
            >= '\u3040' and <= '\u309F' => 10,
            >= '\u30A0' and <= '\u30FF' or >= '\uFF66' and <= '\uFF9F' => 11,
            >= '\u4E00' and <= '\u9FFF' or >= '\u3400' and <= '\u4DBF' => 12,
            _ => 0,
        };
    }

    private static bool IsWordChar(ReadOnlySpan<char> s, int i)
    {
        var c = s[i];
        if (char.IsLetterOrDigit(c) || c == '_')
        {
            return true;
        }

        if (i == 0 || i + 1 >= s.Length)
        {
            return false;
        }

        // As Chrome breaks words: an apostrophe between letters belongs to the word (don't), and so does a full stop, a comma or a semicolon between digits
        // (3.14, 1,000). A full stop between letters does not: double-clicking "example" in example.com selects "example", not the host.
        var before = s[i - 1];
        var after = s[i + 1];
        if (c is '\'' or '\u2019' or '\u2018' && char.IsLetter(before) && char.IsLetter(after))
        {
            return true;
        }

        return c is '.' or ',' or ';' or '\u2024' or '\uFF0E' && char.IsDigit(before) && char.IsDigit(after);
    }

    // ---- the keyboard -----------------------------------------------------------------------------------------------------------------

    /// <summary>Whether a key press is the platform's copy shortcut: Ctrl+C, or Cmd+C on macOS.</summary>
    internal static bool IsCopyChord(string key, KeyModifiers modifiers, bool mac) => IsChord(key, "c", modifiers, mac);

    /// <summary>Whether a key press is the platform's select-all shortcut: Ctrl+A, or Cmd+A on macOS.</summary>
    internal static bool IsSelectAllChord(string key, KeyModifiers modifiers, bool mac) => IsChord(key, "a", modifiers, mac);

    private static bool IsChord(string key, string letter, KeyModifiers modifiers, bool mac)
    {
        var command = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        var other = mac ? KeyModifiers.Control : KeyModifiers.Meta;
        return string.Equals(key, letter, StringComparison.OrdinalIgnoreCase)
            && (modifiers & command) != 0
            && (modifiers & (other | KeyModifiers.Alt | KeyModifiers.Shift)) == 0;
    }

    // True when no editable element has the keyboard: the shortcut then acts on the page's own selection.
    private static bool PageOwnsShortcut(InteractivePage p) => p.FocusedElement.IsNull || !p.TryGetCaretRect(out _);

    /// <summary>Called after the page has seen a key press that nothing cancelled: Ctrl/Cmd+C copies the page selection, Ctrl/Cmd+A selects the page.</summary>
    private InputOutcome SelectionKey(InteractivePage p, string key, KeyModifiers modifiers)
    {
        var mac = OperatingSystem.IsMacOS();
        if (IsCopyChord(key, modifiers, mac) && PageOwnsShortcut(p))
        {
            CopySelection();
        }
        else if (IsSelectAllChord(key, modifiers, mac) && PageOwnsShortcut(p))
        {
            SelectAllText();
        }
        else if (!mac && key == "Insert" && (modifiers & (KeyModifiers.Alt | KeyModifiers.Meta)) == 0)
        {
            // The older Windows and Linux clipboard keys: Ctrl+Insert copies, Shift+Insert pastes (Shift+Delete cuts, which the engine already does).
            var c = EditContextNow();
            if (modifiers == KeyModifiers.Control)
            {
                PerformEdit(EditActions.Copy);
            }
            else if (modifiers == KeyModifiers.Shift && c.Kind is EditKind.Field or EditKind.Editable && !c.ReadOnly)
            {
                PerformEdit(EditActions.Paste);
            }
        }

        return InputOutcome.None;
    }

    /// <summary>
    /// Copies the page's selected text to the clipboard the way the shortcut does: a cancelable <c>copy</c> event first, and nothing is put on the
    /// clipboard when a listener cancels it. True when text was copied.
    /// </summary>
    internal bool CopySelection()
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var text = SelectedText();
        if (text.Length == 0)
        {
            return false;
        }

        var target = p.DocumentSelection.FocusNode;
        while (!target.IsNull && target.Kind != NodeKind.Element)
        {
            target = target.Parent;
        }

        // A real clipboard event, as the engine fires for a field: its data starts empty, and a listener that cancels the event decides what lands
        // on the clipboard, in every format it set (Clipboard API and events).
        var data = new DataTransfer();
        var e = new OneRender.Interaction.ClipboardEvent("copy", data);
        var proceed = p.Events.Dispatch(e, target.IsNull ? p.DocumentTarget : EventTarget.Of(target));
        Apply(InputOutcome.None);
        if (proceed && !e.DefaultPrevented)
        {
            Clipboard?.SetText(text);
            return Clipboard is not null;
        }

        if (Clipboard is null || data.Types.Count == 0 && data.Files.Count == 0)
        {
            return false;
        }

        if (Clipboard is IDataClipboard system)
        {
            system.Write(data);
        }
        else if (data.GetData("text/plain") is { Length: > 0 } plain)
        {
            Clipboard.SetText(plain);
        }

        return true;
    }

    /// <summary>Selects all the selectable text of the page.</summary>
    internal void SelectAllText()
    {
        if (Interactive is { } p)
        {
            p.SelectAllChildren(p.Page.Document.Root);
            Apply(InputOutcome.None);
        }
    }

    /// <summary>Clears the page's text selection. True when there was one.</summary>
    internal bool ClearSelection()
    {
        if (Interactive is not { } p)
        {
            return false;
        }

        var had = p.DocumentSelection.RangeCount > 0;
        p.RemoveSelection();
        Apply(InputOutcome.None);
        return had;
    }

    // ---- what a selection means ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The page's selected text as a person would copy it: text of the selected, rendered, selectable nodes with white space collapsed as the page
    /// shows it, a line break between blocks (a blank line around a paragraph) and a tab between table cells. Empty when nothing is selected.
    /// </summary>
    internal string SelectedText() => Interactive is { } p ? Collect(p, null) : "";

    // Walks the selection in tree order. Returns its text and, when asked, the rectangles of the glyphs it covers (CSS px of the viewport, clipped
    // to the viewport and to scrolling ancestors).
    private string Collect(InteractivePage p, List<RectF>? rects)
    {
        if (!p.TryGetSelectionRange(out var start, out var startOffset, out var end, out var endOffset) || (start.Equals(end) && startOffset == endOffset))
        {
            return "";
        }

        var layout = p.Layout;
        _blockCache.Clear();
        _clipCache.Clear();
        _rectBuffer ??= new Rect[256];
        var sb = new StringBuilder();
        var any = false;
        var previousBlock = default(Node);
        var endsAtNodeEnd = false;
        var walked = 0;
        for (var n = FirstNodeOf(start, startOffset); !n.IsNull && walked++ < MaxWalkedNodes; n = NextInTree(n))
        {
            if (n.Kind == NodeKind.Element)
            {
                if (n.LocalName == "br" && any && p.SelectionContainsNode(n, false) && !Excluded(p, n.Parent))
                {
                    sb.Append('\n');
                }

                continue;
            }

            if (n.Kind != NodeKind.Text)
            {
                continue;
            }

            if (!p.SelectionContainsNode(n, true))
            {
                break;
            }

            var data = n.Data;
            var from = n.Equals(start) ? Math.Clamp(startOffset, 0, data.Length) : 0;
            var to = n.Equals(end) ? Math.Clamp(endOffset, 0, data.Length) : data.Length;
            var parent = n.Parent;
            if (to <= from || Excluded(p, parent))
            {
                continue;
            }

            var count = layout.GetRangeClientRects(n, from, n, to, _rectBuffer);
            if (count == 0)
            {
                // No box: display:none, or white space the page collapsed away.
                continue;
            }

            if (rects is not null)
            {
                for (var i = 0; i < count; i++)
                {
                    AddClipped(p, parent, _rectBuffer[i], rects);
                }
            }

            var block = BlockOf(p, n);
            var blockChanged = any && !block.Equals(previousBlock);
            if (blockChanged)
            {
                while (sb.Length > 0 && sb[^1] == ' ')
                {
                    sb.Length--;
                }

                sb.Append(Separator(previousBlock, block));
            }

            AppendPiece(sb, data.Slice(from, to - from), WhiteSpaceOf(p, parent), atBoundary: (!any || blockChanged) && from == 0);
            endsAtNodeEnd = to == data.Length;
            previousBlock = block;
            any = true;
        }

        if (endsAtNodeEnd)
        {
            while (sb.Length > 0 && sb[^1] == ' ')
            {
                sb.Length--;
            }
        }

        return sb.ToString();
    }

    private bool Excluded(InteractivePage p, Node element)
    {
        if (UsedUserSelect(element) == UserSelect.None || (!_collectEditable && InEditingHost(p, element)))
        {
            return true;
        }

        for (var n = element; !n.IsNull; n = n.Parent)
        {
            if (n.Kind == NodeKind.Element && UserSelectResolver.HoldsControlInternals(n.LocalName))
            {
                return true;
            }
        }

        return false;
    }

    // The first node, in tree order, that a range starting at a point can include.
    private static Node FirstNodeOf(Node container, int offset)
    {
        if (container.Kind == NodeKind.Text || container.Kind == NodeKind.Comment)
        {
            return container;
        }

        var child = container.FirstChild;
        for (var i = 0; i < offset && !child.IsNull; i++)
        {
            child = child.NextSibling;
        }

        return child.IsNull ? AfterSubtree(container) : child;
    }

    private static Node NextInTree(Node n)
    {
        var child = n.FirstChild;
        return child.IsNull ? AfterSubtree(n) : child;
    }

    private static Node AfterSubtree(Node n)
    {
        for (var c = n; !c.IsNull; c = c.Parent)
        {
            var next = c.NextSibling;
            if (!next.IsNull)
            {
                return next;
            }
        }

        return default;
    }

    // Whether the white space of this node's text collapses (normal), keeps its line breaks only (pre-line) or stays as written (pre).
    private enum Collapse { Collapse, Lines, Preserve }

    private static Collapse WhiteSpaceOf(InteractivePage p, Node element)
    {
        var styled = p.Page.Styled.FindBySource(element.Index);
        return styled.IsValid ? ComputedStyleSerializer.Get(styled, "white-space-collapse") switch
        {
            "preserve" or "preserve-spaces" or "break-spaces" => Collapse.Preserve,
            "preserve-breaks" => Collapse.Lines,
            _ => Collapse.Collapse,
        } : Collapse.Collapse;
    }

    private static void AppendPiece(StringBuilder sb, ReadOnlySpan<char> piece, Collapse mode, bool atBoundary)
    {
        var start = sb.Length;
        var lastSpace = false;
        foreach (var raw in piece)
        {
            var c = raw;
            if (mode == Collapse.Preserve)
            {
                if (c == '\r')
                {
                    continue;
                }

                sb.Append(c);
                continue;
            }

            if (c == '\n' && mode == Collapse.Lines)
            {
                while (sb.Length > start && sb[^1] == ' ')
                {
                    sb.Length--;
                }

                sb.Append('\n');
                lastSpace = true;
                continue;
            }

            if (c is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                if (!lastSpace)
                {
                    sb.Append(' ');
                }

                lastSpace = true;
                continue;
            }

            sb.Append(c);
            lastSpace = false;
        }

        // A space the page collapses away: at the start of a line, or after a space or break that was already written.
        if (mode != Collapse.Preserve && sb.Length > start && sb[start] == ' ' && (atBoundary || (start > 0 && sb[start - 1] is ' ' or '\n' or '\t')))
        {
            sb.Remove(start, 1);
        }
    }

    private static string Separator(Node previous, Node current)
    {
        if (previous.Kind == NodeKind.Element && current.Kind == NodeKind.Element)
        {
            if (previous.LocalName is "td" or "th" && current.LocalName is "td" or "th" && previous.Parent.Equals(current.Parent))
            {
                return "\t";
            }

            if (previous.LocalName == "p")
            {
                return "\n\n";
            }
        }

        return "\n";
    }

    // The nearest ancestor that is not inline: the block the text sits in.
    private Node BlockOf(InteractivePage p, Node text)
    {
        for (var el = text.Parent; !el.IsNull; el = el.Parent)
        {
            if (el.Kind != NodeKind.Element)
            {
                continue;
            }

            if (!_blockCache.TryGetValue(el.Index, out var isBlock))
            {
                var styled = p.Page.Styled.FindBySource(el.Index);
                var display = styled.IsValid ? ComputedStyleSerializer.Get(styled, "display") ?? "block" : "block";
                isBlock = !display.StartsWith("inline", StringComparison.Ordinal) && display != "contents";
                _blockCache[el.Index] = isBlock;
            }

            if (isBlock)
            {
                return el;
            }
        }

        return default;
    }

    // ---- the highlight ----------------------------------------------------------------------------------------------------------------

    private void AddClipped(InteractivePage p, Node element, Rect r, List<RectF> into)
    {
        double left = r.X, top = r.Y, right = r.X + r.Width, bottom = r.Y + r.Height;
        var (vw, vh) = Viewport;
        left = Math.Max(left, 0);
        top = Math.Max(top, 0);
        right = Math.Min(right, vw);
        bottom = Math.Min(bottom, vh);
        for (var el = element; !el.IsNull && right > left && bottom > top; el = el.Parent)
        {
            if (el.Kind != NodeKind.Element)
            {
                continue;
            }

            if (!_clipCache.TryGetValue(el.Index, out var clip))
            {
                var styled = p.Page.Styled.FindBySource(el.Index);
                var clips = styled.IsValid
                    && (ComputedStyleSerializer.Get(styled, "overflow-x") is { } x && x != "visible"
                        || ComputedStyleSerializer.Get(styled, "overflow-y") is { } y && y != "visible");
                clip = (clips, clips ? p.Layout.GetBoundingClientRect(el) : default);
                _clipCache[el.Index] = clip;
            }

            if (clip.Clips)
            {
                left = Math.Max(left, clip.Box.X);
                top = Math.Max(top, clip.Box.Y);
                right = Math.Min(right, clip.Box.X + clip.Box.Width);
                bottom = Math.Min(bottom, clip.Box.Y + clip.Box.Height);
            }
        }

        if (right > left && bottom > top)
        {
            into.Add(new RectF((float)left, (float)top, (float)(right - left), (float)(bottom - top)));
        }
    }

    // Brings the touch handles up to date after an input or a clock step. Does the work only when the selection changed or the page moved under it.
    private void UpdateSelectionOverlay(InteractivePage p, InputOutcome outcome)
    {
        var moved = (outcome & (InputOutcome.Relaid | InputOutcome.Scrolled | InputOutcome.Animated)) != 0;
        if (!_selectionDirty && !moved)
        {
            return;
        }

        _selectionDirty = false;
        if (_touchSelecting)
        {
            RefreshTouchSelection(p);
        }

        _scratchHandles.Clear();
        AddHandleRects(_scratchHandles);
        if (_scratchHandles.SequenceEqual(_overlayHandles))
        {
            return;
        }

        _overlayHandles.Clear();
        _overlayHandles.AddRange(_scratchHandles);
        var list = _overlay.Begin();
        ulong id = 1;
        DrawHandles(list, ref id);
        _overlay.Commit();
        _pending.Add(_overlay.Damage);
        _overlay.ClearDamage();
        Overlay = _overlayHandles.Count > 0 ? _overlay.Current : null;
        _changed = true;
    }

    private void ResetSelectionState()
    {
        _selecting = false;
        _selectionDirty = false;
        _selectionRepaint = false;
        _overlayHandles.Clear();
        _touchSelecting = false;
        _touchMenuVisible = false;
        TouchMenu = null;
        Overlay = null;
        _fullPaint = true;
    }

    private void WatchSelection(InteractivePage p)
    {
        p.Clipboard = Clipboard;
        // The engine paints the selected text with the list, so a change draws the page again (a patch of the fragments it touched).
        p.SelectionChanged += _ =>
        {
            _selectionDirty = true;
            _selectionRepaint = true;
            _changed = true;
        };
    }

    // ---- the cursor -------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The used cursor keyword at a device position. The engine answers <c>auto</c> over any text with the text beam; over text the page does not
    /// let the user select (<c>user-select: none</c>) an automatic cursor is the arrow instead. An explicit <c>cursor</c> is the author's and stays.
    /// </summary>
    internal CursorKind? CursorKindAt(float x, float y)
    {
        if (Interactive is not { } p)
        {
            return null;
        }

        double cx = Cx(x), cy = Cy(y);
        var info = p.GetCursor(cx, cy);
        if (info.Kind == CursorKind.SeResize && info.Url is null && p.IsOverResizeHandle(cx, cy))
        {
            // The engine answers se-resize over a handle. In a right-to-left box the handle is at the bottom left, so the arrow points that way.
            return IsRightToLeft(p, cx, cy) ? CursorKind.SwResize : CursorKind.SeResize;
        }

        if (info.Kind != CursorKind.Text || info.Url is not null)
        {
            return info.Kind;
        }

        var hit = p.ElementFromPoint(cx, cy);
        if (hit.IsNull || ControlOf(p, hit) is { IsNull: false })
        {
            return info.Kind;
        }

        var styled = p.Page.Styled.FindBySource(hit.Index);
        if (styled.IsValid && ComputedStyleSerializer.Get(styled, "cursor") is { } css && css != "auto")
        {
            return info.Kind;
        }

        return UsedUserSelect(hit) == UserSelect.None ? CursorKind.Default : info.Kind;
    }

    // Whether the element under the point (the box that owns a resize handle there, or its text) lays out right to left.
    private static bool IsRightToLeft(InteractivePage p, double cx, double cy)
    {
        var hit = p.ElementFromPoint(cx, cy);
        if (hit.IsNull)
        {
            return false;
        }

        var styled = p.Page.Styled.FindBySource(hit.Index);
        return styled.IsValid && ComputedStyleSerializer.Get(styled, "direction") == "rtl";
    }
}
