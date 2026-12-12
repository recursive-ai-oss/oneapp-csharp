using OneApp;

namespace DashFootprint;

public static class Program
{
    // ONEAPP_BACKEND=headless runs without a window; anything else opens one (GPU presenter when the machine has a device, CPU presenter with
    // CPU=1). SPELL=off turns spell checking off. ROWS sets the model size (default 50,000).
    public static int Main()
    {
        var rows = int.TryParse(Environment.GetEnvironmentVariable("ROWS"), out var n) ? n : 50_000;
        var page = new MainPage(rows);
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Dash", AppId = "dev.example.dashfootprint", Width = 900, Height = 600,
            Spellcheck = Environment.GetEnvironmentVariable("SPELL") == "off" ? SpellcheckSetting.Off : SpellcheckSetting.On,
            UseGpu = Environment.GetEnvironmentVariable("CPU") is null,
        });
        host.Run();
        return 0;
    }
}
