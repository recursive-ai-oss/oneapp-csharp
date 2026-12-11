using System.Runtime.Versioning;
using Contacts;
using OneApp.Browser;

[assembly: SupportedOSPlatform("browser")]

// <contacts-app> is the whole sample: a hundred thousand people in a virtual list and a data table. It fills its container (the page gives it a height).
//   rows="20000"   how many people (100000 by default)
//   mode="table"   list, table, variable or plain
//   dark
BrowserApp.Define("contacts-app", _ => new ContactsApp(100_000), o => o
    .StringParam("mode", (c, v) => c.Mode = v.Length == 0 ? "list" : v)
    .BoolParam("dark", (c, v) => c.Dark = v));
