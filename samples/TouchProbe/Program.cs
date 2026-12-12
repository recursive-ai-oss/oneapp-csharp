using System.Reflection;
using OneApp;

namespace TouchProbe;

/// <summary>
/// A page for trying touch on a phone: a long page, an inner scroller, a text field with a visible focus style and a check box. The page counts
/// the pointer, scroll and focus events it receives in <c>#log</c>, so a swipe or a tap, from a person's finger or <c>adb shell input</c>, can be read back.
/// </summary>
public static class Program
{
    /// <summary>The entry point; on Android and iOS the host calls it on the app's own thread.</summary>
    public static int Main(string[] args)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        using var host = AppHost.Create(new AppOptions(reader.ReadToEnd()) { Title = "Touch probe", Width = 412, Height = 900 });
        host.Run();
        return 0;
    }
}
