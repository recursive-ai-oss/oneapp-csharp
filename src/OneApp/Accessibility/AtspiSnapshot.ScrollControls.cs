using System.Globalization;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneApp.Accessibility;

// Scroll buttons, scroll markers and their group (CSS Overflow 5) are boxes the engine makes beside an element, not elements, so the accessibility
// tree of the document never has them. The page knows them (InteractivePage.GetScrollControls), and the picture lists them where a browser's tree
// does: as siblings of the container in its parent's list, the marker group and the buttons ahead of it (the group after it for scroll-marker-group: after). With the
// default "links" mode the group is a navigation of links; with "tabs" it is a tab list of tabs, the current marker selected. Where the container
// scrolls, which button can still move it and which marker is current change without the document changing, so every look asks the page again for the
// containers that have parts and brings their objects up to date in place.
internal sealed partial class AtspiSnapshot
{
    /// <summary>A container whose scroll parts the picture lists, and the shape its objects were last made in.</summary>
    private sealed class ScrollHost
    {
        public required MutableNode Source;
        public required AppWindow Window;
        public string Signature = "";

        /// <summary>The elements this container's markers stand for in tabs mode, whose role and visibility the picture overrides.</summary>
        public List<Node> Panels = [];
    }

    // The elements that tabs-mode markers scroll to, by window: the tabpanel a browser gives the current origin, and the origins it leaves out.
    private readonly Dictionary<(AppWindow, Node), (string? Role, bool Hidden)> _panels = [];

    private void ForgetPanels(ScrollHost host)
    {
        foreach (var old in host.Panels)
        {
            _panels.Remove((host.Window, old));
        }

        host.Panels.Clear();
    }

    private string? PanelRole(AxNode ax, Context c) =>
        ax.Kind == AxNodeKind.Element && !ax.DomNode.IsNull && _panels.TryGetValue((c.Window, ax.DomNode), out var p) ? p.Role : null;

    private bool IsHiddenPanel(AxNode ax, Context c) =>
        ax.Kind == AxNodeKind.Element && !ax.DomNode.IsNull && _panels.TryGetValue((c.Window, ax.DomNode), out var p) && p.Hidden;

    /// <summary>One scroll part as the picture lists it.</summary>
    private sealed record ScrollPart(ScrollHost Host, string HostKey, ScrollControlInfo Info, bool Tabs, bool Before)
    {
        /// <summary>For a group: its markers, which are its children.</summary>
        public List<ScrollPart> Markers { get; } = [];
    }

    private readonly Dictionary<(AppWindow, ulong), ScrollHost> _scrollHosts = [];

    // The part that has the keyboard focus, when one has (the page's own focus is on no element then).
    private AtspiNode? _partFocused;

    private static bool IsScrollHostCandidate(DocumentStyles styles, Node dom) => ScrollParts.IsCandidate(styles, dom);

    // The parts of an element's scroll container, in the order the picture lists them (those ahead of its content, then those after it), or null when
    // it has none. Remembers the element as a container whose parts are followed.
    private List<ScrollPart>? PartsOf(AxNode ax, Context c)
    {
        if (ax.Kind != AxNodeKind.Element || ax.DomNode.IsNull || !IsScrollHostCandidate(c.Styles, ax.DomNode))
        {
            return null;
        }

        var infos = c.Page.GetScrollControls(ax.DomNode);
        if (infos.Count == 0)
        {
            return null;
        }

        var source = SourceOf(c.Window, ax.DomNode);
        if (source.IsNull)
        {
            return null;
        }

        if (!_scrollHosts.TryGetValue((c.Window, source.Key), out var host))
        {
            _scrollHosts[(c.Window, source.Key)] = host = new ScrollHost { Source = source, Window = c.Window };
        }

        var tabs = ScrollParts.IsTabs(c.Styles, ax.DomNode);
        var key = ElementKey(ax, c);

        // OneRender lists the group block (the group, then its markers) and the buttons in the order the page lays them out: the group block first
        // for "before", last for "after". The buttons stand ahead of the content either way.
        var groupFirst = infos[0].Kind != ScrollControlKind.Button;
        var list = new List<ScrollPart>(infos.Count);
        var all = new List<ScrollPart>(infos.Count);
        ScrollPart? group = null;
        foreach (var info in infos)
        {
            var before = info.Kind == ScrollControlKind.Button || groupFirst;
            var part = new ScrollPart(host, key, info, tabs, before);
            all.Add(part);
            if (info.Kind == ScrollControlKind.Marker)
            {
                group?.Markers.Add(part);
                continue;
            }

            group = info.Kind == ScrollControlKind.MarkerGroup ? part : null;
            list.Add(part);
        }

        ForgetPanels(host);
        foreach (var info in infos)
        {
            if (info.Kind == ScrollControlKind.Marker && info.ElementRole is not null && !info.Element.IsNull)
            {
                _panels[(c.Window, info.Element)] = (info.ElementRole, info.ElementHidden);
                host.Panels.Add(info.Element);
            }
        }

        host.Signature = SignatureOf(all);
        return list;
    }

