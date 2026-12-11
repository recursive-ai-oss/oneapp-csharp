using System.Runtime.Versioning;
using OneApp.Browser;
using OneApp.Settings;
using Relay;

[assembly: SupportedOSPlatform("browser")]

var historyAttached = false;

// <relay-app> is the whole application: sidebar or tab bar, every screen, the dialogs. It fills its container (the page gives it a height).
//   screen="deployments"   the first screen; accent="green"; dark
//   history="/"           give each screen its own address and follow the browser's back and forward buttons; the value is where the app lives on the site
//                         (the page must be served for every path below it)
// The person's theme, accent and language are kept in the browser's local storage.
BrowserApp.Define("relay-app", _ => new RelayApp(new SettingsStore<RelaySettings>(new LocalStorageSettingsStorage("dev.oneapp.relay"), RelayJson.Default.RelaySettings)), o => o
    .StringParam("history", (c, v) =>
    {
        if (v.Length > 0 && !historyAttached)
        {
            historyAttached = true;
            BrowserRouter.Attach(c.Router, v);
        }
    })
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
