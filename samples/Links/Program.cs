using LinksApp;
using OneApp;

// Links, fragment links, access keys and an app-wide shortcut.
//
//   Links    open the window; web, mail and tel links go to the desktop's handlers, #fragment links scroll, Ctrl+K opens the palette, Alt+S and Alt+F are access keys
var page = new LinksPage();
using var host = AppHost.Create(new AppOptions(page) { Title = "Links", AppId = "dev.oneapp.links", Width = 560, Height = 420 });

// A relative address is the app's own: show it instead of letting it go anywhere.
host.LinkActivated += link =>
{
    if (link.Kind == LinkKind.Other)
    {
        page.Route(link);
        link.Handled = true;
    }
};

// Ctrl+K works whatever has focus, unless the page used the key itself.
host.MainWindow.KeyUnhandled += key =>
{
    if (key.IsDown && key.Key == "k" && (key.Modifiers & OnePlatform.KeyModifiers.Control) != 0)
    {
        page.TogglePalette();
        key.Handled = true;
    }
};

host.Run();
