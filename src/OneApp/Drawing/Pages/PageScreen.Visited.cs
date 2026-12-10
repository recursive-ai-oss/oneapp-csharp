using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp.Rendering;

// The app's visited-link history told to the page, so `:visited` rules paint.
internal sealed partial class PageScreen
{
    private VisitedLinks? _visited;

    /// <summary>The history the page paints <c>:visited</c> from; null paints no link as visited. Applied to each page this screen creates.</summary>
    internal VisitedLinks? Visited
    {
        get => _visited;
        set
        {
            _visited = value;
            if (Interactive is { } p)
            {
                Apply(p.SetVisitedLinks(Check));
            }
        }
    }

    /// <summary>Repaints for a changed history.</summary>
    internal void VisitedChanged()
    {
        if (_visited is not null && Interactive is { } p)
        {
            Apply(p.SetVisitedLinks(Check));
        }
    }

    private void ApplyVisited(InteractivePage page)
    {
        if (_visited is not null)
        {
            page.SetVisitedLinks(Check);
        }
    }

    // Answers for an a or area with an href, against the page's base address. The page never answers from script, so a page cannot read the history.
    private bool Check(Node link)
    {
        if (_visited is not { Count: > 0 } visited || Interactive is not { } p || p.GetAttribute(link, "href") is not { } href)
        {
            return false;
        }

        var seed = LinkSeed.From(href, null, DocumentBase());
        return seed.Resolved is { } url && visited.Contains(url);
    }
}
