# Settings

`SettingsStore<T>` keeps typed, per-user settings in a file the system expects them in, tells the app when they change, and never leaves a torn
file behind. It is in `RecursiveAI.OneApp.Core`, so it works the same natively, on a phone and in the browser.

```csharp
public sealed record Preferences
{
    public bool? Dark { get; set; }
    public string Accent { get; set; } = "blue";
    public string? Language { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Preferences))]
public sealed partial class PreferencesJson : JsonSerializerContext { }

var settings = host.OpenSettings(PreferencesJson.Default.Preferences);      // or new SettingsStore<Preferences>(storage, info)
settings.Changed += p => Apply(p.Accent);   // not raised when the new value equals the old one
settings.Update(p => p with { Accent = "violet" });                         // saves, then raises Changed
```

`OpenSettings` is on `AppHost`; before a host exists (or in a test) build the store yourself with a storage:
`new SettingsStore<Preferences>(new FileSettingsStorage(SettingsLocation.DefaultDirectory("com.example.notes")), PreferencesJson.Default.Preferences)`.

- **Serialisation is the System.Text.Json source generator**, from your own `JsonSerializerContext`, so there is no reflection and the app stays
  NativeAOT- and trim-clean. `T` needs a parameterless constructor.
- **Use `set`, not `init`**, on a property that has a default. With the generated code a property that can only be initialised and is missing from an
  older file comes back as its type's default, not your initialiser's. A file written by an older version then loads with the new properties at
  their defaults.
- `Value` is the current settings, `Update(change)` and `Set(value)` replace them, save and raise `Changed` on the calling thread, only when the value is different. Call them from the UI thread. A component subscribes to
  `Changed` and unsubscribes when it is disposed.
- A missing, unreadable or malformed file gives the defaults and sets `LoadError`; a file that is not valid JSON is first copied to `<name>.bad` beside it, so nothing is lost. A failed
  save (a full disk) keeps the new value in memory (the next good save writes it), sets `SaveError` and raises `SaveFailed`. Neither throws into your handler.
- `Reload()` reads the file again.

## Where the file is

| System | Folder (`SettingsLocation.DefaultDirectory(appId)`) |
|---|---|
| Linux | `$XDG_CONFIG_HOME/<appId>` or `~/.config/<appId>` |
| Windows | `%AppData%\<appId>` |
| macOS | `~/Library/Application Support/<appId>` |
| Android, iOS | the app's own storage |
| Browser | `localStorage` (`LocalStorageSettingsStorage(appId)` in `RecursiveAI.OneApp.Browser`) |

`AppOptions.StateDirectory`, when set, takes the place of the folder, which is how tests keep their files apart. The app id becomes the folder name with
anything that is not a plain name part replaced. Each document is one `<name>.json` file.

## Safe writes

A write goes to a new file in the same folder, is flushed to the disk, and replaces the old file in one step, so a crash or a full disk leaves the
old file whole. On Unix the folder is private to the user (0700) and the file is 0600. A file over 4 MB is refused: it is not a settings document. Do
not keep secrets here; see [shell.md](shell.md) for the system's secret store.

## Browser

Pass `new LocalStorageSettingsStorage(appId)` to the store. Browsers keep it per origin, and the page reads it synchronously, so the first render already
has the saved theme. Private windows may not keep it past the session.
