using OneRender.Style;
using OneRender.Text;
using RecursiveAI.OneHtml;

namespace OneApp.Harness;

// What a piece of text is drawn with: which family each run falls to, so a missing font shows up as a family name and not as empty boxes.
internal sealed partial class Verbs
{
    private Verb FontsVerb => new("fonts",
        "Which font draws each run of text: shapes the text of the first match of 'selector' (or 'text') the way the page does, with the element's computed font-family and language (the nearest lang attribute), or the 'family' and 'lang' given, and reports every run as {text, family, installed}. 'installed' is true when the face is an installed system font rather than a packaged or app font. 'missing' counts characters no font has (drawn as empty boxes). 'systemFonts' says whether the app uses installed fonts at all.",
        Schema(Props(SelectorProp, IndexProp,
            Prop("text", "string", "Text to shape instead of the element's own text."),
            Prop("family", "string", "A CSS font-family list to use instead of the element's, for example \\\"'Noto Sans CJK JP', sans-serif\\\"."),
            Prop("lang", "string", "A BCP 47 language tag to use instead of the element's lang."))),
        false,
        a =>
        {
            var selector = a.String("selector") ?? "body";
            var index = a.Int("index", 0, int.MaxValue) ?? 0;
            var el = Find(selector, index, out _);
            var text = a.String("text") ?? TextOf(el);
            var family = a.String("family");
            var lang = a.String("lang");
            if (family is null)
            {
                _ = Page.Layout;
                var (styled, fragment) = Boxes(el);
                family = styled.IsValid ? ComputedStyleSerializer.Get(styled, "font-family", fragment) : null;
            }

            if (lang is null)
            {
                for (var n = el; !n.IsNull && n.Kind == NodeKind.Element && lang is null; n = n.Parent)
                {
                    var l = n.GetAttribute("lang");
                    lang = string.IsNullOrWhiteSpace(l) ? null : l.Trim();
                }
            }

            var fonts = _host.Drawer.Fonts;
            var request = new FontRequest(ParseFamilies(family), 16, language: lang);
            var shaped = fonts.TextProvider.Shaper.Shape(text.AsSpan(0, Math.Min(text.Length, 4096)), request);
            using var o = new JsonOut();
            var w = o.Writer;
            w.WriteStartObject();
            w.WriteBoolean("systemFonts", fonts.SystemFonts is not null);
            w.WriteString("family", family);
            w.WriteString("lang", lang);
            w.WriteNumber("missing", shaped.MissingGlyphCount);
            w.WriteStartArray("runs");
            foreach (var seg in shaped.Segments)
            {
                w.WriteStartObject();
                w.WriteString("text", shaped.Text.Slice(seg.TextStart, seg.TextLength).ToString());
                w.WriteString("family", seg.Face.FamilyName);
                w.WriteBoolean("installed", fonts.IsInstalled(seg.Face.FamilyName));
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
            return new VerbResult(o.Finish());
        });

    // A font-family value as computed style prints it: names or keywords separated by commas, names possibly quoted.
    private static FontFamilyName[] ParseFamilies(string? value)
    {
        var list = new List<FontFamilyName>();
        foreach (var part in (value ?? "serif").Split(','))
        {
            var name = part.Trim().Trim('"', '\'').Trim();
            if (name.Length == 0)
            {
                continue;
            }

            var generic = FontFamilyName.GenericFromKeyword(name);
            list.Add(generic != GenericFamily.None && !part.Contains('"') && !part.Contains('\'') ? FontFamilyName.OfGeneric(generic) : new FontFamilyName(name));
        }

        return [.. list];
    }
}
