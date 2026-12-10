using System.Text;
using OnePlatform;
using OnePlatform.Printing;

namespace OneApp.Tests;

/// <summary>
/// Prints a window's page through the operating system's own printing on Windows, to the "Microsoft Print to PDF" printer with an output file so nothing asks for a
/// name. The pages are bitmaps drawn at the printer's resolution. Set <c>ONEAPP_PRINT_OUT</c> to keep the file. Skipped elsewhere and where the printer is not installed.
/// </summary>
public sealed class PrintSystemTests
{
    private static string Body()
    {
        var sb = new StringBuilder("<title>System print</title><style>body{font:14px sans-serif;margin:0} h1{background:#1d4ed8;color:#fff;padding:8px} p{margin:0 0 12px} @media print{.screen{display:none}}</style><h1>Printed through the system</h1><p class=screen>screen only</p>");
        for (var i = 1; i <= 90; i++)
        {
            sb.Append("<p>Paragraph ").Append(i).Append(": the quick brown fox jumps over the lazy dog, again and again, so the page needs more than one sheet.</p>");
        }

        return sb.ToString();
    }

    [Fact]
    public async Task APageIsPrintedToMicrosoftPrintToPdfAsBitmaps()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the system print path under test is Windows'; the Linux portal is PrintPortalTests");
        var dir = Environment.GetEnvironmentVariable("ONEAPP_PRINT_OUT") is { Length: > 0 } d ? d : Path.Combine(Path.GetTempPath(), "oneapp-print-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "oneapp-print.pdf");
        File.Delete(file);
        using var host = AppHost.Create(new AppOptions(Body())
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 800,
            Height = 600,
            DesktopServices = DesktopServicesMode.Real,
        });
        host.Step(20);
        var task = host.MainWindow.PrintAsync(
            new PrintOptions
            {
                ShowDialog = false,
                OutputFile = file,
                Initial = new PrintSettings { Printer = "Microsoft Print to PDF", PaperWidthPoints = 595.2756, PaperHeightPoints = 841.8898 },
            },
            TestContext.Current.CancellationToken);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed < TimeSpan.FromSeconds(90))
        {
            host.Step(10);
        }

        Assert.True(task.IsCompleted, "the print did not finish");
        PrintResult result;
        try
        {
            result = await task;
        }
        catch (Exception e) when (e is PrintException or OnePlatform.Shell.ShellUnavailableException)
        {
            Assert.Skip("Microsoft Print to PDF is not available here: " + e.Message);
            return;
        }

        Assert.False(result.Cancelled);
        Assert.True(result.Pages >= 2, "the 90 paragraphs need more than one sheet, got " + result.Pages);
        Assert.True(File.Exists(file), "the printer wrote no file");
        var head = File.ReadAllBytes(file);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(head, 0, 4));
        Assert.True(head.Length > 20_000, "a few bitmap pages are more than " + head.Length + " bytes");
    }
}
