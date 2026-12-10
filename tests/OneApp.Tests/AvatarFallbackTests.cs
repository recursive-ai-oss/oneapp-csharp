using OnePlatform;

namespace OneApp.Tests;

/// <summary>A kit avatar whose picture cannot be loaded gives up the picture: the page fires <c>error</c> at the image, the avatar removes it and the initials show.</summary>
public sealed class AvatarFallbackTests
{
    private static AppHost Open(AvatarStage stage) =>
        AppHost.Create(new AppOptions(stage) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 120, Height = 100 });

    private static int Images(AppHost host) => host.Page!.Page.Document.Root.QuerySelectorAll("img").Count;

    private static (int R, int G, int B) At(CapturedFrame f, int x, int y) => (f.Rgba[((y * f.Width) + x) * 4], f.Rgba[(((y * f.Width) + x) * 4) + 1], f.Rgba[(((y * f.Width) + x) * 4) + 2]);

    // The avatar is 32 px at (20, 20). A point near its left edge, off the centred initials, shows the fill: muted grey, not the page's white and
    // not a broken-image icon's ink.
    private static void AssertInitialsOnMuted(CapturedFrame f)
    {
        var (r, g, b) = At(f, 23, 36);
        Assert.True(r is > 230 and < 250 && g is > 230 and < 250 && b is > 230 and < 250, $"expected the muted fill, got {r},{g},{b}");
        var dark = 0;
        for (var y = 24; y < 48; y++)
        {
            for (var x = 24; x < 48; x++)
            {
                var (pr, pg, pb) = At(f, x, y);
                if (pr < 160 && pg < 160 && pb < 160)
                {
                    dark++;
                }
            }
        }

        Assert.True(dark is > 5 and < 150, $"expected initials ink only, found {dark} dark pixels");
    }

    [Theory]
    [InlineData("missing-avatar.png")]
    [InlineData("https://example.invalid/nobody.png")]
    [InlineData("data:image/png;base64,AAAA")]
    public void ShowInitialsWhenAvatarImageIsUnavailable(string src)
    {
        var stage = new AvatarStage { Src = src };
        using var host = Open(stage);
        host.Step(0);
        host.Step(0);

        // A picture on a server is fetched in the background: the page gives up on it when the fetch fails, a moment later.
        for (var until = DateTime.UtcNow.AddSeconds(20); Images(host) > 0 && DateTime.UtcNow < until;)
        {
            host.Step(20);
        }

        var frame = host.CaptureRasterized();
        if (Environment.GetEnvironmentVariable("AVATAR_CAPTURE_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllBytes(Path.Combine(dir, $"avatar-{src.Length}.png"), frame.ToPng());
        }

        Assert.Equal(0, Images(host));
        AssertInitialsOnMuted(frame);
    }

    [Fact]
    public void ShowInitialsWhenAvatarImageIsUnavailableAndSrcIsSetToNullAfterwards()
    {
        var stage = new AvatarStage { Src = "missing-avatar.png" };
        using var host = Open(stage);
        host.Step(0);
        host.Step(0);
        Assert.Equal(0, Images(host));
        stage.Src = null;
        host.Step(0);
        Assert.Equal(0, Images(host));
        AssertInitialsOnMuted(host.CaptureRasterized());
    }
}
