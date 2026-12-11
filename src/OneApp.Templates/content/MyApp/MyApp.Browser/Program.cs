using System.Runtime.Versioning;
using MyApp;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// MainPage, the page the desktop window shows, as the custom element <app-main-page>. A tag name has a hyphen and is yours to choose.
BrowserApp.Define("app-main-page", _ => new MainPage { Greeter = new Greeter() });
