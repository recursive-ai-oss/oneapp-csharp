using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Accessibility;

// Bringing a picture up to date in place. A look at an app whose pages changed a little does not build everything again: what the page's state
// moved (form text, focus), and what OneHtml says changed in the accessibility tree since the last look, are built again object by object, and
// the change log keeps the objects as they were so the bridges can say what changed. What is worked out over several objects (tables, selection
// containers, text with links, relations) is worked out again only for the objects the change reaches. Only what cannot be bounded by the change
// (the page's style context or most of its elements restyled, a document that is not an editable one) makes the caller build the whole picture,
// and says why.
internal sealed partial class AtspiSnapshot
{
    // Past this many restyled elements a change is wide enough that building everything again is no dearer.
    private const int MaxRestyled = 256;

    private const AtspiInterfaces KeepInterfaces = AtspiInterfaces.Selection | AtspiInterfaces.Table | AtspiInterfaces.TableCell;

    private AtspiNode? _focusAtStart;
    private AtspiNode? _findFocused;

    // What one patch made, built again, took away and visited, for working out what is derived from several objects afterwards.
    private readonly List<AtspiNode> _patchAdded = [];
    private readonly List<AtspiNode> _patchFilled = [];
    private readonly List<AtspiNode> _patchRemoved = [];
    private readonly HashSet<AtspiNode> _patchHolders = [];
    private readonly List<AtspiNode> _structural = [];
    private readonly List<(AtspiNode Holder, AtspiNode Old)> _drop = [];

    private sealed class PatchFailed(string reason) : Exception(reason);

    private sealed class WindowPlan
    {
        public required AppWindow Window;
        public WindowState? State;
        public bool FocusCounts;
        public float Scale;
        public bool Find;
        public AxChanges? Changes;
        public RestyleResult? Restyle;
        public WorkingSnapshot? To;
        public DocumentChanges? Document;
    }

    /// <summary>
    /// Updates this picture in place from the pages, noting what changed in <paramref name="log"/>. Returns false, leaving the picture as it was, when
    /// it would have to be built again; <paramref name="reason"/> says why. An exception thrown while the picture is being changed leaves it unreliable.
    /// </summary>
    internal bool TryPatch(AtspiChangeLog log, out string reason)
    {
        reason = "";
        var open = _host.Windows.Where(w => !w.IsClosed && w.Page is not null).ToList();
        var anyFocused = _host.Windows.Any(w => !w.IsClosed && w.Window.IsFocused);
        var plans = new List<WindowPlan>();
        foreach (var w in open)
        {
            var page = w.Page!;
            if (page.HasPendingChanges)
            {
                reason = "the page has edits it has not shown";
                return false;
            }

            var plan = new WindowPlan { Window = w, FocusCounts = w.Window.IsFocused || !anyFocused, Scale = w.Screen.Size.Scale };
            plans.Add(plan);

            // A window that came is built whole when the patch is applied.
            if (!Windows.TryGetValue(w, out var ws))
            {
                continue;
            }

            plan.State = ws;
            plan.Find = ws.HasFindBar || w.FindBarForAccessibility() is not null;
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
        }

        _patching = true;
        Log = log;
        _anyWindowFocused = anyFocused;
        _findFocused = null;
        _partFocused = null;
        ClearPatchLists();
        try
        {
            log.NoteFocus(Focused);
            _focusAtStart = Focused;
            if (plans.Any(p => p.State is null) || Windows.Keys.Any(w => !open.Contains(w)))
            {
                log.TouchApplication(Root);
            }

            foreach (var (w, ws) in Windows.ToArray())
            {
                if (!open.Contains(w))
                {
                    Unregister(ws.Frame);
                    Root.Children.Remove(ws.Frame);
                    Windows.Remove(w);
                }
            }

            var done = new HashSet<AtspiNode>();
            foreach (var plan in plans)
            {
                if (plan.State is null)
                {
                    AddWindow(plan.Window, Root);
                }
                else
                {
                    ApplyWindow(plan, done);
                }
            }

            // The windows stand in the order the app lists them.
            Root.Children = [.. open.Select(w => Windows[w].Frame)];
            ApplyState(done);
            Rederive();
        }
        finally
        {
            _patching = false;
            Log = null;
            ClearPatchLists();
        }

        return true;
    }

