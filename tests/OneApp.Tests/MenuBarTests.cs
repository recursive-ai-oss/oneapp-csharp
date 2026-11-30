using OnePlatform;
using OnePlatform.Shell;
using Xunit;

namespace OneApp.Tests;

// What AppShell does with the menu bar on a desktop that has none. The macOS services themselves are tested in OnePlatform; on a Mac the
// shell demo is driven through the harness instead.
public sealed class MenuBarTests
{
    private static AppHost Headless() =>
        AppHost.Create(new AppOptions("<p>x</p>") { Backend = PlatformBackendKind.Headless, UseGpu = false });

    [Fact]
    public void ADesktopWithoutAMenuBarSaysSoByName()
    {
        Assert.SkipWhen(AppShell.HasMenuBar, "this desktop has a menu bar");
        using var host = Headless();
        var ex = Assert.Throws<ShellUnavailableException>(() => host.Shell.SetMenuBar([new MenuBarMenu("File", new Menu([]))]));
        Assert.Equal("Menu bar", ex.Service);
        Assert.Null(host.Shell.TrayHandle);
    }

    [Fact]
    public void ANullMenuListIsRefused()
    {
        using var host = Headless();
        Assert.Throws<ArgumentNullException>(() => host.Shell.SetMenuBar(null!));
    }
}
