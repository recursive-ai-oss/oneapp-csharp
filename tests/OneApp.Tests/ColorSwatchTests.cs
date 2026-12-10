namespace OneApp.Tests;

/// <summary>A colour input shows its colour as a swatch inside its box, as a browser's does, black when it has no value.</summary>
public sealed class ColorSwatchTests
{
    private static (byte R, byte G, byte B) Centre(string html, string id, out string png, double zoom = 1)
    {
        using var host = AppHost.Create(new AppOptions(html)
        {
            Width = 320,
            Height = 160,
            UseGpu = false,
            Backend = OnePlatform.PlatformBackendKind.Headless,
            AppId = "org.example.ColorSwatch",
            Title = "Swatch",
        });
        host.Step(0);
        if (zoom != 1)
        {
            host.MainWindow.Zoom = zoom;
            host.Step(0);
        }

        var b = host.BoundsOf(id)!.Value;
        var frame = host.CaptureRasterized();
        var dir = Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath();
        Directory.CreateDirectory(dir);
        png = Path.Combine(dir, "swatch-" + id + "-" + zoom.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
        frame.SavePng(png);
        var rgba = frame.Rgba;
        var x = (int)(b.X + (b.W / 2));
        var y = (int)(b.Y + (b.H / 2));
        var i = ((y * frame.Width) + x) * 4;
        return (rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    private const string Style = "<style>body{margin:8px;font:14px system-ui,sans-serif}</style>";

    [Fact]
    public void TheSwatchShowsTheValue()
    {
        var c = Centre(Style + "<input id=\"c\" type=\"color\" value=\"#336699\">", "c", out _);
        Assert.Equal(((byte)0x33, (byte)0x66, (byte)0x99), c);
    }

    [Fact]
    public void AColourInputWithNoValueIsBlack()
    {
        var c = Centre(Style + "<input id=\"c\" type=\"color\">", "c", out _);
        Assert.Equal(((byte)0, (byte)0, (byte)0), c);
    }

    [Fact]
    public void TheSwatchShowsInsideAFlexRowWithALabelAsTheDesktopSampleHasIt()
    {
        var c = Centre(Style + "<div style=\"display:flex;align-items:center;gap:10px\"><label for=\"c\">Colour</label><input id=\"c\" type=\"color\" value=\"#996633\"><span>no colour chosen</span></div>", "c", out _);
        Assert.Equal(((byte)0x99, (byte)0x66, (byte)0x33), c);
    }

    [Theory]
    [InlineData(2.0, "")]
    [InlineData(1.25, "")]
    [InlineData(2.0, "<p>after</p>")]
    public void TheSwatchSurvivesAZoomThatLaysThePageOutAgain(double zoom, string after)
    {
        var c = Centre(Style + "<input id=\"c\" type=\"color\" value=\"#336699\">" + after, "c", out _, zoom);
        Assert.Equal(((byte)0x33, (byte)0x66, (byte)0x99), c);
    }

    // A component's input is made by change sets rather than parsed, and its page lays out again when the viewport changes; the swatch has to survive that.
    [Fact(Skip = "OneRender: a colour input built by edits to a MutableDocument loses its swatch when the page lays out again with a sibling after it (the centre shows the swatch's 1 px #777 border). Remove the skip once OneRender lays the swatch out again correctly.")]
    public void AComponentsSwatchSurvivesTheWindowChangingSize()
    {
        using var host = AppHost.Create(new AppOptions(new ColorParagraph())
        {
            Width = 320,
            Height = 160,
            UseGpu = false,
            Backend = OnePlatform.PlatformBackendKind.Headless,
            Title = "Swatch",
        });
        host.Step(0);
        (byte, byte, byte) Centre()
        {
            var b = host.BoundsOf("c")!.Value;
            var frame = host.CaptureRasterized();
            var dir = Environment.GetEnvironmentVariable("ONEAPP_TEST_CAPTURES") ?? Path.GetTempPath();
            Directory.CreateDirectory(dir);
            frame.SavePng(Path.Combine(dir, "swatch-component.png"));
            var i = ((((int)(b.Y + (b.H / 2))) * frame.Width) + (int)(b.X + (b.W / 2))) * 4;
            return (frame.Rgba[i], frame.Rgba[i + 1], frame.Rgba[i + 2]);
        }

        Assert.Equal(((byte)0x33, (byte)0x66, (byte)0x99), Centre());
        host.MainWindow.Zoom = 2;
        host.Step(0);
        host.MainWindow.Zoom = 1;
        host.Step(0);
        Assert.Equal(((byte)0x33, (byte)0x66, (byte)0x99), Centre());
    }
}
