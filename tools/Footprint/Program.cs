using System.Text;
using OneApp;

// PAGE=rows:20000 | doc:8000 | area:3000 | hello ; IDLETRIM=<ms> (0 = off, unset = the default).
var spec = (Environment.GetEnvironmentVariable("PAGE") ?? "hello").Split(':');
var n = spec.Length > 1 ? int.Parse(spec[1]) : 0;
var sb = new StringBuilder("<!doctype html><html><head><meta charset=utf-8><style>body{margin:8px;font:14px sans-serif}");
sb.Append(".r{display:flex;gap:8px;align-items:center;padding:2px 4px;border-bottom:1px solid #ddd}.r b{flex:1}#sc{height:480px;overflow:auto;border:1px solid #888}");
sb.Append("#ed{outline:1px solid #888;padding:4px}textarea{width:700px;height:400px}</style></head><body>");
switch (spec[0])
{
    case "rows":
        sb.Append("<input id=f value=''><div id=sc>");
        for (var i = 0; i < n; i++)
        {
            sb.Append("<div class=r><b>Item number ").Append(i).Append("</b><span>detail ").Append(i % 97).Append("</span><button>Open</button></div>");
        }

        sb.Append("</div>");
        break;
    case "doc":
        sb.Append("<div id=ed contenteditable=true>");
        for (var i = 0; i < n; i++)
        {
            sb.Append("<p>Paragraph ").Append(i).Append(" of the long document: the quick brown fox jumps over the lazy dog, again and again, to fill a line or two of text for layout.</p>");
        }

        sb.Append("</div>");
        break;
    case "area":
        sb.Append("<textarea id=ta>");
        for (var i = 0; i < n; i++)
        {
            sb.Append("Line ").Append(i).Append(" of the text area, some words to fill it\n");
        }

        sb.Append("</textarea>");
        break;
    default:
        sb.Append("<h1>Hello</h1><input id=f>");
        break;
}

sb.Append("</body></html>");
var options = new AppOptions(sb.ToString()) { Title = "Footprint", AppId = "dev.example.footprint", Width = 800, Height = 600 };
#if !BASELINE
if (Environment.GetEnvironmentVariable("IDLETRIM") is { Length: > 0 } t)
{
    options = new AppOptions(options) { IdleTrim = TimeSpan.FromMilliseconds(double.Parse(t)) };
}
#endif
if (Environment.GetEnvironmentVariable("GCLOG") is not null)
{
    // Managed bytes against what the process holds, every two seconds, so a trim can be told from a trim that gave nothing back.
    new Thread(() =>
    {
        while (true)
        {
            var i = GC.GetGCMemoryInfo();
            Console.WriteLine($"gc managed={GC.GetTotalMemory(false) >> 20}MB heap={i.HeapSizeBytes >> 20}MB committed={i.TotalCommittedBytes >> 20}MB fragmented={i.FragmentedBytes >> 20}MB gen2={GC.CollectionCount(2)}");
            Thread.Sleep(2000);
        }
    }) { IsBackground = true }.Start();
}

using var host = AppHost.Create(options);
host.Run();
