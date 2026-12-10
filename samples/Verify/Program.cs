using OneApp;
using VerifyApp;

// A page for checking, with real input, what a person meets: typing through an input method into an input and a contenteditable, a live region,
// a dialog, a popover, a pointer pad that reports where it was hit, and the window's zoom and size, which pinching or Ctrl and the wheel change.
//
//   Verify    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var page = new VerifyPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Verify",
            AppId = "dev.oneapp.verify",
            Width = 560,
            Height = 780,
        });
        page.Attach(host);
        host.Run();
    }
}
