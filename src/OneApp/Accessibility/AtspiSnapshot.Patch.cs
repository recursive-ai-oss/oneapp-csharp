using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Accessibility;

// Bringing a picture up to date in place. A look at an app whose pages changed a little does not build everything again: what the page's state
// moved (form text, focus), and what OneHtml says changed in the accessibility tree since the last look, are built again object by object, and
// the change log keeps the objects as they were so the bridges can say what changed. Anything the patch cannot be sure of (tables, links,
// relations, windows coming and going) makes the caller build the whole picture, and says why.
internal sealed partial class AtspiSnapshot
{
    // Past this many restyled elements a change is wide enough that building everything again is no dearer.
    private const int MaxRestyled = 256;

    private const AtspiInterfaces KeepInterfaces = AtspiInterfaces.Selection;

    private AtspiNode? _focusAtStart;

    private sealed class PatchFailed(string reason) : Exception(reason);

    private sealed class WindowPlan
    {
        public required WindowState State;
        public AxChanges? Changes;
        public RestyleResult? Restyle;
        public WorkingSnapshot? To;
        public DocumentChanges? Document;
    }

    // The roles whose objects take part in structures built over the whole tree (tables, selection containers, links composed into text).
    private static bool Special(string? role) =>
        role is "table" or "grid" or "treegrid" or "row" or "rowgroup" or "cell" or "gridcell" or "columnheader" or "rowheader" or "listbox" or "tablist" or "tree" or "menu" or "menubar" or "link";

    /// <summary>
    /// Updates this picture in place from the pages, noting what changed in <paramref name="log"/>. Returns false, leaving the picture as it was, when
    /// it would have to be built again; <paramref name="reason"/> says why. An exception thrown while the picture is being changed leaves it unreliable.
    /// </summary>
    internal bool TryPatch(AtspiChangeLog log, out string reason)
    {
        reason = "";
        var open = _host.Windows.Where(w => !w.IsClosed && w.Page is not null).ToList();
        if (open.Count != Windows.Count)
        {
            reason = "windows came or went";
            return false;
        }

        var anyFocused = _host.Windows.Any(w => !w.IsClosed && w.Window.IsFocused);
        var plans = new List<WindowPlan>();
        foreach (var w in open)
        {
            if (!Windows.TryGetValue(w, out var ws))
            {
                reason = "windows came or went";
                return false;
            }

            var page = w.Page!;
            if (ws.Context.FocusCounts != (w.Window.IsFocused || !anyFocused) || ws.Context.Scale != w.Screen.Size.Scale)
            {
                reason = "a window's focus or scale changed";
                return false;
            }

            if (ws.HasFindBar || w.FindBarForAccessibility() is not null)
            {
                reason = "the find bar is open";
                return false;
            }

            if (page.HasPendingChanges)
            {
                reason = "the page has edits it has not shown";
                return false;
            }

            var plan = new WindowPlan { State = ws };
            if (!ReferenceEquals(page.Page.Document, ws.Tree.Document))
            {
                if (!PlanDocument(w, page, ws, plan, out reason))
                {
                    return false;
                }
            }
            else if (!page.StyleContext.Media.Equals(ws.Tree.Context.Media))
            {
                reason = "the page's media features changed";
                return false;
            }

            plans.Add(plan);
        }

        _patching = true;
        Log = log;
        try
        {
            log.NoteFocus(Focused);
            _focusAtStart = Focused;
            var done = new HashSet<AtspiNode>();
            foreach (var plan in plans)
            {
                ApplyWindow(plan, done);
            }

            ApplyState(done);
        }
        finally
        {
            _patching = false;
            Log = null;
        }

        return true;
    }

    // ---- What OneHtml says changed ----

