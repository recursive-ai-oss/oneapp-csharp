using OneApp.Rendering;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp;

// One window's side of spell checking: answers the page's requests from the app's service and remembers which fields it marked, for the harness.
internal sealed class WindowSpelling(SpellingService service, PageScreen screen) : ISpellingHost
{
    /// <summary>The fields the page was answered for, newest last. A field that has left the document is dropped when it is next scanned.</summary>
    internal List<Node> Fields { get; } = [];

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
            var checker = await service.CheckerFor(request.Language).ConfigureAwait(true);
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
            if (ranges.Count > 0 && !Fields.Contains(request.Element))
            {
                Fields.Add(request.Element);
            }

            return outcome;
        });
    }

    public bool RequestSuggestions(SpellSuggestionRequest request)
    {
        if (!service.IsOn)
        {
            return false;
        }

        _ = SuggestAsync(request);
        return true;
    }

    private async Task SuggestAsync(SpellSuggestionRequest request)
    {
        IReadOnlyList<string> list = [];
        try
        {
            if (await service.CheckerFor(request.Language).ConfigureAwait(true) is { } checker)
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
