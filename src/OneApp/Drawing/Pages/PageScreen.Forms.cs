using OneRender.Interaction;

namespace OneApp.Rendering;

// What the page asks of its window for form controls: the file chooser of a file input and, where the system has one, a colour or date picker.
internal sealed partial class PageScreen
{
    private IFormHost? _formHost;

    /// <summary>The host the page's form controls ask for choosers; null leaves them to report the request as unavailable. Applied to each page this screen creates.</summary>
    internal IFormHost? FormHost
    {
        get => _formHost;
        set
        {
            _formHost = value;
            if (Interactive is { } p)
            {
                p.FormHost = value;
            }
        }
    }

    /// <summary>
    /// Gives the page an answer a chooser produced after the request returned, and shows what it changed. The page may have been replaced or the
    /// control removed in the meantime; the answer is then dropped. The answer itself says when it has nothing to do (returns <see cref="InputOutcome.None"/>);
    /// an exception from it reaches the caller.
    /// </summary>
    internal void Complete(InteractivePage page, Func<InteractivePage, InputOutcome> answer)
    {
        if (!ReferenceEquals(Interactive, page))
        {
            return;
        }

        // An answer that cannot be given (the control is not in the page) is the caller's to check; nothing is swallowed here.
        var outcome = answer(page);
        Apply(outcome);
    }
}
