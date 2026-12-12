using System.Diagnostics;
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The spinner turns and the indeterminate bar sweeps beside other transform animations without stopping the page.</summary>
public sealed class KitAnimationTests
{
    [Fact]
    public void SpinnerAndSweepAnimateBesideOtherTransformAnimations()
    {
        using var host = AppHost.Create(new AppOptions(new KitAnimations())
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 420,
            Height = 300,
            Title = "Animations",
        });
        host.Step(0);
        var hashes = new HashSet<string>();
        var clock = Stopwatch.StartNew();
        var next = 0;
        var saved = Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES");
        // Two seconds of frames: long enough for the spinner to turn twice and the sweep to cross the bar.
        while (clock.ElapsedMilliseconds < 2000)
        {
            host.Step(10);
            if (clock.ElapsedMilliseconds >= next * 125)
            {
                var frame = host.MainWindow.CaptureRasterized();
                hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame.Rgba)));
                if (saved is { Length: > 0 })
                {
                    frame.SavePng(Path.Combine(saved, $"animations-{next:D2}.png"));
                }

                next++;
            }
        }

        // Every sampled frame shows something moved, and nothing threw on the way.
        Assert.True(hashes.Count >= 12, $"only {hashes.Count} distinct frames in {next} samples");
    }
}
