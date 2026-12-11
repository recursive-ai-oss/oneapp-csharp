using RecursiveAI.OneHtml.Mutation;
using OneApp.Rendering;
using OneRender.Interaction;
using RecursiveAI.OneHtml;

namespace OneApp;

// One window's side of spell checking: answers the page's requests from the app's service and remembers which fields it marked, for the harness.
internal sealed class WindowSpelling : ISpellingHost
{
    private readonly SpellingService service;
    private readonly PageScreen screen;
    private readonly AnswerBatch<(InteractivePage Page, SpellCheckRequest Request, List<SpellRange> Ranges)> _answers;

    internal WindowSpelling(SpellingService service, PageScreen screen)
    {
        this.service = service;
        this.screen = screen;
        // Answers finish on the UI thread one by one; running them in one posted step applies them all and repaints once.
        var context = SynchronizationContext.Current;
        _answers = new(run => { if (context is null) { run(); } else { context.Post(_ => run(), null); } }, Apply);
    }

    private HashSet<MutableNode> FieldSet { get; } = [];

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
                FieldSet.Remove(Fields[i]);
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

        _answers.Add((page, request, ranges));
    }

    // All the answers that came in since the last step, in one repaint. The page may have been replaced since an answer was asked for; those are dropped.
    private void Apply(IReadOnlyList<(InteractivePage Page, SpellCheckRequest Request, List<SpellRange> Ranges)> batch)
    {
        foreach (var group in batch.GroupBy(a => a.Page))
        {
            var answers = group.ToList();
            try
            {
                CompleteGroup(group.Key, answers);
            }
            catch (ArgumentException)
            {
                // A field that left the page while it was being checked: nothing to mark.
            }
        }
    }

    private void CompleteGroup(InteractivePage page, List<(InteractivePage Page, SpellCheckRequest Request, List<SpellRange> Ranges)> answers) =>
        screen.Complete(page, p =>
        {
            var outcome = InputOutcome.None;
            foreach (var (_, request, ranges) in answers)
            {
                outcome |= p.CompleteSpellCheck(request, ranges);
                if (ranges.Count > 0 && StableHandle(p, request.Element) is { IsNull: false } field && FieldSet.Add(field))
                {
                    Fields.Add(field);
                }
            }

            return outcome;
        });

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

    public bool RequestSuggestions(SpellSuggestionRequest request)
    {
        if (!service.IsOn)
        {
            return false;
        }

        _ = SuggestAsync(request, request.Language);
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
