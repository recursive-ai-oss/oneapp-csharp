using OneRender.Forms;

namespace OneApp.Tests;

/// <summary>The look of unstyled form controls follows the app's choice; a desktop gets the desktop look unless the app asks otherwise.</summary>
public sealed class FormThemeTests
{
    private const string Html = "<body style=\"margin:8px\"><input id=\"d\" type=\"date\" value=\"2026-12-12\"></body>";

    private static (int W, int H) DateFieldSize(FormTheme? theme)
    {
        using var host = AppHost.Create(new AppOptions(Html) { Backend = OnePlatform.PlatformBackendKind.Headless, UseGpu = false, Width = 400, Height = 200, FormTheme = theme });
        host.Step(0);
        var b = host.BoundsOf("d")!.Value;
        return ((int)Math.Round(b.W), (int)Math.Round(b.H));
    }

    [Fact]
    public void ADesktopKeepsTheDesktopLookByDefault() => Assert.Equal(DateFieldSize(FormTheme.Desktop), DateFieldSize(null));

    [Fact]
    public void TheAndroidThemeGivesADateTheFieldOfAPhone()
    {
        // Chrome for Android: a fixed 10em field showing the value as plain text, where a desktop field is as wide as its segments and button.
        Assert.NotEqual(DateFieldSize(FormTheme.Desktop), DateFieldSize(FormTheme.Android));
    }
}
