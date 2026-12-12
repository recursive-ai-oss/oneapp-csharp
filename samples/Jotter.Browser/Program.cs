using System.Runtime.Versioning;
using Jotter;
using OneApp.Browser;
using RecursiveAI.OneLite;
using RecursiveAI.OneLite.Storage.Pager;
using RecursiveAI.OneLite.Storage.Vfs.Browser;

[assembly: SupportedOSPlatform("browser")]

// <jotter-app> is the whole sample: a title and a list of lines with undo and redo, saved to an OneLite database in the page's private file system,
// so what is saved is still there after a reload (and until the person clears the site's data).
BrowserApp.Define("jotter-app", _ => new JotterPage(OpenStoreAsync));

static async Task<JotStore> OpenStoreAsync()
{
    // The page's thread cannot wait for the browser's storage, so the async file system is used: every call awaits. Write-ahead logging needs
    // shared memory the browser does not give a page, so the rollback journal is the mode here.
    var vfs = await OpfsAsyncVfs.CreateAsync();
    var db = await Database.OpenAsync("jotter.db", new DatabaseOptions { Vfs = vfs, JournalMode = JournalMode.Delete, Synchronous = SynchronousMode.Full });
    return await JotStore.OpenAsync(db);
}
