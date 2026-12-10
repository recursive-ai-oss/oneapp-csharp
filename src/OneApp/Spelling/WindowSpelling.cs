using RecursiveAI.OneHtml.Mutation;
using OneApp.Rendering;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp;

// One window's side of spell checking: answers the page's requests from the app's service and remembers which fields it marked, for the harness.
internal sealed class WindowSpelling(SpellingService service, PageScreen screen) : ISpellingHost
{
    /// <summary>
    /// The fields the page was answered for, newest last, as stable handles: a node of the page's current snapshot goes stale as soon as an edit
    /// elsewhere rebuilds it, so <see cref="CurrentFields"/> resolves them when they are looked at.
    /// </summary>
    private List<MutableNode> Fields { get; } = [];

    /// <summary>The fields the page was answered for, newest last, as nodes of the page's current snapshot; fields that left the document are skipped.</summary>
    internal List<Node> CurrentFields()
    {
        var result = new List<Node>(Fields.Count);
        if (screen.Interactive is not { } page)
        {
            return result;
        }

        for (var i = Fields.Count - 1; i >= 0; i--)
        {
            if (Fields[i].IsNull || !Fields[i].IsConnected)
            {
                Fields.RemoveAt(i);
            }
        }

        foreach (var field in Fields)
        {
            var node = page.NodeOf(field);
            if (!node.IsNull)
            {
                result.Add(node);
            }
        }

        return result;
    }

    public bool RequestCheck(SpellCheckRequest request)
    {
        if (!service.IsOn || screen.Interactive is not { } page)
        {
            return false;
        }

        _ = CheckAsync(page, request);
        return true;
    }

    private async Task CheckAsync(InteractivePage page, SpellCheckRequest request)
    {
        List<SpellRange> ranges = [];
        try
        {
            var checker = await service.CheckerFor(LanguageOf(page, request.Element, request.Language)).ConfigureAwait(true);
            if (checker is not null)
            {
                var found = await checker.CheckAsync(request.Text).ConfigureAwait(true);
                foreach (var r in found)
                {
                    ranges.Add(new SpellRange(r.Start, r.Length));
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }

        screen.Complete(page, p =>
        {
            var outcome = p.CompleteSpellCheck(request, ranges);
            if (ranges.Count > 0 && StableHandle(p, request.Element) is { IsNull: false } field && !Fields.Contains(field))
            {
                Fields.Add(field);
            }

            return outcome;
        });
    }

    // The request was made against a snapshot that an edit may have replaced twice since; a field that old is no longer in the page.
    private static MutableNode StableHandle(InteractivePage page, Node element)
    {
        try
        {
            return page.MutableNodeOf(element);
        }
        catch (ArgumentException)
        {
            return default;
        }
    }

    /// <summary>
    /// The language of an element's text for the spell checker: its own <c>lang</c> or its nearest ancestor's (HTML Standard §3.2.6.2), else the
    /// language the page reported. An empty <c>lang</c> means "unknown" and leaves the choice to the app's setting.
    /// </summary>
    /// <remarks>
    /// Read from the document here rather than taken from the page's request, which looks the language up by a node number that differs from the
    /// document's as soon as an element that has no box (a style element, say) comes before the field.
    /// </remarks>
    internal static string LanguageOf(InteractivePage page, Node element, string reported)
    {
        try
        {
            for (var n = element; !n.IsNull; n = n.Parent)
            {
                if (n.IsElement && (page.GetAttribute(n, "lang") ?? page.GetAttribute(n, "xml:lang")) is { } lang)
                {
                    return lang.Trim();
                }
            }
        }
        catch (ArgumentException)
        {
            // The element belongs to a snapshot the page has since replaced twice; what the page reported is all there is.
        }

        return reported;
    }

    /// <summary>Set while the page is asked for suggestions for a word, so the request is answered in that word's own language.</summary>
    internal string? SuggestionLanguage { get; set; }

    public bool RequestSuggestions(SpellSuggestionRequest request)
    {
        if (!service.IsOn)
        {
            return false;
        }

        _ = SuggestAsync(request, SuggestionLanguage ?? request.Language);
        return true;
    }

    private async Task SuggestAsync(SpellSuggestionRequest request, string language)
    {
        IReadOnlyList<string> list = [];
        try
        {
            if (await service.CheckerFor(language).ConfigureAwait(true) is { } checker)
            {
                list = await checker.SuggestAsync(request.Word).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
        }

        request.Complete(list);
    }
}
