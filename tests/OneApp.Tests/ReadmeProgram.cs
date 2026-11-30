namespace OneApp.Tests;

/// <summary>The program the README shows. It is compiled so the text stays true; the test opens the same component headlessly.</summary>
internal static class ReadmeProgram
{
    public static void Run()
    {
        // snippet:begin
        using var host = AppHost.Create(new AppOptions(new Counter()) { Title = "Counter", AppId = "org.example.Counter" });
        host.Run();
        // snippet:end
    }
}