    private static string SignatureOf(List<ScrollPart> parts)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var p in parts)
        {
            sb.Append((int)p.Info.Kind).Append(p.Tabs ? 't' : 'l').Append(p.Before ? 'b' : 'a').Append(p.Info.ElementHidden ? 'h' : 'v').Append(',');
        }

        return sb.ToString();
    }

    // Adds an element's children to its object. A child that is a scroll container comes with its parts as its siblings, the marker group and buttons
    // ahead of it and the rest after it, where a browser's tree has them (they are boxes beside the container, not inside it).
    private void AddChildren(AxNode e, AtspiNode holder, Node holderDom, Context c)
    {
        foreach (var child in e.Children)
        {
            AddAx(child, holder, holderDom, c);
        }
    }

    // The objects that stand for an accessibility node's children: the children the picture shows, each scroll container's parts beside it.
    private void ExposeIn(AxNode node, Context c, List<(AxNode? Ax, ScrollPart? Part)> into)
    {
        foreach (var child in node.Children)
        {
            if (IsHiddenPanel(child, c))
            {
                continue;
            }

            var parts = PartsOf(child, c);
            if (parts is not null)
            {
                foreach (var p in parts.Where(p => p.Before))
                {
                    into.Add((null, p));
                }
            }

            if (PassesThrough(child))
            {
                ExposeIn(child, c, into);
            }
            else
            {
                into.Add((child, null));
            }

            if (parts is not null)
            {
                foreach (var p in parts.Where(p => !p.Before))
                {
                    into.Add((null, p));
                }
            }
        }
    }

    private static string PartKey(ScrollPart p) =>
        p.HostKey + "/scroll/" + p.Info.Kind switch { ScrollControlKind.Button => "b", ScrollControlKind.MarkerGroup => "g", _ => "m" } + p.Info.Index.ToString(CultureInfo.InvariantCulture);

    // The object for a part under <paramref name="parent"/>: the one the picture has, brought up to date, or a new one.
    private AtspiNode PlacePart(ScrollPart p, AtspiNode parent, Context c)
    {
        var key = PartKey(p);
        if (ById.TryGetValue(_idOf(key), out var have))
        {
            if (!ReferenceEquals(have.Parent, parent))
            {
                Reparent(have, parent);
            }

            FillPart(have, p, c, parent);
            PlaceMarkers(have, p, c);
            return have;
        }

        var n = Make(key, parent);
        FillPart(n, p, c, parent);
        PlaceMarkers(n, p, c);
        return n;
    }

    // The markers of a group are its children.
    private void PlaceMarkers(AtspiNode group, ScrollPart p, Context c)
    {
        if (p.Info.Kind != ScrollControlKind.MarkerGroup)
        {
            return;
        }

        var want = new List<AtspiNode>(p.Markers.Count);
        foreach (var m in p.Markers)
        {
            var key = PartKey(m);
            if (ById.TryGetValue(_idOf(key), out var have))
            {
                if (!ReferenceEquals(have.Parent, group))
                {
                    Reparent(have, group);
                }

                FillPart(have, m, c, group);
                want.Add(have);
            }
            else
            {
                var n = Make(key, group);
                FillPart(n, m, c, group);
                want.Add(n);
            }
        }

        foreach (var old in group.Children.Where(o => !want.Contains(o)).ToArray())
        {
            if (_patching)
            {
                _drop.Add((group, old));
            }
        }

        group.Children = want;
    }

    // What the part says, from what the page says about it now. An object that exists is touched only when something a client hears changed.
    private void FillPart(AtspiNode n, ScrollPart p, Context c, AtspiNode parent)
    {
        var info = p.Info;
        // The role is the one the page reports for the part's mode.
        var aria = info.Role;
        var (role, roleName) = aria switch
        {
            "button" => (Atspi.PushButton, "push button"),
            "tablist" => (Atspi.PageTabList, "page tab list"),
            "navigation" => (Atspi.Landmark, "landmark"),
            "tab" => (Atspi.PageTab, "page tab"),
            _ => (Atspi.Link, "link"),
        };

        var states = Atspi.Bit(Atspi.Visible) | Atspi.Bit(Atspi.Showing);
        var enabled = !info.Disabled;
        if (enabled)
        {
            states |= Atspi.Bit(Atspi.Enabled) | Atspi.Bit(Atspi.Sensitive);
        }

        var interactive = info.Kind != ScrollControlKind.MarkerGroup;
        if (interactive && enabled)
        {
            states |= Atspi.Bit(Atspi.Focusable);
        }

        if (info.Role == "tab")
        {
            states |= Atspi.Bit(Atspi.Selectable) | (info.Current ? Atspi.Bit(Atspi.Selected) : 0);
        }

        var focused = info.Focused && c.FocusCounts;
        if (focused)
        {
            states |= Atspi.Bit(Atspi.Focused);
        }

        var exists = n.Role != 0;
        if (exists && (n.Role != role || n.States != states || n.Name != info.Name))
        {
            Log?.Touch(n);
        }

        n.Window = c.Window;
        n.Role = role;
        n.RoleName = roleName;
        n.AriaRole = aria;
        n.Name = info.Name;
        n.States = states;
        // Only a tab list with tabs selects anything. Said here rather than kept from before: a change of scroll-marker-group mode turns the same
        // object from a tab list into a navigation landmark and back.
        var selection = aria == "tablist" && p.Markers.Count > 0 ? AtspiInterfaces.Selection : AtspiInterfaces.None;
        n.Interfaces = (n.Interfaces & KeepInterfaces & ~AtspiInterfaces.Selection) | AtspiInterfaces.Component | selection;
        n.ActionName = null;
        n.OnPress = null;
        if (interactive && enabled)
        {
            n.Interfaces |= AtspiInterfaces.Action;
            n.ActionName = info.Role == "link" ? "jump" : "click";
            var (window, source, kind, index) = (c.Window, p.Host.Source, info.Kind, info.Index);
            n.OnPress = () => PressPart(window, source, kind, index);
        }

        var (ox, oy) = (c.Window.Screen.OriginX, c.Window.Screen.OriginY);
        var b = info.Bounds;
        n.Box = ((int)Math.Round(b.X * c.Scale) + ox, (int)Math.Round(b.Y * c.Scale) + oy, (int)Math.Round(b.Width * c.Scale), (int)Math.Round(b.Height * c.Scale));
        if (focused)
        {
            Focused = _partFocused = n;
        }
    }

    // What a person does with a part: a button scrolls its container a page, a marker brings its element into view.
    private static bool PressPart(AppWindow window, MutableNode source, ScrollControlKind kind, int index)
    {
        if (window.IsClosed || window.Page is not { } page)
        {
            return false;
        }

        var host = page.NodeOf(source);
        if (host.IsNull)
        {
            return false;
        }

        var done = page.PerformScrollControl(host, kind, index);
        window.Screen.NoteScrolled();
        window.Invalidate();
        return done;
    }

    // The containers whose parts the picture lists are asked again at each look: their objects follow the scroll position, and a container whose parts
    // changed shape (a marker for a new section, a group that went) has its children made again.
    private void RefreshScrollParts(WindowState ws)
    {
        if (_scrollHosts.Count == 0)
        {
            return;
        }

        var c = ws.Context;
        foreach (var (key, host) in _scrollHosts.ToArray())
        {
            if (host.Window != ws.Window)
            {
                continue;
            }

            var dom = c.Page.NodeOf(host.Source);
            var ax = dom.IsNull ? null : ws.Tree.Find(dom);
            if (ax is null)
            {
                // The element is gone: whatever held it was changed with it.
                ForgetPanels(host);
                _scrollHosts.Remove(key);
                continue;
            }

            var before = host.Signature;
            var parts = PartsOf(ax, c);
            if (parts is null)
            {
                ForgetPanels(host);
                _scrollHosts.Remove(key);
            }

            if (parts is not null && before == host.Signature)
            {
                // Same objects: bring each up to date.
                foreach (var p in parts.SelectMany(p => p.Markers.Prepend(p)))
                {
                    if (ById.TryGetValue(_idOf(PartKey(p)), out var have))
                    {
                        FillPart(have, p, c, have.Parent!);
                    }
                }

                continue;
            }

            // The parts stand beside the container, so the object that holds the container makes its children again; the container's own children
            // too, since a panel that a tab list leaves out or takes in is among them.
            var exposedHolders = new List<AxNode>(2);
            if (ax.Parent is { } above && ExposedAncestor(above) is { } sibling)
            {
                exposedHolders.Add(sibling);
            }

            if (ExposedAncestor(ax) is { } own && !exposedHolders.Contains(own))
            {
                exposedHolders.Add(own);
            }

            foreach (var exposed in exposedHolders)
            {
                var holder = exposed.Kind == AxNodeKind.Document ? ws.Document : ById.GetValueOrDefault(_idOf(ElementKey(exposed, c)));
                if (holder is not null)
                {
                    RebuildChildren(ws, c, holder, exposed);
                }
            }
        }

        foreach (var (holder, old) in _drop)
        {
            if (ReferenceEquals(old.Parent, holder))
            {
                Unregister(old);
            }
        }

        _drop.Clear();
    }

    // Containers that began to have parts or stopped having them with a change of style or attributes: the object that holds them makes its children again.
    private bool ChangesParts(AxNode ax, Context c)
    {
        if (ax.Kind != AxNodeKind.Element || ax.DomNode.IsNull)
        {
            return false;
        }

        var source = SourceOf(c.Window, ax.DomNode);
        var tracked = !source.IsNull && _scrollHosts.ContainsKey((c.Window, source.Key));
        var candidate = IsScrollHostCandidate(c.Styles, ax.DomNode);
        return tracked ? !candidate : candidate && c.Page.GetScrollControls(ax.DomNode).Count > 0;
    }
}

