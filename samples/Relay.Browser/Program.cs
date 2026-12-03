using System.Runtime.Versioning;
using OneApp.Browser;
using Relay;

[assembly: SupportedOSPlatform("browser")]

// <relay-app> is the whole application: sidebar or tab bar, every screen, the dialogs. It fills its container (the page gives it a height).
//   screen="deployments"   the first screen; accent="green"; dark
BrowserApp.Define("relay-app", _ => new RelayApp(), o => o
    .StringParam("screen", (c, v) => c.Screen = v.Length == 0 ? "overview" : v)
    .StringParam("accent", (c, v) => c.Accent = v.Length == 0 ? "blue" : v)
    .BoolParam("dark", (c, v) => c.Dark = v));

// Each screen is also an element of its own, for a page that wants one panel (it brings its own theme).
foreach (string screen in new[] { "overview", "deployments", "services", "settings" })
{
    string which = screen;
    BrowserApp.Define("relay-" + which, _ => new ScreenElement { Which = which }, o => o
        .BoolParam("dark", (c, v) => c.Dark = v));
}
