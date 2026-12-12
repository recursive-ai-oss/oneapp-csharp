using OnePlatform;
using Xunit;

namespace OneApp.Tests;

/// <summary>A finger's tap on a date or time input opens its picker, since the small segments of the desktop control cannot be aimed at; other inputs are left alone.</summary>
public sealed class PhonePickerTests
{
    private const string Page = "<body style='margin:0;background:#fff;font:16px/20px sans-serif'>"
        + "<input id='dob' type='date' style='position:absolute;left:10px;top:10px;width:200px;height:30px'>"
        + "<input id='alarm' type='time' style='position:absolute;left:10px;top:60px;width:200px;height:30px'>"
        + "<input id='name' type='text' style='position:absolute;left:10px;top:110px;width:200px;height:30px'>"
        + "<input id='ro' type='date' readonly style='position:absolute;left:10px;top:160px;width:200px;height:30px'>"
        + "</body>";

    private static AppHost Open(bool phone)
    {
        var host = AppHost.Create(new AppOptions(Page) { Backend = PlatformBackendKind.Headless, UseGpu = false, Width = 300, Height = 220 });
        host.Step(0);
        host.MainWindow.Screen.TouchOpensPickers = phone;
        return host;
    }

    private static void Tap(AppHost host, string id)
    {
        var b = host.BoundsOf(id)!.Value;
        var x = b.X + 20;
        var y = b.Y + (b.H / 2);
        host.Platform.Injector.TouchDown(host.Window.Id, 1, x, y);
        host.Step(0);
        host.Platform.Injector.TouchUp(host.Window.Id, 1, x, y);
        host.Step(0);
        host.Step(0);
    }

    private static bool IsOpen(AppHost host, string id) => host.Page!.IsPickerOpen(host.Page.FindElement(id));

    [Fact]
    public void ATapOnADateOrTimeInputOpensItsPickerOnAPhone()
    {
        using var host = Open(phone: true);
        Tap(host, "dob");
        Assert.True(IsOpen(host, "dob"));
    }

    [Fact]
    public void ATapOnATimeInputOpensItsPickerToo()
    {
        using var host = Open(phone: true);
        Tap(host, "alarm");
        Assert.True(IsOpen(host, "alarm"));
    }

    [Fact]
    public void ATapOnAnOpenPickersInputKeepsItOpen()
    {
        using var host = Open(phone: true);
        Tap(host, "dob");
        Tap(host, "dob");
        Assert.True(IsOpen(host, "dob"));
    }

    [Fact]
    public void ATapOnATextInputOrAReadOnlyDateOpensNothing()
    {
        using var host = Open(phone: true);
        Tap(host, "name");
        Assert.False(IsOpen(host, "name"));
        Tap(host, "ro");
        Assert.False(IsOpen(host, "ro"));
    }

    [Fact]
    public void ADesktopKeepsTheSegmentsAFingerTapsInsteadOfOpeningThePicker()
    {
        using var host = Open(phone: false);
        Tap(host, "dob");
        Assert.False(IsOpen(host, "dob"));
    }
}
