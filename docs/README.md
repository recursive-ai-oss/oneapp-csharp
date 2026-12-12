# OneApp documentation

Start with [prerequisites](prerequisites.md) (what to install; `oneapp doctor` checks it), [getting-started.md](getting-started.md) and the [template](templates.md) (`dotnet new oneapp`). [comparison.md](comparison.md) sets OneApp beside the alternatives.

**Build an app**

- [app-structure.md](app-structure.md): logic classes, components and tests without a window
- [components.md](components.md), [kit.md](kit.md), [events.md](events.md), [canvas.md](canvas.md), [images.md](images.md), [fonts.md](fonts.md), [media.md](media.md)
- [window.md](window.md), [shell.md](shell.md), [integration.md](integration.md), [documents.md](documents.md), [links.md](links.md), [appearance.md](appearance.md), [share.md](share.md): text, links and files to the system share UI
- [autofill.md](autofill.md), [speech.md](speech.md), [power.md](power.md), [printing.md](printing.md), [pdf.md](pdf.md), [pdf-embed.md](pdf-embed.md), [embedding.md](embedding.md)
- [navigation.md](navigation.md): screens, the back stack, the system's back, browser history
- [networking.md](networking.md): `HttpClient`, WebSockets, server-sent events and where to keep data, native and in the browser
- [settings.md](settings.md): typed per-user settings that survive a restart
- [data.md](data.md): an OneLite database in the app's data folder and in the browser
- [undo.md](undo.md): an undo and redo history with merging, groups and a clean mark; Ctrl+Z and the Edit menu
- [localization.md](localization.md): typed strings, dates and numbers, right to left
- [accessibility.md](accessibility.md)

**Run it, test it**

- [harness.md](harness.md): the listener, its verbs and the `oneapp` commands
- [hot-reload.md](hot-reload.md)
- [crash-reports.md](crash-reports.md)

**Other targets**

- [platforms.md](platforms.md): what runs where
- [browser.md](browser.md): the same components as custom elements; `dotnet new oneapp --browser`
- [mobile.md](mobile.md): Android and iOS
- [push.md](push.md): push notifications, receiving in the app and sending from a server

**Ship it**

- [packaging.md](packaging.md): `.deb`, AppImage, MSIX, `.app`, `.dmg`, web, APK, AAB, IPA
- [updates.md](updates.md): in-app updates

**Contributing:** [building.md](building.md).