/// <summary>What the accessibility views share about scroll containers' parts.</summary>
internal static class ScrollParts
{
    // The pseudo-elements that give an element scroll parts.
    private static readonly PseudoElementKind[] s_kinds =
    [
        PseudoElementKind.ScrollMarkerGroup,
        PseudoElementKind.ScrollButtonUp, PseudoElementKind.ScrollButtonDown, PseudoElementKind.ScrollButtonLeft, PseudoElementKind.ScrollButtonRight,
        PseudoElementKind.ScrollButtonBlockStart, PseudoElementKind.ScrollButtonBlockEnd, PseudoElementKind.ScrollButtonInlineStart, PseudoElementKind.ScrollButtonInlineEnd,
        PseudoElementKind.ScrollButtonPrev, PseudoElementKind.ScrollButtonNext,
        PseudoElementKind.ColumnScrollMarkerGroup,
    ];

    /// <summary>Whether a rule gives the element scroll buttons or a marker group. Cheap for a page whose style sheets have no such rule.</summary>
    public static bool IsCandidate(DocumentStyles styles, Node dom)
    {
        foreach (var kind in s_kinds)
        {
            if (styles.GetPseudoStyle(dom, kind) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the container asks for its markers as tabs (<c>scroll-marker-group: tabs</c>) rather than links.</summary>
    public static bool IsTabs(DocumentStyles styles, Node dom) =>
        styles.GetStyle(dom).GetPropertyValue("scroll-marker-group") is { } mode && mode.Contains("tabs", StringComparison.Ordinal);
}
