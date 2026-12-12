using System.Reflection;
using OneApp;

namespace RawControls;

/// <summary>
/// One of every unstyled form control (text, number, date, time, file, select, check box, radio, slider, progress, button, text area), so the
/// look a platform gives them can be set beside the system browser's. The page follows the system's light or dark setting.
/// <code>
///   RawControls                 open the window
///   RawControls --theme desktop use the desktop look whatever the platform (also: android, ios)
/// </code>
/// </summary>
public static class Program
{
    /// <summary>The entry point; on Android the activity calls it on the app's own thread.</summary>
    public static int Main(string[] args)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Page.html")!;
        using var reader = new StreamReader(stream);
        var theme = args.SkipWhile(a => a != "--theme").Skip(1).FirstOrDefault() switch
        {
            "desktop" => OneRender.Forms.FormTheme.Desktop,
            "android" => OneRender.Forms.FormTheme.Android,
            "ios" => OneRender.Forms.FormTheme.Ios,
            _ => (OneRender.Forms.FormTheme?)null,
        };

        using var host = AppHost.Create(new AppOptions(reader.ReadToEnd()) { Title = "Raw controls", Width = 412, Height = 900, FormTheme = theme });
        host.Run();
        return 0;
    }
}
