namespace OneApp.Harness;

// Find in page, driven the way the find bar is: open it with a query, step through the matches, close it.
internal sealed partial class Verbs
{
    private Verb FindVerb => new("find",
        "Reads, and with arguments drives, the addressed window's find bar, as Ctrl+F does. 'query' opens the bar and searches (an empty string clears the highlights and keeps the bar open); "
        + "'step' moves the active match ('next', 'previous'; wraps around); 'close' closes the bar as Escape does. With no argument it only reads. "
        + "Returns {open, query, count, active}: whether the bar is open, its text, how many matches the page has, and the 0-based index of the active (orange) one or -1. "
        + "The bar is drawn over the page, not part of its document, so 'capture' shows it and 'dom' does not.",
        Schema(Props(
            Prop("query", "string", "The text to find; opens the bar."),
            OneOf("step", "Move the active match: next or previous.", "next", "previous"),
            Prop("close", "boolean", "Close the bar and clear the highlights."))),
        true,
        a =>
        {
            if (W.IsClosed)
            {
                throw new HarnessException("no_window", "The window is closed.");
            }

            var query = a.String("query");
            var step = a.Choice("step", "next", "previous");
            var close = a.Bool("close") == true;
            if (close && (query is not null || step is not null))
            {
                throw HarnessException.Invalid("'close': give 'close' alone.");
            }

            if (close)
            {
                W.CloseFind();
            }
            else
            {
                if (query is not null)
                {
                    W.SetFindQuery(query);
                }

                if (step is not null)
                {
                    if (!W.IsFindOpen)
                    {
                        throw HarnessException.Invalid("'step': the find bar is not open; give 'query' first.");
                    }

                    W.FindNext(step == "next");
                }
            }

            W.EnsurePage();
            Settle();
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("open", W.IsFindOpen);
            w.WriteString("query", W.FindQuery);
            w.WriteNumber("count", W.FindCount);
            w.WriteNumber("active", W.FindActiveIndex);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
