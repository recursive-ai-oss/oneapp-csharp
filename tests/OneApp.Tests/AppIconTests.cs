using OneApp;
using OnePlatform;

namespace OneApp.Tests;

public sealed class AppIconTests
{
    private static byte[] RepoIcon([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        File.ReadAllBytes(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "assets", "icon.png")));

    [Fact]
    public void APngIsDecodedToOneSquarePictureAtMost256()
    {
        var images = AppIcon.Decode(RepoIcon())!;
        Assert.Single(images);
        Assert.Equal(images[0].Width, images[0].Height);
        Assert.InRange(images[0].Width, 1, 256);
        Assert.Equal(images[0].Width * images[0].Height * 4, images[0].Rgba.Length);
    }

    [Fact]
    public void AnSvgIsRendered()
    {
        var svg = "<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><rect width='64' height='64' fill='red'/></svg>"u8;
        var images = AppIcon.Decode(svg)!;
        Assert.Equal(256, images[0].Width);
        Assert.Equal(255, images[0].Rgba[0]);
    }

    [Fact]
    public void GarbageIsNotAnIcon() => Assert.Null(AppIcon.Decode("not a picture"u8));

    [Fact]
    public void AnIconInTheOptionsReachesTheHostAndABadOneIsRefused()
    {
        using var host = AppHost.Create(new AppOptions("<html><body>x</body></html>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Icon = RepoIcon() });
        Assert.NotNull(host.Icon);
        Assert.Throws<ArgumentException>(() => AppHost.Create(new AppOptions("<html></html>") { Backend = PlatformBackendKind.Headless, UseGpu = false, Icon = [1, 2, 3] }));
    }

    [Fact]
    public void ANameThatIsNotInTheThemeIsNotInstalled() => Assert.False(AppIcon.IsInstalled("org.example.NoSuchIconAnywhere"));

    [Theory]
    [InlineData("org.example.Notes", true)]
    [InlineData("dev.example.my-app_2", true)]
    [InlineData("oneapp", false)]
    [InlineData("", false)]
    [InlineData("org..x", false)]
    [InlineData("org.1x", false)]
    [InlineData("org.ex ample", false)]
    public void OnlyAReverseDnsIdIsDeclaredToThePortal(string id, bool valid) => Assert.Equal(valid, AppHost.IsPortalAppId(id));
}