    private void ClearPatchLists()
    {
        _patchAdded.Clear();
        _patchFilled.Clear();
        _patchRemoved.Clear();
        _patchHolders.Clear();
        _structural.Clear();
        _drop.Clear();
    }

    private bool Alive(AtspiNode n) => ReferenceEquals(ById.GetValueOrDefault(n.Id), n);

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
        plan.Changes = update.Changes;
        plan.Restyle = restyle;
        plan.To = to;
        plan.Document = changes;
        return true;
    }

    private void ApplyWindow(WindowPlan plan, HashSet<AtspiNode> done)
    {
        var ws = plan.State!;
        var w = ws.Window;
        var log = Log!;

        // Focus and scale of the window: what they reach is the focus mark of one object (the state pass below) and the boxes, which are asked for when read.
        ws.Context = ws.Context with { FocusCounts = plan.FocusCounts, Scale = plan.Scale };

        // Children not made yet are made from the page as it is, so from here on they are looked up in the tree and styles of now.
        if (plan.Changes is { } early && plan.To is { } nowSnap && plan.Restyle is { } earlyStyles)
        {
            ws.Tree = early.After;
            ws.Snapshot = nowSnap;
            ws.Context = ws.Context with { Styles = earlyStyles.Styles };
        }

        log.Touch(ws.Frame);
        log.Touch(ws.Document);
        if (plan.Find)
        {
            RefreshFindBar(ws);
        }

        if (plan.Changes is not { } ch || plan.To is not { } to || plan.Restyle is not { } restyle || plan.Document is not { } changes)
        {
            FillFrame(w, ws.Frame, ws.Document, ws.Tree);
            RefreshScrollParts(ws);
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

            // An object the picture does not have yet (it is about to be made by its own parent's rebuild) leaves the work to the nearest one that has.
            AtspiNode? holder = null;
            var climbed = false;
            while (exposed is not null)
            {
                holder = exposed.Kind == AxNodeKind.Document ? ws.Document : ById.GetValueOrDefault(_idOf(ElementKey(exposed, ctx)));
                if (holder is not null)
                {
                    break;
                }

                climbed = true;
                exposed = exposed.Parent is null ? null : ExposedAncestor(exposed.Parent);
            }

            if (exposed is null || holder is null)
            {
                throw new PatchFailed("an object that holds a change is not in the picture");
            }

            // Under a holder whose children are not all made, a change in a child that is not made yet needs no work: it is made from the page as it is.
            if (climbed && holder.Lazy is not null)
            {
                return;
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

            // A node that stops or starts being shown leaves or joins the children of the object that holds it.
            if (c.After.Parent is { } above && c.Properties.Any(p => p.Kind == AxChangeKind.Ignored))
            {
                Rebuild(above);
            }
        }

        // An element is named in the picture by its id, so a new id is another object: the one that holds it makes the new one and hands its children over.
        foreach (var a in changes.Attributes)
        {
            if (a.Deltas.All(d => d.LocalName != "id"))
            {
                continue;
            }

            var node = to.Contains(a.Element) ? to.ToNode(a.Element) : default;
            if (!node.IsNull && tree.Find(node) is { Parent: { } above } && _byDom.ContainsKey((w, SourceKey(w, node))))
            {
                Rebuild(above);
            }
        }

        // A container that began or stopped to have scroll parts (a style change) makes its children again.
        if (_scrollHosts.Count > 0 || restyle.RestyledElements.Count > 0)
        {
            foreach (var index in restyle.RestyledElements)
            {
                if (tree.Find(to.Document.GetNode(index)) is { } restyled && ChangesParts(restyled, ctx))
                {
                    // The parts are beside the container, in its parent's list; the container's own children (its panels) change too.
                    Rebuild(restyled);
                    if (restyled.Parent is { } beside)
                    {
                        Rebuild(beside);
                    }
                }
            }
        }

        foreach (var (holder, axHolder) in parents)
        {
            RebuildChildren(ws, ctx, holder, axHolder);
        }

        // What a holder no longer has goes, unless another holder took it in the meantime (an object that moved).
        foreach (var (holder, old) in _drop)
        {
            if (ReferenceEquals(old.Parent, holder))
            {
                Unregister(old);
            }
        }

        _drop.Clear();

        // Objects whose own properties changed, whose style changed, or whose attributes were set.
        var dirty = new List<AxNode>();
        var positions = new List<AxNode>();
        foreach (var c in ch.Changed)
        {
            // Adding or taking out a row moves the position and size of every member of its set, which no client is told of (they are read when asked):
            // the two numbers are set on the objects, which are not worked out again.
            if (c.After.Kind == AxNodeKind.Element && c.Properties.All(p => p.Kind == AxChangeKind.State && p.Property is "posinset" or "setsize"))
            {
                positions.Add(c.After);
            }
            else
            {
                dirty.Add(c.After);
            }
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


        // What was made or built again just now was worked out from the new tree already.
        foreach (var f in _patchFilled)
        {
            if (Alive(f))
            {
                done.Add(f);
            }
        }

        foreach (var ax in dirty)
        {
            var n = AtspiFor(ws, ctx, ax);
            if (n is null || !done.Add(n))
            {
                continue;
            }

            FillInPlace(ctx, n, ax);
            if (n.Role != Atspi.Static)
            {
                // An element's text children show its style in their text attributes.
                foreach (var child in n.Lazy is { } lazy ? lazy.Made() : n.Children)
                {
                    if (child.Role == Atspi.Static && AxFor(ws, child) is { } childAx && done.Add(child))
                    {
                        FillInPlace(ctx, child, childAx);
                    }
                }
            }
        }

        foreach (var ax in positions)
        {
            if (_byDom.GetValueOrDefault((w, SourceKey(w, ax.DomNode))) is { } n && ReferenceEquals(ById.GetValueOrDefault(n.Id), n) && !done.Contains(n))
            {
                n.PosInSet = ax.States.PosInSet ?? 0;
                n.SetSize = ax.States.SetSize ?? 0;
            }
        }

        RefreshScrollParts(ws);
    }

    private static AxNode? ExposedAncestor(AxNode at)
    {
        for (var a = at; a is not null; a = a.Parent)
        {
            if (a.Kind == AxNodeKind.Document || (a.Kind == AxNodeKind.Element && !PassesThrough(a)))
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
            return PassesThrough(ax) ? null : ById.GetValueOrDefault(_idOf(ElementKey(ax, ctx)));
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

    private void FillInPlace(Context ctx, AtspiNode n, AxNode ax)
    {
        Log!.Touch(n);

        // What ties the object into its table and selection container stays; what the markup says about it is read again, and a change in what
        // decides its place in a table has the table's grid worked out again afterwards.
        var keep = n.Interfaces & KeepInterfaces;
        var (oldRole, oldRows, oldColumns, oldRowSpan, oldToEnd) = (n.AriaRole, n.RawRowSpan, n.RawColumnSpan, n.RowSpan, n.RowSpanToEnd);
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
        if (oldRole != n.AriaRole || oldRows != n.RawRowSpan || oldColumns != n.RawColumnSpan || oldToEnd != n.RowSpanToEnd)
        {
            _structural.Add(n);
        }
        else
        {
            n.RowSpan = oldRowSpan;
        }
    }

    private void RebuildChildren(WindowState ws, Context ctx, AtspiNode holder, AxNode axHolder)
    {
        var parentDom = axHolder.Kind == AxNodeKind.Element ? axHolder.DomNode : default;
        var exposed = new List<(AxNode? Ax, ScrollPart? Part)>();
        ExposeIn(axHolder, ctx, exposed);
        Log!.Touch(holder);
        _patchHolders.Add(holder);
        if (holder.Lazy is not null && TryRebuildLazy(ctx, holder, parentDom, exposed))
        {
            return;
        }

        var want = new List<AtspiNode>(exposed.Count);
        foreach (var (e, part) in exposed)
        {
            if (part is not null)
            {
                want.Add(PlacePart(part, holder, ctx));
            }
            else if (e!.Kind == AxNodeKind.Text)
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
                want.Add(PlaceElement(e, holder, parentDom, ctx));
            }
        }

        var keepSet = new HashSet<AtspiNode>(want);
        foreach (var old in holder.Children.ToArray())
        {
            if (!keepSet.Contains(old))
            {
                _drop.Add((holder, old));
            }
        }

        holder.Children = want;
    }

    // A holder with very many children that are not all made keeps the ones that are and stands for the rest by the elements' handles, so a change of its
    // children costs what the list is long, not what making them costs. Returns false when the new children cannot be held that way (a text object or a
    // scroll part is among them); the caller then makes them all.
    private bool TryRebuildLazy(Context ctx, AtspiNode holder, Node parentDom, List<(AxNode? Ax, ScrollPart? Part)> exposed)
    {
        var old = holder.Lazy!;
        var sources = new List<MutableNode>(exposed.Count);
        foreach (var (ax, part) in exposed)
        {
            if (part is not null || ax is null)
            {
                return false;
            }

            if (ax.Kind == AxNodeKind.Text)
            {
                if (TextWanted(ax, parentDom, ctx) is not null)
                {
                    return false;
                }

                continue;
            }

            var source = SourceOf(ctx.Window, ax.DomNode);
            if (source.IsNull)
            {
                return false;
            }

            sources.Add(source);
        }

        var made = new AtspiNode?[sources.Count];
        var at = new Dictionary<ulong, int>(sources.Count);
        for (var i = 0; i < sources.Count; i++)
        {
            at.TryAdd(sources[i].Key, i);
        }

        foreach (var n in old.Made())
        {
            if (!ReferenceEquals(n.Parent, holder) || !ReferenceEquals(ById.GetValueOrDefault(n.Id), n))
            {
                continue;
            }

            if (!n.Source.IsNull && at.TryGetValue(n.Source.Key, out var i) && made[i] is null)
            {
                made[i] = n;
                n.LazyIndex = i;
            }
            else
            {
                _drop.Add((holder, n));
            }
        }

        // An element that came from another holder keeps its object.
        for (var i = 0; i < sources.Count; i++)
        {
            if (made[i] is null && _byDom.TryGetValue((ctx.Window, sources[i].Key), out var other) && Alive(other) && !ReferenceEquals(other.Parent, holder) && other.Window == ctx.Window)
            {
                Log!.Touch(other);
                if (other.Parent is { } was)
                {
                    Log.Touch(was);
                    if (was.Lazy is null)
                    {
                        was.Children.Remove(other);
                    }
                }

                other.Parent = holder;
                other.LazyIndex = i;
                made[i] = other;
            }
        }

        var same = old.Sources.Length == sources.Count;
        for (var i = 0; same && i < sources.Count; i++)
        {
            same = old.Sources[i].Key == sources[i].Key;
        }

        holder.Lazy = new LazyChildren(this, ctx.Window, [.. sources], made);
        if (!same)
        {
            holder.ChildrenVersion++;
        }

        return true;
    }

    // The object for an element under <paramref name="parent"/>: the one the picture has for it (taken over from another parent if the element moved),
    // or a new one, which takes in the objects of the element's children that the picture already has.
    private AtspiNode PlaceElement(AxNode e, AtspiNode parent, Node parentDom, Context c)
    {
        var key = ElementKey(e, c);
        if (ById.TryGetValue(_idOf(key), out var have))
        {
            if (!have.Source.IsNull && have.Source.Key == SourceKey(c.Window, e.DomNode))
            {
                if (!ReferenceEquals(have.Parent, parent))
                {
                    Reparent(have, parent);
                }

                var panel = PanelRole(e, c);
                if (panel is not null ? have.AriaRole != panel : have.AriaRole == "tabpanel" && e.Role != "tabpanel")
                {
                    // The container turned to tabs mode, or left it: its current origin is a tabpanel, or not, now.
                    FillInPlace(c, have, e);
                }

                return have;
            }

            // Another element under the same id (one replaced by another): the object stays, as a client knows it by its path, and shows the new element.
            Log!.Touch(have);
            if (!have.Source.IsNull && _byDom.TryGetValue((c.Window, have.Source.Key), out var mapped) && ReferenceEquals(mapped, have))
            {
                _byDom.Remove((c.Window, have.Source.Key));
            }

            foreach (var child in have.Children.ToArray())
            {
                Unregister(child);
            }

            have.Children = [];
            ClearRelations(have);
            have.ResetBuilt();
            have.Links.Clear();
            have.Grid = null;
            have.TableNode = null;
            have.Caption = null;
            have.Row = have.Column = 0;
            _patchAdded.Add(have);
            if (!ReferenceEquals(have.Parent, parent))
            {
                Reparent(have, parent);
            }

            Fill(e, have, parent, parentDom, c);
            AddChildren(e, have, e.DomNode, c);
            return have;
        }

        var n = Make(key, parent);
        Fill(e, n, parent, parentDom, c);
        AddChildren(e, n, e.DomNode, c);
        return n;
    }

    private void Reparent(AtspiNode n, AtspiNode parent)
    {
        Log!.Touch(n);
        if (n.Parent is { } old)
        {
            Log.Touch(old);
            if (old.Lazy is null)
            {
                old.Children.Remove(n);
            }
        }

        n.Parent = parent;
        parent.Children.Add(n);
    }

    private void Unregister(AtspiNode root)
    {
        var stack = new Stack<AtspiNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();

            // An object another one took the place of (the same id) or already taken away is not this picture's any more.
            if (!ReferenceEquals(ById.GetValueOrDefault(n.Id), n))
            {
                continue;
            }

            foreach (var c in n.Lazy is { } lazy ? lazy.Made() : n.Children)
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
            _patchRemoved.Add(n);
        }
    }

    // The find bar is drawn by the window and is a handful of objects, so it is made again whenever a look finds it there (or finds it gone).
    private void RefreshFindBar(WindowState ws)
    {
        var key = ws.Context.Key;
        if (ws.HasFindBar && ById.GetValueOrDefault(_idOf(key + "/find")) is { } bar && ReferenceEquals(bar.Parent, ws.Frame))
        {
            ws.Frame.Children.Remove(bar);
            Unregister(bar);
        }

        ws.HasFindBar = false;
        if (ws.Window.FindBarForAccessibility() is { } find)
        {
            ws.HasFindBar = true;
            AddFindBar(find, key, ws.Frame, ws.Context.FocusCounts);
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
            if (ws.Context.FocusCounts && w.Page is { } fp && !fp.FocusedElement.IsNull && !w.IsClosed)
            {
                MakeFor(w, fp.FocusedElement);
            }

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
                    FillInPlace(ws.Context, n, ax);
                }
            }
        }

        // Fill marks the object that has the focus; the old one is not marked again, and an object the page no longer shows as focused loses the mark by being built again.
        // The window's find bar, when its field or a button has the focus, has it over the page's element.
        Focused = _findFocused ?? _partFocused ?? now;
    }

    // ---- What is worked out over several objects, for the ones the change reaches ----

    private static bool IsTableNode(AtspiNode n) => n.AriaRole is "table" or "grid" or "treegrid" && n.Role == Atspi.Table;

    // The table a change under <paramref name="from"/> can move cells of, or null when a cell lies in between (what is inside a cell is not part of the table's grid).
    private static AtspiNode? NearestTable(AtspiNode? from)
    {
        for (var p = from; p is not null; p = p.Parent)
        {
            if (IsTableNode(p))
            {
                return p;
            }

            if (IsCell(p) || p.IsFrame || p.IsApplication)
            {
                return null;
            }
        }

        return null;
    }

    private void Rederive()
    {
        if (_lazy)
        {
            return;
        }

        var added = new HashSet<AtspiNode>(_patchAdded.Where(Alive));
        var touched = new HashSet<AtspiNode>(added);
        foreach (var f in _patchFilled)
        {
            if (Alive(f))
            {
                touched.Add(f);
            }
        }

        var holders = _patchHolders.Where(Alive).ToList();

        // Tables: the grid of a table is worked out again when rows or cells came, went or moved, or what decides a cell's place changed.
        var tables = new Queue<AtspiNode>();
        foreach (var h in holders)
        {
            if (NearestTable(h) is { } t)
            {
                tables.Enqueue(t);
            }
        }

        foreach (var s in _structural)
        {
            if (!Alive(s))
            {
                continue;
            }

            if (s.Grid is not null || IsTableNode(s))
            {
                tables.Enqueue(s);
            }

            if (NearestTable(s.Parent) is { } t)
            {
                tables.Enqueue(t);
            }
        }

        foreach (var a in added)
        {
            if (IsTableNode(a))
            {
                tables.Enqueue(a);
            }
        }

        var seenTables = new HashSet<AtspiNode>();
        while (tables.Count > 0)
        {
            var t = tables.Dequeue();
            if (Alive(t) && seenTables.Add(t))
            {
                RebuildGrid(t, tables);
            }
        }

        // Selection containers: whether an object has any item to select is looked at for what changed and what holds it.
        foreach (var a in added)
        {
            EvaluateSelection(a);
        }

        foreach (var n in holders.Concat(touched))
        {
            for (var p = n; p is not null && !p.IsFrame && !p.IsApplication; p = p.Parent)
            {
                EvaluateSelection(p);
            }
        }

        // Text with links: of what holds a change, of what was built again that held links, and of what holds a link or a piece of text that changed.
        var compose = new HashSet<AtspiNode>(holders);
        var structural = new HashSet<AtspiNode>(_structural);
        foreach (var n in touched)
        {
            if (n.Links.Count > 0 || added.Contains(n) || structural.Contains(n))
            {
                compose.Add(n);
            }

            if (n.Parent is { } p && (p.Links.Count > 0 || (p.Interfaces & AtspiInterfaces.Hypertext) != 0 || n.Role is Atspi.Link or Atspi.Static))
            {
                compose.Add(p);
            }
        }

        foreach (var n in compose)
        {
            if (Alive(n))
            {
                Recompose(n);
            }
        }

        // Relations: of what was built again, of what named something that went, and of what names an element that a new object now stands for.
        var refs = new HashSet<AtspiNode>();
        foreach (var n in touched)
        {
            if (n.Role != Atspi.Static)
            {
                refs.Add(n);
            }
        }

        foreach (var r in _patchRemoved)
        {
            if (r.Relations.Count == 0 && r.RelationTargetKeys is null)
            {
                continue;
            }

            foreach (var list in r.Relations.Values)
            {
                foreach (var x in list)
                {
                    if (Alive(x))
                    {
                        refs.Add(x);
                    }
                }
            }

            ClearRelations(r);
        }

        if (_relationTargets.Count > 0)
        {
            foreach (var root in added)
            {
                if (root.Parent is { } up && added.Contains(up) || root.Window is not { } w || !Windows.TryGetValue(w, out var ws))
                {
                    continue;
                }

                var start = root.IsFrame ? ws.Tree.Root : AxFor(ws, root);
                if (start is null)
                {
                    continue;
                }

                var stack = new Stack<AxNode>();
                stack.Push(start);
                while (stack.Count > 0)
                {
                    var ax = stack.Pop();
                    if (ax.Kind == AxNodeKind.Element && _relationTargets.TryGetValue((w, SourceKey(w, ax.DomNode)), out var named))
                    {
                        refs.UnionWith(named);
                    }

                    foreach (var child in ax.Children)
                    {
                        stack.Push(child);
                    }
                }
            }
        }

        foreach (var n in refs)
        {
            if (!Alive(n) || n.Window is not { } w || !Windows.TryGetValue(w, out var ws))
            {
                continue;
            }

            ClearRelations(n);
            if (AxFor(ws, n) is { } ax && (ax.Relations.Count > 0 || ax.Name.RelatedElements.Count > 0 || ax.Description.RelatedElements.Count > 0))
            {
                DeriveRelations(n, ax);
            }
        }
    }

    private void EvaluateSelection(AtspiNode p)
    {
        var wants = SelectionItems(p, 1).Count > 0;
        if (wants != ((p.Interfaces & AtspiInterfaces.Selection) != 0))
        {
            Log!.Touch(p);
            p.Interfaces = wants ? p.Interfaces | AtspiInterfaces.Selection : p.Interfaces & ~AtspiInterfaces.Selection;
        }
    }

    // Puts a table's cells on rows and columns again, the way a fresh build does, and gives the cells back their spans as the markup says.
    private static void RebuildGrid(AtspiNode table, Queue<AtspiNode> more)
    {
        if (table.Grid is { } old)
        {
            foreach (var cell in old.Cells)
            {
                // A cell that moved to another table that was worked out first is that table's now.
                if (cell is not null && ReferenceEquals(cell.TableNode, table))
                {
                    cell.TableNode = null;
                    cell.Interfaces &= ~AtspiInterfaces.TableCell;
                    cell.Row = cell.Column = 0;
                    cell.RowSpan = cell.RawRowSpan;
                }
            }
        }

        table.Grid = null;
        table.Caption = null;
        table.Interfaces &= ~AtspiInterfaces.Table;
        if (IsTableNode(table))
        {
            BuildGrid(table);
        }
        else if (NearestTable(table.Parent) is { } outer)
        {
            more.Enqueue(outer);
        }
    }
}
