using System.Diagnostics;
using System.Globalization;
using System.Text;
using OneApp;
using OnePlatform;

// What an edit costs with the accessibility bridge on and off, as the page grows: a typed character, a label rename, a row added and removed, a hover
// moving over rows and Enter in an editor. The bridge's share is the difference between the two runs; the engine's is the run with it off.
//
//   AccessScale --rows 1000,20000,100000 --accessibility off|on
//
// With "on" the app must run where an AT-SPI bus is up (session.sh starts one in a nested session of its own); the bridge then also pays for the
// objects it exports and the events it emits. Times are milliseconds: the edit and the two loop turns after it, the median of 15 runs after 3 warm-ups.
var rowCounts = Opt("--rows", "1000,20000,100000").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
var on = Opt("--accessibility", "off") == "on";
Console.WriteLine($"accessibility {(on ? "on (bus)" : "off")}");
Console.WriteLine("rows        char   label  row-add  row-del    hover    enter");
foreach (var rows in rowCounts)
{
    Run(rows, on);
}

return 0;

string Opt(string name, string fallback) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;

static void Run(int rows, bool on)
{
    var html = new StringBuilder("<!DOCTYPE html><style>.r{margin:0}.r:hover{background:#eee}#ed{min-height:20px;border:1px solid #888}</style><body style=\"margin:0;font:14px/20px sans-serif\">");
    html.Append("<label id=lb for=f>Name</label><input id=f value=hello style=\"width:300px;height:24px;box-sizing:border-box\">");
    html.Append("<div id=ed contenteditable=true><p>one</p><p>two</p></div><ul id=list style=\"margin:0;padding:0;list-style:none\">");
    for (var i = 0; i < rows; i++)
    {
        html.Append(CultureInfo.InvariantCulture, $"<li class=r>row {i}</li>");
    }

    html.Append("</ul></body>");
    using var host = AppHost.Create(new AppOptions(html.ToString())
    {
        Title = "Access scale",
        AppId = "dev.oneapp.accessscale",
        Width = 960,
        Height = 700,
        Backend = PlatformBackendKind.Headless,
        UseGpu = false,
        Accessibility = on ? AccessibilityMode.On : AccessibilityMode.Off,
    });
    for (var i = 0; i < 400 && on && host.AccessibilityStatus.State != AccessibilityState.Active; i++)
    {
        host.Step(10);
        Thread.Sleep(10);
    }

    if (on && host.AccessibilityStatus.State != AccessibilityState.Active)
    {
        throw new InvalidOperationException("the accessibility bus did not come up: " + host.AccessibilityStatus.Detail);
    }

    host.Step(0);
    host.Step(0);
    var id = host.Window.Id;
    var input = host.Platform.Injector;
    var md = host.Page!.MutableDocument!;

    double Time(Action act)
    {
        var all = new List<double>();
        for (var i = 0; i < 18; i++)
        {
            var sw = Stopwatch.StartNew();
            act();
            host.Step(0);
            host.Step(0);
            if (i >= 3)
            {
                all.Add(sw.Elapsed.TotalMilliseconds);
            }
        }

        all.Sort();
        return all[all.Count / 2];
    }

    void Click(string selector)
    {
        var b = host.BoundsOf(selector.TrimStart('#'))!.Value;
        input.PointerMove(id, b.X + 5, b.Y + 5);
        input.PointerButton(id, MouseButton.Left, true);
        input.PointerButton(id, MouseButton.Left, false);
        host.Step(0);
        host.Step(0);
    }

    Click("#f");
    var chars = Time(() => input.Text(id, "k"));
    var n = 0;
    var label = Time(() => md.Root.QuerySelector("#lb").SetTextContent("Name " + n++));
    var list = md.Root.QuerySelector("#list");
    var mid = list.FirstChild;
    for (var i = 0; i < rows / 2 && !mid.IsNull; i++)
    {
        mid = mid.NextSibling;
    }

    var added = new List<RecursiveAI.OneHtml.Mutation.MutableNode>();
    var rowAdd = Time(() =>
    {
        var li = md.CreateElement("li");
        li.SetAttribute("class", "r");
        li.AppendChild(md.CreateTextNode("new " + n++));
        list.InsertBefore(li, mid);
        added.Add(li);
    });
    var rowDel = Time(() =>
    {
        if (added.Count > 0)
        {
            added[^1].Remove();
            added.RemoveAt(added.Count - 1);
        }
    });
    var step = 0;
    var hover = Time(() => input.PointerMove(id, 100 + (step * 7 % 300), 60 + (step++ * 20 % 600)));
    Click("#ed");
    var enter = Time(() => input.KeyPress(id, Key.Enter));
    Console.WriteLine($"{rows,-9} {chars,7:F2} {label,7:F2} {rowAdd,8:F2} {rowDel,8:F2} {hover,8:F2} {enter,8:F2}");
}
