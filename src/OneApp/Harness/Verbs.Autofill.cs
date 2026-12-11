namespace OneApp.Harness;

// Autofill as the system sees it: what the window described to it, and a fill delivered the way the system's own fill arrives.
internal sealed partial class Verbs
{
    private Verb AutofillVerb => new("autofill",
        "Reports what the window has described to the system's autofill and password manager now: the form the person is in (focus a field of it first with 'click' or 'focus'). "
        + "Returns {support, note, open, focusedId, fields:[{id, element, kind, hint, label, secret, visible, x, y, width, height, value, valueLength}]}: 'support' lists what this system does with it (hints, fill, save, accessibility), "
        + "'open' says whether a form is described, boxes are in CSS pixels, and 'id' is what 'autofill_fill' takes. Values of password fields are never returned: 'value' is null and 'valueLength' says how many characters it holds.",
        Schema(""), true,
        a =>
        {
            var window = W.Window;
            var caps = window.Autofill;
            var fields = window.AutofillFields;
            var scale = Scale;
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteStartArray("support");
            foreach (var flag in Enum.GetValues<OnePlatform.AutofillSupport>())
            {
                if (flag != OnePlatform.AutofillSupport.None && (caps.Support & flag) != 0)
                {
                    w.WriteStringValue(flag.ToString().ToLowerInvariant());
                }
            }

            w.WriteEndArray();
            w.WriteString("note", caps.Note);
            w.WriteBoolean("open", fields.Count > 0);
            w.WriteNumber("focusedId", window.AutofillFocusedId);
            w.WriteStartArray("fields");
            foreach (var f in fields)
            {
                w.WriteStartObject();
                w.WriteNumber("id", f.Id);
                var node = W.Screen.AutofillNodeOf(f.Id);
                w.WriteString("element", node.IsNull ? null : Describe(node));
                w.WriteString("kind", f.Kind.ToString().ToLowerInvariant());
                w.WriteString("hint", f.Hint.ToString());
                w.WriteString("label", f.Label);
                w.WriteBoolean("secret", f.IsPassword);
                w.WriteBoolean("visible", f.IsVisible);
                w.WriteNumber("x", Math.Round(f.Bounds.X / scale, 1));
                w.WriteNumber("y", Math.Round(f.Bounds.Y / scale, 1));
                w.WriteNumber("width", Math.Round(f.Bounds.Width / scale, 1));
                w.WriteNumber("height", Math.Round(f.Bounds.Height / scale, 1));
                if (f.IsPassword)
                {
                    w.WriteNull("value");
                }
                else
                {
                    w.WriteString("value", f.Value is null ? null : Clip(f.Value, 200));
                }

                w.WriteNumber("valueLength", f.Value?.Length ?? 0);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    private Verb AutofillFillVerb => new("autofill_fill",
        "Delivers a fill to one described field as the system does when the person picks a credential: the value is set, then 'input' and 'change' run on the field, as for typing. "
        + "Name the field by the 'id' that 'autofill' reports, or by 'selector' (and 'index') of an element in the described form. Fails with 'no_match' when the field is not described, and 'unavailable' when this system does not fill. "
        + "Returns the field's id and element, and its value unless it is a password (then only 'valueLength').",
        Schema(Props(
            Prop("id", "integer", "The field's id from 'autofill'.", ",\"minimum\":1"),
            SelectorProp,
            IndexProp,
            Prop("text", "string", "The text to fill in.")), "\"text\""), true,
        a =>
        {
            var window = W.Window;
            var text = a.RequiredString("text");
            if ((window.Autofill.Support & OnePlatform.AutofillSupport.Fill) == 0)
            {
                throw new HarnessException("unavailable", "This system does not fill fields through the window: its password managers use the accessibility tree.");
            }

            var fields = window.AutofillFields;
            var id = a.Int("id", 1, int.MaxValue);
            var selector = a.String("selector");
            if ((id is null) == (selector is null))
            {
                throw HarnessException.Invalid("Give either 'id' (from 'autofill') or 'selector'.");
            }

            if (selector is not null)
            {
                var target = Find(selector, a.Int("index", 0, int.MaxValue) ?? 0, out _);
                id = fields.Select(f => f.Id).Cast<int?>().FirstOrDefault(i => W.Screen.AutofillNodeOf(i!.Value).Equals(target));
            }

            var row = fields.FirstOrDefault(f => f.Id == id)
                ?? throw new HarnessException("no_match", fields.Count == 0
                    ? "No form is described to the system. Focus a field of the form first."
                    : $"No described field matches. Described ids: {string.Join(", ", fields.Select(f => f.Id))}.");
            _host.Platform.Injector.Autofill(window.Id, row.Id, text);
            Settle();
            var node = W.Screen.AutofillNodeOf(row.Id);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteNumber("id", row.Id);
            w.WriteString("element", node.IsNull ? null : Describe(node));
            var now = node.IsNull ? "" : Page.GetValue(node);
            if (row.IsPassword)
            {
                w.WriteNull("value");
            }
            else
            {
                w.WriteString("value", Clip(now, 200));
            }

            w.WriteNumber("valueLength", now.Length);
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });
}
