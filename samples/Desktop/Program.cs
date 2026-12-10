using DesktopApp;
using OneApp;

// Desktop behaviour a person checks by hand: a misspelled word in a text area (squiggle, suggestions menu), a colour input (the system's colour panel),
// fullscreen and hide buttons, and counters for keys, focus and Dock clicks, so a round trip through fullscreen or a hidden window can be seen.
//
//   Desktop    open the window
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var page = new DesktopPage();
        using var host = AppHost.Create(new AppOptions(page)
        {
            Title = "Desktop",
            AppId = "dev.oneapp.desktop",
            Width = 640,
            Height = 520,
            // DESKTOP_SPELL_LANG=en-US names the dictionary instead of asking the system for the person's languages.
            Spellcheck = Environment.GetEnvironmentVariable("DESKTOP_SPELL_LANG") is { Length: > 0 } lang ? SpellcheckSetting.ForLanguage(lang) : SpellcheckSetting.On,
        });
        page.Attach(host);
        host.Run();
    }
}
