namespace OneApp.Harness;

// The verb that opens and closes the page's dialogs and popovers, as the DOM methods do.
internal sealed partial class Verbs
{
    private Verb ElementVerb => new("element",
        "Opens or closes a dialog or popover of a component page the way the DOM's methods do: 'showModal' (show() for 'show') opens a dialog, 'close' closes it and raises close, 'showPopover' and 'hidePopover' act on an element with the popover attribute and raise "
        + "beforetoggle and toggle. A modal dialog answers Escape (press it with the 'press' verb) with cancel, then close. The element needs an id. Result {selector, action, done, open}: done is false when the action did nothing (already in that state, "
        + "or a beforetoggle handler cancelled showing a popover); open is the element's open attribute for a dialog and, for a popover, whether it is showing. Errors: no_match, invalid (not a dialog or popover, or no id).",
        Schema(Props(
            SelectorProp,
            IndexProp,
            Prop("action", "string", "show, showModal, close, showPopover or hidePopover.", ",\"enum\":[\"show\",\"showModal\",\"close\",\"showPopover\",\"hidePopover\"]")), "\"selector\",\"action\""), true,
        a =>
        {
            var page = Page;
            var selector = a.RequiredString("selector");
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var action = a.Choice("action", "show", "showModal", "close", "showPopover", "hidePopover") ?? throw HarnessException.Invalid("'element' needs an 'action'.");
            var el = Find(selector, index, out _);
            var id = page.GetAttribute(el, "id");
            if (string.IsNullOrEmpty(id))
            {
                throw HarnessException.Invalid($"'{selector}' has no id; give the dialog or popover an id.");
            }

            var dialog = action is "show" or "showModal" or "close";
            if (dialog != (el.LocalName == "dialog") || (!dialog && page.GetAttribute(el, "popover") is null))
            {
                throw HarnessException.Invalid($"'{selector}' is not a {(dialog ? "dialog" : "popover")}.");
            }

            // showPopover on a popover that already shows, like hidePopover on a hidden one, does nothing.
            var done = (dialog || W.IsPopoverShowing(id) != (action == "showPopover")) && action switch
            {
                "show" => W.ShowDialog(id),
                "showModal" => W.ShowModalDialog(id),
                "close" => W.CloseDialog(id),
                "showPopover" => W.SetPopover(id, true),
                _ => W.SetPopover(id, false),
            };
            Settle();
            _host.Step(0);
            // The page handed out new nodes while it applied the change; read the element again.
            el = Find(selector, index, out _);
            var open = dialog ? page.GetAttribute(el, "open") is not null : W.IsPopoverShowing(id);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteString("selector", selector);
            w.WriteString("action", action);
            w.WriteBoolean("done", done);
            w.WriteBoolean("open", open);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
