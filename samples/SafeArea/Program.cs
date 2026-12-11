using OneApp;

// The page marks the window's edges; whether it draws under the system bars is the page's own viewport-fit.
internal static class Program
{
    internal static int Main(string[] args)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        using var host = AppHost.Create(new AppOptions(reader.ReadToEnd()) { Title = "Safe area", AppId = "dev.recursiveai.oneapp.safearea", Width = 420, Height = 800 });
        host.Run();
        return 0;
    }
}