    private static bool PlanDocument(AppWindow w, InteractivePage page, WindowState ws, WindowPlan plan, out string reason)
    {
        reason = "";
        if (ws.Snapshot is not { } from || page.MutableDocument is not { } md)
        {
            reason = "the page's document is not a mutable document";
            return false;
        }

        var to = md.Snapshot();
        if (!ReferenceEquals(to.Document, page.Page.Document))
        {
            reason = "the page shows another version of its document than the latest";
            return false;
        }

        var changes = md.ChangesSince(from);
        if (changes.IsApproximate)
        {
            reason = "the document's change journal does not reach back";
            return false;
        }

        if (!page.StyleContext.Media.Equals(ws.Tree.Context.Media))
        {
            reason = "the page's media features changed";
            return false;
        }

        var restyle = ws.Context.Styles.Restyle(changes, from, to);
        if (restyle.FullRecompute || restyle.RestyledElements.Count > MaxRestyled)
        {
            reason = "the change restyled most of the page";
            return false;
        }

        var update = ws.Tree.UpdateWithChanges(changes, from, to, restyle);
        var ch = update.Changes;
        if (ch.Moved.Count > 0)
        {
            reason = "an object moved to another parent";
            return false;
        }

        foreach (var c in ch.Changed)
        {
            foreach (var p in c.Properties)
            {
                if (p.Kind is AxChangeKind.Relation or AxChangeKind.Ignored)
                {
                    reason = "an object's relations or visibility to assistive technology changed";
                    return false;
                }
            }

            if (Special(c.Before.Role) || Special(c.After.Role))
            {
                reason = "an object of a table, selection container or link changed";
                return false;
            }
        }

        foreach (var a in ch.Added)
        {
            if (Special(a.Role) || a.Relations.Count > 0 || a.Name.RelatedElements.Count > 0 || a.Description.RelatedElements.Count > 0)
            {
                reason = "an object of a table, selection container or link, or one with relations, appeared";
                return false;
            }
        }

        foreach (var r in ch.Removed)
        {
            if (Special(r.Role) || r.Relations.Count > 0 || r.Name.RelatedElements.Count > 0 || r.Description.RelatedElements.Count > 0)
            {
                reason = "an object of a table, selection container or link, or one with relations, went away";
                return false;
            }
        }

        // An element is named in the picture by its id, so a new id is another object.
        foreach (var a in changes.Attributes)
        {
            foreach (var d in a.Deltas)
            {
                if (d.LocalName == "id")
                {
                    reason = "an element's id changed";
                    return false;
                }
            }
        }

        plan.Changes = ch;
        plan.Restyle = restyle;
        plan.To = to;
        plan.Document = changes;
        return true;
    }

    private void ApplyWindow(WindowPlan plan, HashSet<AtspiNode> done)
    {
        var ws = plan.State;
        var w = ws.Window;
        var log = Log!;
        log.Touch(ws.Frame);
        log.Touch(ws.Document);
        if (plan.Changes is not { } ch || plan.To is not { } to || plan.Restyle is not { } restyle || plan.Document is not { } changes)
        {
            FillFrame(w, ws.Frame, ws.Document, ws.Tree);
            return;
        }

        var tree = ch.After;
        var ctx = ws.Context with { Styles = restyle.Styles };
        FillFrame(w, ws.Frame, ws.Document, tree);

        // Objects whose children changed get their list of children worked out again. The element that holds a change is the nearest one the picture shows.
        var parents = new Dictionary<AtspiNode, AxNode>();
        void Rebuild(AxNode at)
        {
            var exposed = ExposedAncestor(at);
            if (exposed is null)
            {
                return;
            }

            var holder = exposed.Kind == AxNodeKind.Document ? ws.Document : ById.GetValueOrDefault(_idOf(ElementKey(exposed, ctx)));
            if (holder is null)
            {
                throw new PatchFailed("an object that holds a change is not in the picture");
            }

            if ((holder.Interfaces & (AtspiInterfaces.Hypertext | AtspiInterfaces.Table)) != 0)
            {
                throw new PatchFailed("the object holding the change shows links in its text or is a table");
            }

            parents[holder] = exposed;
        }

        foreach (var l in ch.ChildLists)
        {
            Rebuild(l.After);
        }

        // An element named from its content shows no text objects of its own, so a change of where its name comes from changes its children too.
        foreach (var c in ch.Changed)
        {
            if (c.After.Kind == AxNodeKind.Element && c.Before.Name.Source != c.After.Name.Source)
            {
                Rebuild(c.After);
            }
            else if (c.After.Kind == AxNodeKind.Text)
            {
                var up = ExposedAncestor(c.After);
                var parentDom = up is { Kind: AxNodeKind.Element } ? up.DomNode : default;
                var holder = up is null ? null : up.Kind == AxNodeKind.Document ? ws.Document : ById.GetValueOrDefault(_idOf(ElementKey(up, ctx)));
                var exists = holder is not null && _byDom.ContainsKey((w, SourceKey(w, c.After.DomNode)));
                if (holder is not null && exists != (TextWanted(c.After, parentDom, ctx) is not null))
                {
                    Rebuild(c.After);
                }
            }
        }

        foreach (var (holder, axHolder) in parents)
        {
            RebuildChildren(ws, ctx, holder, axHolder);
            var touched = holder;
            for (var p = touched; p is not null; p = p.Parent)
            {
                var wants = SelectionItems(p).Count > 0;
                if (wants != ((p.Interfaces & AtspiInterfaces.Selection) != 0))
                {
                    log.Touch(p);
                    p.Interfaces = wants ? p.Interfaces | AtspiInterfaces.Selection : p.Interfaces & ~AtspiInterfaces.Selection;
                }
            }
        }

        // Objects whose own properties changed, whose style changed, or whose attributes were set.
        var dirty = new List<AxNode>();
        foreach (var c in ch.Changed)
        {
            dirty.Add(c.After);
        }

        foreach (var index in restyle.RestyledElements)
        {
            if (tree.Find(to.Document.GetNode(index)) is { } ax)
            {
                dirty.Add(ax);
            }
        }

        foreach (var a in changes.Attributes)
        {
            var node = to.Contains(a.Element) ? to.ToNode(a.Element) : default;
            if (!node.IsNull && tree.Find(node) is { } ax)
            {
                dirty.Add(ax);
            }
        }

        // The text of an editing host is the document's own text, so a change under one changes it.
        foreach (var t in changes.Text)
        {
            var node = to.Contains(t.Node) ? to.ToNode(t.Node) : default;
            if (!node.IsNull && tree.Find(node) is { } ax)
            {
                MarkHosts(ws, ctx, ax, dirty);
            }
        }

        foreach (var parent in changes.ChildListChanged)
        {
            var node = to.Contains(parent) ? to.ToNode(parent) : default;
            if (!node.IsNull && tree.Find(node) is { } ax)
            {
                MarkHosts(ws, ctx, ax, dirty);
            }
        }

        ws.Tree = tree;
        ws.Snapshot = to;
        ws.Context = ctx;
        foreach (var ax in dirty)
        {
            var n = AtspiFor(ws, ctx, ax);
            if (n is null || !done.Add(n))
            {
                continue;
            }

            FillInPlace(ws, ctx, n, ax);
            if (n.Role != Atspi.Static)
            {
                // An element's text children show its style in their text attributes.
                foreach (var child in n.Children)
                {
                    if (child.Role == Atspi.Static && AxFor(ws, child) is { } childAx && done.Add(child))
                    {
                        FillInPlace(ws, ctx, child, childAx);
                    }
                }
            }
        }
    }

