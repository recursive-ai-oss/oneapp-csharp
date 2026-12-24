# Documents: "Open with" and files given to the app

An app that opens files declares their types once, in its project. The system then offers the app in *Open with*, starts it on a double click, and hands it the file; the app reads each file in one event.

## Declare the types

```xml
<ItemGroup>
  <OneAppDocumentType Include=".note" MimeType="application/x-myapp-note" Description="My note" Role="Editor" />
  <OneAppDocumentType Include=".txt"  MimeType="text/plain" Role="Viewer" />
</ItemGroup>
```

| Metadata | Meaning |
|---|---|
| `Include` | The file extension: a dot and up to 16 letters or digits. Declared once, whatever the case. |
| `MimeType` | Required. `type/subtype`, lower case. |
| `Description` | What the person sees for such a file. Default `.ext file`. |
| `Role` | `Editor` (default) or `Viewer`. |
| `Defines` | `true` when the app introduces the media type, `false` when the system already knows it (`text/plain`). Default: true for `application/x-…` and `application/vnd.…`. |
| `Uti` | The Apple type identifier. Default `<OneAppId>.<extension>` for a type the app defines; a type the system defines (`Defines="false"`) needs it, such as `public.plain-text`, unless it is a common one (plain text, CSV, HTML, Markdown, JSON, XML, PDF, PNG, JPEG), which is known. |

A type the app defines is registered as its own: a shared-mime-info file on Linux, an exported type on Apple systems, and the app becomes its default handler. A type the app only opens (`Defines` false) is added to *Open with* and never takes over the default, so the app does not capture other programs' files.

`oneapp install` and `oneapp package` write the declaration for each target:

| Target | Written |
|---|---|
| Linux (`install`, deb, AppImage) | `MimeType=` in the desktop entry (`Exec=… %U`), `mime/packages/<OneAppId>.xml` for defined types (the deb ships it under `/usr/share/mime`; `install` rebuilds the user's MIME database), the user's default for defined types |
| Windows, MSIX | `uap3:FileTypeAssociation` per extension, passing the file's path as the program's argument |
| Windows, `install` without a package | a per-user program id and the extensions' *Open with* list; the default only for an extension nobody has claimed, for the user or for all users, and a `Content Type` only where there is none; what it set is removed again by `uninstall` |
| macOS, iOS | `CFBundleDocumentTypes` and, for defined types, `UTExportedTypeDeclarations`; iOS also `LSSupportsOpeningDocumentsInPlace` |
| Android | VIEW intent filters for `content` and `file` addresses of each type, SEND and SEND_MULTIPLE for sharing, and the platform's setting that keeps the read grant across restarts |

## Receive them

```csharp
var options = new AppOptions(page) { AppId = "org.example.Notes", SingleInstance = true, OpenDocuments = true };
using var host = AppHost.CreateOrActivate(options, args);
host.DocumentOpened += document =>
{
    using (document)                          // you own it: dispose it when read
    {
        using var stream = document.OpenRead();
        ...                                   // document.Name, document.Path (null on phones), document.MimeType
    }
    host.AddRecentDocument(document.Path!);   // the system's recent list
};
```

- `DocumentOpened` is raised on the UI thread. A file given at launch is delivered once the host first runs, so a handler attached right after `Create` sees it.
- `OpenDocuments` makes launch arguments that are existing files (paths or `file:` addresses) documents, including those a second launch of a single-instance app hands to the running one. It is off by default so an ordinary argument is not mistaken for a file. macOS, iOS and Android deliver documents to a running app whatever the setting.
- Pass absolute paths between launches; desktop entries and the shell do.
- The name and contents come from outside the app: check them like any input.
- A document with no handler attached is disposed.

## An app run in place

A program started from `dotnet run` is not installed, so the system does not know its types. Set `AppOptions.DocumentTypes` (the same types in code) and call `host.RegisterDocumentTypes()` (Linux, Windows; other systems throw `ShellUnavailableException`, they read the app's manifest) and `UnregisterDocumentTypes()` to take it back. `AppHost.CanRegisterDocumentTypes` says whether this system can.

## Recent documents

`AddRecentDocument(path, mimeType)` and `ClearRecentDocuments()` keep the system's recent-documents list (Linux `recently-used.xbel`, the Windows shell's recent items, macOS's recent documents). Phones have none and the calls do nothing; so do headless apps, which never write to the machine.

On Windows the shell decides what its list keeps: a file in the user's temporary folder (`%TEMP%`) is not listed, a file in the profile (documents, desktop, a project folder) is, as a shortcut in `%APPDATA%\Microsoft\Windows\Recent` and an entry in the app's jump list. `ClearRecentDocuments()` removes only this program's entries: its jump-list entries and the Recent-folder shortcuts it added, never another program's. On Linux it removes only the entries this program registered in `recently-used.xbel`, and on macOS the app's own recent-documents list.

## Tests

The harness verb `document_open` (`path`) delivers a file as the system would; see [harness.md](harness.md). `samples/Notes` opens `.note` files and shows each.
