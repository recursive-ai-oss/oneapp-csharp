# Data: a database for the app

For preferences and small documents use the settings store ([settings.md](settings.md)). For records (notes, contacts, a message log, anything you query) use a database. The family's is **OneLite** (`RecursiveAI.OneLite` on nuget.org): a SQLite-compatible engine in safe C#. It reads and writes standard SQLite files (so `sqlite3` or any SQLite tool opens them), has no native library, and runs NativeAOT-trimmed, in a native OneApp app and in `browser-wasm` with the same code.

```sh
dotnet add package RecursiveAI.OneLite
```

```csharp
await using var db = await Database.OpenAsync(path);
await db.ExecuteScriptAsync("create table if not exists item(id integer primary key, text text not null)");
await db.WriteAsync(async tx => await tx.ExecuteAsync($"insert into item(text) values ({text})"));   // {text} is bound, never pasted into the SQL
var rows = await db.QueryAsync<SavedLine>($"select id as Id, text as Text from item order by id");

[OneLiteRow] public sealed record SavedLine(long Id, string Text);                                     // mapped by a generator, no reflection
```

OneLite's own docs (README, `happy-path.md`, `browser.md`) are the reference for the API. What follows is how it sits in an app.

## Native

Open the database in the app's per-user **data** folder. `SettingsLocation.DataDirectory(appId)` (in `RecursiveAI.OneApp.Core`) gives it: `$XDG_DATA_HOME/<appId>` or `~/.local/share/<appId>` on Linux, `%LocalAppData%\<appId>` on Windows, Application Support on macOS, the app's own storage on Android and iOS. (Settings go to the config folder; a database is data the app made, and backup tools treat the two differently.) The folder may not exist yet:

```csharp
var path = Path.Combine(SettingsLocation.DataDirectory("com.example.notes"), "notes.db");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
var db = await Database.OpenAsync(path);          // write-ahead log, foreign keys on, a 5 s busy timeout
```

Open it from `OnMounted` or before the host starts, and await it: continuations resume on the UI thread, so a handler may set `[State]` after an `await`. Keep one `Database` for the life of the app (it serialises its calls; open more connections with `Connect` for parallel readers) and dispose it on exit. `samples/Jotter` does this; its data survives a restart.

## In the browser

The same component code runs in `browser-wasm`; only the open call differs. The page's thread cannot block on the browser's storage, so use OneLite's async file system over the origin private file system (OPFS):

```csharp
var vfs = await OpfsAsyncVfs.CreateAsync();       // RecursiveAI.OneLite.Storage.Vfs.Browser
var db = await Database.OpenAsync("notes.db", new DatabaseOptions { Vfs = vfs, JournalMode = JournalMode.Delete });
```

- `JournalMode.Delete` (the rollback journal), not write-ahead logging: WAL needs shared memory a page does not have, so it would be a one-connection mode there.
- The package carries `onelite-opfs.js` as a static web asset (`_content/RecursiveAI.OneLite/onelite-opfs.js`); a published `browser-wasm` app serves it and `CreateAsync` loads it. Pass a URL if you serve it elsewhere.
- Use the async API (`OpenAsync`, `QueryAsync`, `WriteAsync`); the blocking calls throw on this file system.
- A dedicated worker can use the synchronous `OpfsSyncVfs` instead; see OneLite's `browser.md`.

**What persists.** The file lives in the origin's private file system. It is kept across reloads, tab and browser restarts, for that origin only (another site, another port, another browser or profile sees nothing), until the person clears the site's data or the browser reclaims space. Browsers treat this storage as best-effort unless the page asks for persistent storage (`navigator.storage.persist()`, which the browser may decline or ask the person about), and may evict it under pressure. Private windows keep it only for the session. The quota is the browser's, usually a share of the disk, far more than `localStorage`. A commit is durable to the degree the browser's storage is (OneLite's `browser.md` says what it relies on); a killed tab leaves the last committed state, never a half-written one. Two tabs of one origin contend for the database per lock level and one gets "busy" rather than corrupting it. Nothing syncs between devices; a server remains the place for data a person expects on every machine. `DatabaseTransfer` in OneLite exports and imports the whole file (a backup button, or an import of a file the person chooses).

## SQLite's own engine, and Microsoft.Data.Sqlite

OneLite is a different implementation of SQLite's format, not a wrapper, so a file moves between OneLite and the C library in either direction. Two more routes, both the app's own dependency choice (OneApp's packages reference only family packages):

- `RecursiveAI.OneLite.SQLitePCLRaw` runs `Microsoft.Data.Sqlite` and EF Core's SQLite provider on OneLite (`OneLiteBatteries.Init()`), so code written for those keeps its API and still has no native library, NativeAOT and the browser. OneLite's `adapter.md` lists what differs.
- An app that wants the C library itself can use `Microsoft.Data.Sqlite` with its native bundles: one native binary per platform to ship, no browser build, and trimming and NativeAOT depend on that package's own support.

OneLite is the recommended store because it is the one that behaves the same in a native app, a phone and the browser.

## Where else

[networking.md](networking.md) has the table of where each kind of data goes. [undo.md](undo.md) and `samples/Jotter` show a database behind an editable list with undo and a Save.
