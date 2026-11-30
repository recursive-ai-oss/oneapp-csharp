using System.Net;
using System.Text;
using OneApp;
using OneUI.Components;
using OneUI.Components.Reference;
using TodoSample;

// Renders the browser sample's page state natively: the same Todo components run against OneUI's reference document, the document is written
// out as HTML, and OneRender paints it. The output sits next to a Chrome capture of the same state for a side-by-side look.
//
//   BrowserCompare <out.png> [<out.html>]
if (args.Length < 1)
{
    Console.Error.WriteLine("usage: BrowserCompare <out.png> [<out.html>]");
    return 2;
}

(ReferenceDocument Dom, TodoApp App) Make(string heading, params string[] titles)
{
    var dom = new ReferenceDocument();
    var ctx = new UiContext(dom);
    dom.Context = ctx;
    var app = ctx.Mount(new TodoApp { Heading = heading });
    foreach (string t in titles)
    {
        dom.Input("#new-title", t);
        dom.Press("#new-title", "Enter");
    }

    return (dom, app);
}

// The state of the browser run's fourth step: "Todo" with two rows, the first done; "Groceries" with two rows.
var (a, _) = Make("Todo", "Write the docs", "Ship it");
a.Click("li:nth-child(1) input");
var (b, _) = Make("Groceries", "Milk", "Eggs");

var css = new StringBuilder();
foreach (var (key, text) in a.StyleSheets.Concat(b.StyleSheets).DistinctBy(s => s.Key))
{
    css.Append(text).Append('\n');
}

string html = $$"""
    <!doctype html>
    <html><head><style>
    body { font: 14px sans-serif; margin: 24px; }
    .row { display: flex; gap: 24px; align-items: flex-start; }
    .host { display: block; width: 320px; border: 1px solid #e5e5e5; border-radius: 8px; }
    {{css}}
    </style></head><body><div class="row">
    <div class="host">{{Serialize(a.Root)}}</div>
    <div class="host">{{Serialize(b.Root)}}</div>
    </div></body></html>
    """;

if (args.Length > 1)
{
    File.WriteAllText(args[1], html);
}

CapturedFrame frame = PageCapture.Rasterize(html, 900, 700);
frame.SavePng(args[0]);
Console.WriteLine($"wrote {args[0]} ({frame.Width}x{frame.Height})");
return 0;

static string Serialize(DomNode n)
{
    var sb = new StringBuilder();
    foreach (DomNode c in n.Children)
    {
        Write(sb, c);
    }

    return sb.ToString();
}

static void Write(StringBuilder sb, DomNode n)
{
    if (!n.IsElement)
    {
        sb.Append(WebUtility.HtmlEncode(n.Text ?? ""));
        return;
    }

    sb.Append('<').Append(n.Tag);
    foreach (var (k, v) in n.Attributes)
    {
        if (k != "class")
        {
            sb.Append(' ').Append(k).Append("=\"").Append(WebUtility.HtmlEncode(v)).Append('"');
        }
    }

    List<string> classes = [.. n.Classes];
    if (n.GetAttribute("class") is { } c0)
    {
        classes.InsertRange(0, c0.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    if (classes.Count > 0)
    {
        sb.Append(" class=\"").Append(WebUtility.HtmlEncode(string.Join(' ', classes.Distinct()))).Append('"');
    }

    if (n.Properties.TryGetValue("checked", out string? ck) && ck == "true")
    {
        sb.Append(" checked");
    }

    if (n.Properties.TryGetValue("value", out string? val) && val.Length > 0)
    {
        sb.Append(" value=\"").Append(WebUtility.HtmlEncode(val)).Append('"');
    }

    if (n.Style.Count > 0)
    {
        sb.Append(" style=\"").Append(string.Join(';', n.Style.Select(kv => kv.Key + ':' + kv.Value))).Append('"');
    }

    sb.Append('>');
    if (n.Tag is not ("input" or "br" or "img"))
    {
        foreach (DomNode c in n.Children)
        {
            Write(sb, c);
        }

        sb.Append("</").Append(n.Tag).Append('>');
    }
}
