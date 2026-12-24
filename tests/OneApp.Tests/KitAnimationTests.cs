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
        // The host's clock is the test's: the sixteen samples are 125 ms apart on any machine, however long a frame takes to draw.
        var now = host.Now;
        host.TimeSource = () => now;
        host.Step(0);
        var hashes = new HashSet<string>();
        var previous = "";
        var saved = Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES");
        // Two seconds of frames: long enough for the spinner to turn twice and the sweep to cross the bar.
        for (var i = 0; i < 16; i++)
        {
            now += 125;
            host.Step(0);
            var frame = host.MainWindow.CaptureRasterized();
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame.Rgba));
            Assert.True(hash != previous, $"nothing moved between samples {i - 1} and {i}");
            hashes.Add(previous = hash);
            if (saved is { Length: > 0 })
            {
                frame.SavePng(Path.Combine(saved, $"animations-{i:D2}.png"));
            }
        }

        // Every sampled frame shows something moved, and nothing threw on the way.
        Assert.True(hashes.Count >= 12, $"only {hashes.Count} distinct frames in 16 samples");
    }
}
