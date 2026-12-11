using OneApp;
using OnePlatform.Shell;

namespace SecretsSample;

/// <summary>Stores a secret in the system's keychain, reads it back, deletes it, and shows and writes down what happened.</summary>
public static class Program
{
    /// <summary>Runs until the window closes.</summary>
    public static int Main(string[] args)
    {
        var headless = args.Contains("--headless");
        var page = new SecretsPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "OneApp Secrets",
            AppId = "dev.example.secrets",
            Width = 420,
            Height = 800,
            Backend = headless ? OnePlatform.PlatformBackendKind.Headless : OnePlatform.PlatformBackendKind.Auto,
            UseGpu = !headless,
        });
        host.Post(() => _ = RoundTripAsync(host, page));
        host.Run();
        return 0;
    }

    private static async Task RoundTripAsync(AppHost host, SecretsPage page)
    {
        string line;
        try
        {
            const string service = "dev.example.secrets";
            await host.Shell.SetSecretAsync(service, "token", "s3cret-value");
            var back = await host.Shell.GetSecretAsync(service, "token");
            var deleted = await host.Shell.DeleteSecretAsync(service, "token");
            var gone = await host.Shell.GetSecretAsync(service, "token");
            line = back == "s3cret-value" && deleted && gone is null ? "secret round trip ok" : $"secret round trip WRONG back={back} deleted={deleted} gone={gone}";
        }
        catch (Exception e) when (e is ShellUnavailableException or SecretStoreException)
        {
            line = "secret store unavailable: " + e.Message;
        }

        page.Show(line);
        Console.WriteLine(line);
        File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "secrets-result.txt"), line);
    }
}
