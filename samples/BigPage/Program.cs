using System.Globalization;
using System.Text;
using OneApp;
using OnePlatform;

// One text field above a long plain page, for measuring what typing, pointer moves and idling cost as the page grows.
//
//   BigPage --rows 100000     how many rows the page has (20000 by default)
//   BigPage --headless        no window or GPU; drive it through the development listener (`oneapp type`, `hover`, `status`)
int rows = 20_000;
int at = Array.IndexOf(args, "--rows");
if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
{
    rows = n;
}

var html = new StringBuilder("<style>.r{margin:0}.r:hover{background:#eee}</style><body style=\"margin:0;font:14px/20px sans-serif\"><input id=\"f\" style=\"width:300px;height:24px;box-sizing:border-box\"><div>");
for (int i = 0; i < rows; i++)
{
    html.Append(CultureInfo.InvariantCulture, $"<p class=\"r\">row {i}</p>");
}

html.Append("</div></body>");
bool headless = args.Contains("--headless");
using var host = AppHost.Create(new AppOptions(html.ToString())
{
    Title = "Big page",
    AppId = "dev.recursiveai.oneapp.bigpage",
    Width = 960,
    Height = 700,
    Backend = headless ? PlatformBackendKind.Headless : PlatformBackendKind.Auto,
    UseGpu = !headless,
});
host.Run();
return 0;