    private static AxNode? ExposedAncestor(AxNode at)
    {
        for (var a = at; a is not null; a = a.Parent)
        {
            if (a.Kind == AxNodeKind.Document || (a.Kind == AxNodeKind.Element && !a.IsIgnored))
            {
                return a;
            }
        }

        return null;
    }

    private void MarkHosts(WindowState ws, Context ctx, AxNode from, List<AxNode> dirty)
    {
        for (var a = from; a is not null; a = a.Parent)
        {
            if (a.Kind == AxNodeKind.Element && !a.IsIgnored && ById.GetValueOrDefault(_idOf(ElementKey(a, ctx))) is { IsEditingHost: true })
            {
                dirty.Add(a);
            }
        }
    }

    // The object that shows a node of the accessibility tree, if the picture has one.
    private AtspiNode? AtspiFor(WindowState ws, Context ctx, AxNode ax)
    {
        if (ax.Kind == AxNodeKind.Document)
        {
            return null;
        }

        if (ax.Kind == AxNodeKind.Element)
        {
            return ax.IsIgnored ? null : ById.GetValueOrDefault(_idOf(ElementKey(ax, ctx)));
        }

        if (ax.Kind != AxNodeKind.Text || ExposedAncestor(ax.Parent!) is not { } up)
        {
            return null;
        }

        return _byDom.GetValueOrDefault((ws.Window, SourceKey(ws.Window, ax.DomNode)));
    }

    // The node of the accessibility tree an object was made from, read again from the page.
    private static AxNode? AxFor(WindowState ws, AtspiNode n)
    {
        if (n.Source.IsNull || ws.Window.Page is not { } page)
        {
            return null;
        }

        var dom = page.NodeOf(n.Source);
        return dom.IsNull ? null : ws.Tree.Find(dom);
    }

