# Sharing text, links and files

`AppShell.ShareAsync` hands text, a web address and files to the system's own share UI and says how it ended. In the browser build `BrowserHost.ShareAsync` is the same call over the Web Share API, with the same types in `OneApp.Device` (`RecursiveAI.OneApp.Core`), so a component written once shares on every platform.

```csharp
var reply = await host.Shell.ShareAsync(new ShareContent
{
    Title = "Meeting notes",
    Text = "Notes from today",
    Url = "https://example.com/notes/42",
    Files =
    [
        DeviceFile.FromBytes("notes.txt", "text/plain", notesBytes),
        pickedFile,                       // an AppFile from PickFilesAsync works too
    ],
});
switch (reply.Outcome)
{
    case ShareOutcome.Completed: break;     // the user chose a target
    case ShareOutcome.Cancelled: break;     // the share UI was closed without a choice
    case ShareOutcome.NotAvailable: Console.WriteLine(reply.Reason); break;
}
```

In the browser, replace `host.Shell` with `BrowserHost`: `await BrowserHost.ShareAsync(content)`.

- **Content.** At least one of `Text`, `Url` (absolute `http` or `https`) or `Files` (at most 20, each at most 64 MiB, read into memory when the share starts; a file's `MimeType` is passed on, `application/octet-stream` when it has none). A bad request throws `ArgumentException`; a system that cannot share answers `NotAvailable` with a reason and never throws.
- **Call it from a user action** (a click or key press): browsers refuse to share otherwise, and phones show the sheet over the app that asked.
- **The window.** Desktop systems anchor the share UI to a window: pass `owner` or leave it null for the main window. Phones have one window.
- **The old call.** `host.Platform.Share(new ShareRequest(text, title))` still shows the phone sheet for text; `ShareAsync` is the one to use.

| Where | The share UI | `Completed` means | Notes |
|---|---|---|---|
| Android | the chooser, `ACTION_SEND` or `ACTION_SEND_MULTIPLE` | the user chose a target (the chooser reports it) | Files go out as content addresses served by the app's share provider, with a read grant for the receiver. `oneapp package` declares it in the manifest; an app with its own manifest declares `dev.oneplatform.OnePlatformShareProvider` with the authority `<applicationId>.oneplatform.share`, `exported="false"` and `grantUriPermissions="true"`. |
| iOS and iPadOS | `UIActivityViewController` | an activity finished | A popover in the middle of the view on an iPad. The title is not passed on. |
| macOS | `NSSharingServicePicker` | a service was chosen | Opens under the middle of the window. |
| Windows | the share pane of `DataTransferManager` | a target was chosen | Windows 10 or later. |
| Linux | none | | There is no freedesktop share standard (no portal for it), so the reply is `NotAvailable`. Offer "Copy link" (`Clipboard`) or "Save as…" instead. |
| Browser | `navigator.share` | the browser's share finished | Needs a secure page (https or localhost), a click or key press, and a browser that accepts the content (`navigator.canShare`; files are level 2). Chrome and Edge on Windows, Chrome on Android and Safari on iOS and macOS share; most desktop Linux browsers do not, and the reply says so. Closing the sheet is `Cancelled`. |
| Headless, simulated shell | none | | `NotAvailable`. |

`samples/Share` (native, including Android and iOS) and `samples/Share.Browser` show a "Share text and link" and a "Share two files" button.
