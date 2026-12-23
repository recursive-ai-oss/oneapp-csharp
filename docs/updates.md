# In-app updates

An app can update itself: it reads a small signed manifest, downloads the newer version, checks it, replaces itself and restarts. The developer publishes two kinds of file (the packages and one `update.json`) on any web server; nothing else is needed.

## Publish

1. **Make a signing key once:** `oneapp update-key`. It writes `update-key.pk8` next to `signing.json` (`~/.config/oneapp/`, `~/Library/Application Support/oneapp/`, `%APPDATA%\oneapp\`), points `signing.json` at it, and prints the public key. Keep the private key as secret as a certificate; for CI put its text in `ONEAPP_UPDATE_KEY_DATA` or its file in `ONEAPP_UPDATE_KEY`. The key is ECDSA with P-256 and SHA-256, which every desktop system's .NET has. `--force` makes a new one, after which apps built with the old public key refuse updates.
2. **Put the public key and the address in the project:**
   ```xml
   <OneAppVersion>1.0.0</OneAppVersion>
   <OneAppUpdateUrl>https://example.org/myapp/update.json</OneAppUpdateUrl>
   <OneAppUpdateKey>MFkwEwYH...</OneAppUpdateKey>   <!-- the public key from oneapp update-key -->
   <OneAppUpdateMinVersion></OneAppUpdateMinVersion>  <!-- optional: the oldest version that may update in place -->
   ```
   The build writes the version, the app id, the address and the key into the app, so `host.Updater` and `new AppUpdater()` need no arguments.
3. **Package with the manifest:** add `--update-manifest` to `oneapp package`. The manifest `update.json` is written next to the package and signed; running the command again for another architecture or system, with the same version, adds that file to it, and a new version starts a fresh manifest.

   | Installation | Command | Manifest target |
   |---|---|---|
   | Linux AppImage | `oneapp package P --format appimage --update-manifest` | `appimage` |
   | Windows per-user install | `oneapp package P --format zip --rid win-x64 --update-manifest` | `windows-folder` |
   | Windows MSIX | `oneapp package P --format msix --update-manifest` (an MSIX must be signed with a certificate the machine trusts) | `msix` |
   | macOS | `oneapp package P --format zip --update-manifest` (on a Mac; the bundle is signed the way `oneapp install` signs it) | `macos-app` |

   Other flags: `--update-base URL` (where the packages are served; the default is the manifest's own folder), `--notes "text"` or `--notes @file`, `--min-version V`, `--update-key FILE`.
4. **Upload** the package and `update.json`. To release a version, upload the package first and `update.json` last.

The manifest is a JSON envelope `{"schema":1,"payload":"<base64>","signature":"<base64>"}`. The payload is the release as JSON (`app`, `version`, `minimumVersion`, `published`, `notes`, `files[{target, arch, url, size, sha256}]`, relative URLs resolve against the manifest's address) and the signature covers exactly those bytes. The format is `OneApp.Update.UpdateManifest`.

## In the app

```csharp
var updater = host.Updater;                  // null when the build has no OneAppUpdateUrl
updater.ScheduleChecks(TimeSpan.FromHours(6)); // or: await updater.CheckAsync()
updater.StateChanged += () => host.Post(Refresh);
...
var offer = await updater.CheckAsync();      // UpdateInfo (version, notes, size) or null when this is the newest
await updater.DownloadAsync(progress);       // resumable, size and SHA-256 checked
await updater.ApplyAsync();                  // installs, arranges the restart, quits the app
```

`State` is `Idle`, `Checking`, `UpToDate`, `Available`, `Downloading`, `Ready`, `Applying` or `Failed`; `LastError` is an `UpdateException` whose `Error` says why. Calls are made from any thread, one at a time, and `StateChanged` comes on whichever thread made progress, so post to the UI thread to change the page. The kit's `UpdateBanner` is a ready-made "Update available / Downloading / Restart to update" strip: set its `State`, `Version`, `Progress` and `Message` from the updater and call the next step from `OnAction` (see `samples/Updatable`).

**What is refused, with the typed error:** a manifest that is not signed by the app's key, was changed, or has no key to check it with (`BadSignature`, `NoPublicKey`); one for another app (`WrongApp`); one whose version is not newer than the running one (`Downgrade`; the same version is just "up to date"); a running version below the manifest's minimum (`BelowMinimum`: install by hand); no file for this system and processor (`NoFileForThisSystem`); a download whose size or SHA-256 differs (`DownloadMismatch`, the file is deleted). An interrupted download keeps its temp file and continues with a range request. Downloads use `AppNetwork`, so https needs no extra setup.

## How each installation is replaced

| Installation | Apply | Before it, and if it fails |
|---|---|---|
| Linux AppImage | the new file is written beside the old one and renamed over it (the menu entry keeps pointing at it); the app quits and a shell waits for it to end and starts the AppImage | a copy or rename that fails deletes the temp file; the old file is whole until the rename |
| Windows per-user install | the archive is unpacked next to the install folder; a copy of the current folder runs in helper mode (the app's own program with `--oneapp-apply-update`, no other binary), waits for the app to end, renames the folders, carries over `uninstall.ps1` and the icon, updates the version Apps & features lists, starts the new program | any failure puts the old folder back and starts it |
| Windows MSIX | `Add-AppxPackage -ForceApplicationShutdown`, then the new version is started from its package family | Windows refuses an unsigned package or an untrusted certificate; the old version stays installed |
| macOS | the archive is unpacked beside the bundle; when the running bundle is signed with a Developer ID, the new one must verify and carry the same Team ID; then the bundle is renamed over, the app quits and `open -n` starts it | a different team or a bad signature is `InstallRefused` and nothing changes |
| deb, a plain folder | `ManagedElsewhere`: updates come from apt (`sudo apt install ./newer.deb`) or whatever installed it; `CheckAsync` still offers a newer signed release, whichever files it lists, so the app can say so; `DownloadAsync` then answers `ManagedElsewhere` unless a file targets `managed` | |
| iOS, Android | `ManagedElsewhere` for applying: the store or your own channel. `CheckAsync` still works on both (Android checks the signature through the system's java.security), so the app can show that a newer version exists | |
| Browser | the page is the host's: replace the folder (see [browser.md](browser.md)) and reload | |

`updater.Kind` and `updater.ManagedBy` say which row applies.

### MSIX: what the update needs

- **Sign every version with the same certificate**, and keep the package publisher equal to its subject (`--publisher` may be left out when `--cert` is given). Windows upgrades a package only when the new one has the same name and publisher and a higher version (`OneAppVersion`, four parts), so each release is `oneapp package P --format msix --cert app.pfx --update-manifest`, with the password in `ONEAPP_WINDOWS_CERT_PASSWORD`. Add `--timestamp-url` for a release, or the signature stops being valid when the certificate expires.
- **The machine must trust the certificate.** A certificate from a certificate authority is trusted already. A self-signed test certificate has to be in the computer's `LocalMachine\TrustedPeople` store (an administrator imports its `.cer` once: `Import-Certificate -FilePath app.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople`); the current user's store is not enough for a package. When the store lacks it Windows refuses the package and the old version stays installed.
- **Data survives.** Windows keeps the package's data folder across an upgrade (files the app wrote under `%LOCALAPPDATA%` are in `%LOCALAPPDATA%\Packages\<family>\LocalCache\Local`) and removes it with the package.
- **After applying**, the old process ends and the new version starts from its package family, so a user sees the app close and reopen on the new version. `tools/update-proof-windows.ps1 -Step msix -Pfx app.pfx` runs the whole path (install with `oneapp install`, check, download, restart, data check, `oneapp uninstall`) on a machine that trusts the certificate.

## Harness

The `update` verb reports `{available, state, currentVersion, kind, managedBy, manifestUrl, hasPublicKey, progress, offer, error}`; `action` of `check`, `download` or `apply` starts that step in the background (poll the verb). See [harness.md](harness.md).
