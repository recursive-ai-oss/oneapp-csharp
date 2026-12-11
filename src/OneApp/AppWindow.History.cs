using OnePlatform;
using EventKind = OnePlatform.PlatformEventKind;

namespace OneApp;

public sealed partial class AppWindow
{
    // History keys, as a browser has them: Alt+Left and Alt+Right on Windows and Linux, Command+[ and Command+] on macOS. They act on the app's router, and
    // only when the page has not already used the key.
    private bool TryHistoryKey(in PlatformEvent e)
    {
        if (_host.Router is not { } router || e.Kind != EventKind.KeyDown)
        {
            return false;
        }

        var mods = e.Modifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta);
        var mac = OperatingSystem.IsMacOS();
        if (mods != (mac ? KeyModifiers.Meta : KeyModifiers.Alt))
        {
            return false;
        }

        var back = mac ? Key.BracketLeft : Key.ArrowLeft;
        var forward = mac ? Key.BracketRight : Key.ArrowRight;
        if (e.Key == back)
        {
            router.Back();
            return true;
        }

        if (e.Key == forward)
        {
            router.Forward();
            return true;
        }

        return false;
    }
}