    // The text an object would show for a text node, or null when the picture shows none (the parent's name already says it, or it is white space).
    private static string? TextWanted(AxNode ax, Node parentDom, Context c)
    {
        if (ax.Parent is { Kind: AxNodeKind.Element } p && p.Name.Source == AxTextSource.Contents && !p.IsIgnored)
        {
            return null;
        }

        var text = LiveName(ax, parentDom, c.Page);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private void FillInPlace(WindowState ws, Context ctx, AtspiNode n, AxNode ax)
    {
        if ((n.Interfaces & (AtspiInterfaces.Table | AtspiInterfaces.TableCell | AtspiInterfaces.Hypertext)) != 0 || n.TableNode is not null || n.Links.Count > 0)
        {
            throw new PatchFailed("an object of a table or with links in its text changed");
        }

        Log!.Touch(n);
        var keep = n.Interfaces & KeepInterfaces;
        n.ResetBuilt();
        if (ax.Kind == AxNodeKind.Text)
        {
            var up = ExposedAncestor(ax.Parent!);
            var parentDom = up is { Kind: AxNodeKind.Element } ? up.DomNode : default;
            FillText(ax, n, n.Parent!, parentDom, ctx, TextWanted(ax, parentDom, ctx) ?? "");
        }
        else
        {
            Fill(ax, n, n.Parent!, default, ctx);
        }

        n.Interfaces |= keep;
    }

    private void RebuildChildren(WindowState ws, Context ctx, AtspiNode holder, AxNode axHolder)
    {
        var parentDom = axHolder.Kind == AxNodeKind.Element ? axHolder.DomNode : default;
        var exposed = new List<AxNode>();
        Expose(axHolder.Children, exposed);
        Log!.Touch(holder);
        var want = new List<AtspiNode>(exposed.Count);
        foreach (var e in exposed)
        {
            if (e.Kind == AxNodeKind.Text)
            {
                if (TextWanted(e, parentDom, ctx) is not { } text)
                {
                    continue;
                }

                var key = holder.Key + "/t" + want.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (ById.TryGetValue(_idOf(key), out var have) && ReferenceEquals(have.Parent, holder))
                {
                    var wanted = SourceKey(ctx.Window, e.DomNode);
                    if (have.Source.Key != wanted)
                    {
                        // Another text node under the same place: the object stays and shows its text.
                        Log!.Touch(have);
                        if (!have.Source.IsNull && _byDom.TryGetValue((ctx.Window, have.Source.Key), out var mapped) && ReferenceEquals(mapped, have))
                        {
                            _byDom.Remove((ctx.Window, have.Source.Key));
                        }

                        have.ResetBuilt();
                        FillText(e, have, holder, parentDom, ctx, text);
                    }

                    want.Add(have);
                }
                else
                {
                    var n = Make(key, holder);
                    FillText(e, n, holder, parentDom, ctx, text);
                    want.Add(n);
                }
            }
            else
            {
                var key = ElementKey(e, ctx);
                if (ById.TryGetValue(_idOf(key), out var have) && ReferenceEquals(have.Parent, holder))
                {
                    want.Add(have);
                }
                else
                {
                    var n = Make(key, holder);
                    Fill(e, n, holder, parentDom, ctx);
                    foreach (var child in e.Children)
                    {
                        AddAx(child, n, e.DomNode, ctx);
                    }

                    want.Add(n);
                }
            }
        }

        var keepSet = new HashSet<AtspiNode>(want);
        foreach (var old in holder.Children.ToArray())
        {
            if (!keepSet.Contains(old))
            {
                Unregister(old);
            }
        }

        holder.Children = want;
    }

    // The nodes the picture shows for the children of an accessibility node: ignored nodes are passed through to what is under them.
    private static void Expose(IReadOnlyList<AxNode> children, List<AxNode> into)
    {
        foreach (var c in children)
        {
            if (c.IsIgnored || c.Kind == AxNodeKind.Generated)
            {
                Expose(c.Children, into);
            }
            else
            {
                into.Add(c);
            }
        }
    }

    private void Unregister(AtspiNode root)
    {
        var stack = new Stack<AtspiNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            foreach (var c in n.Children)
            {
                stack.Push(c);
            }

            ById.Remove(n.Id);
            if (n.Window is not null && !n.Source.IsNull && _byDom.TryGetValue((n.Window, n.Source.Key), out var mapped) && ReferenceEquals(mapped, n))
            {
                _byDom.Remove((n.Window, n.Source.Key));
            }

            _volatile.Remove(n);
            if (ReferenceEquals(Focused, n))
            {
                Focused = null;
            }

            Log!.NoteRemoved(n);
        }
    }

    // ---- What the page's own state moved ----

    private void ApplyState(HashSet<AtspiNode> done)
    {
        var again = new List<AtspiNode>(_volatile);
        var before = _focusAtStart;
        if (before is not null)
        {
            again.Add(before);
        }

        // Where the focus is now.
        AtspiNode? now = null;
        foreach (var (w, ws) in Windows)
        {
            if (ws.Context.FocusCounts && w.Page is { } page && !page.FocusedElement.IsNull && !w.IsClosed
                && _byDom.TryGetValue((w, SourceKey(w, page.FocusedElement)), out var f) && f.Window == w)
            {
                now = f;
                again.Add(f);
            }
        }

        Focused = null;
        foreach (var n in again)
        {
            if (!ById.ContainsKey(n.Id) || n.Window is not { } w || !Windows.TryGetValue(w, out var ws))
            {
                continue;
            }

            if (done.Add(n))
            {
                if (AxFor(ws, n) is { } ax)
                {
                    FillInPlace(ws, ws.Context, n, ax);
                }
            }
        }

        // Fill marks the object that has the focus; the old one is not marked again, and an object the page no longer shows as focused loses the mark by being built again.
        Focused = now;
    }
}
