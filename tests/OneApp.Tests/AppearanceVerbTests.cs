#if ONEAPP_HARNESS
using OnePlatform;

namespace OneApp.Tests;

/// <summary>The <c>appearance</c> harness verb reads and overrides what the app sees of the system's appearance.</summary>
[Collection("Harness listeners")]
public sealed class AppearanceVerbTests
{
    [Fact]
    public void TheAppearanceVerbOverridesTheSystemAndShowsWhatThePageSees()
    {
        using var host = AppHost.Create(new AppOptions("<style>@media (prefers-color-scheme: dark) { p { color: rgb(1, 2, 3) } }</style><p id=t>hi</p>")
        {
            Backend = PlatformBackendKind.Headless,
            UseGpu = false,
            Width = 600,
            Height = 400,
            Harness = "unix:auto",
        });
        HarnessTests.Drive(host, null, async s =>
        {
            var start = (await s.Call("appearance", "{}")).Json;
            Assert.Equal("light", start.GetProperty("system").GetProperty("colorScheme").GetString());
            Assert.Equal("light", start.GetProperty("media").GetProperty("prefersColorScheme").GetString());

            var dark = (await s.Call("appearance", """{"colorScheme":"dark","reducedMotion":true,"textScale":1.5,"pointer":"coarse","hover":false}""")).Json;
            Assert.Equal("dark", dark.GetProperty("system").GetProperty("colorScheme").GetString());
            Assert.Equal("dark", dark.GetProperty("window").GetProperty("colorScheme").GetString());
            Assert.Equal("dark", dark.GetProperty("media").GetProperty("prefersColorScheme").GetString());
            Assert.Equal("reduce", dark.GetProperty("media").GetProperty("prefersReducedMotion").GetString());
            Assert.Equal(1.5, dark.GetProperty("textZoom").GetDouble());
            Assert.Equal("coarse", dark.GetProperty("system").GetProperty("pointer").GetString());
            var color = (await s.Call("computed_style", """{"selector":"#t","properties":["color"]}""")).Json.ToString();
            Assert.Contains("rgb(1, 2, 3)", color);

            // A desktop with a touchscreen: the primary pointer is a mouse, a finger is there too, and only any-pointer says so.
            var touch = (await s.Call("appearance", """{"pointer":"fine","hover":true,"anyPointer":"both"}""")).Json;
            Assert.Equal("fine", touch.GetProperty("system").GetProperty("pointer").GetString());
            Assert.Equal("both", touch.GetProperty("system").GetProperty("anyPointer").GetString());
            Assert.Equal("fine", touch.GetProperty("media").GetProperty("pointer").GetString());
            // The page's any-pointer is one value, and fine wins when a device has both.
            Assert.Equal("fine", touch.GetProperty("media").GetProperty("anyPointer").GetString());
            var noAnyHover = (await s.Call("appearance", """{"anyHover":false}""")).Json;
            Assert.True(noAnyHover.GetProperty("system").GetProperty("hover").GetBoolean());
            Assert.False(noAnyHover.GetProperty("system").GetProperty("anyHover").GetBoolean());

            // The app's own choice wins over the system's.
            var light = (await s.Call("appearance", """{"appColorScheme":"light"}""")).Json;
            Assert.Equal("light", light.GetProperty("media").GetProperty("prefersColorScheme").GetString());
            Assert.Equal("dark", light.GetProperty("system").GetProperty("colorScheme").GetString());

            var reset = (await s.Call("appearance", """{"reset":true,"appColorScheme":"system"}""")).Json;
            Assert.Equal("light", reset.GetProperty("system").GetProperty("colorScheme").GetString());
            Assert.Equal(1, reset.GetProperty("textZoom").GetDouble());
            return 0;
        });
    }
}
#endif
