# Packaging: files to hand out

`oneapp install` puts an app in the current user's launcher from source. To give an app to other people there is a file to download. One table covers every target; the sections below it hold the details.

| Target | Make it | Output | Install | Update | Uninstall | Signing |
|---|---|---|---|---|---|---|
| Linux, AppImage | `oneapp package <project> --format appimage [--rid linux-arm64]` | `<Name>-<version>-<arch>.AppImage` | `oneapp install App.AppImage` (copies it to `~/Applications`, adds the menu entry and icon), or run the file | in the app ([updates.md](updates.md)): it checks a signed manifest and replaces the file by rename. By hand: install the newer file the same way; a running copy keeps running | `oneapp uninstall <app id>` removes the file, the entry and the icon | none; a checksum is the user's check |
| Linux, deb | `oneapp package <project> --format deb [--rid linux-arm64]` | `<package>_<version>_<arch>.deb` | `sudo apt install ./file.deb` | the same command with the newer file (the version must be higher); the app reports that apt manages it ([updates.md](updates.md)) | `sudo apt remove <package>` | none (a signed apt repository is the publisher's) |
| Windows, MSIX | `oneapp package <project> --format msix [--rid win-arm64]` | `<id>_<version>_<arch>.msix` | double-click, `Add-AppxPackage`, or `oneapp install <project>` with a certificate configured | in the app ([updates.md](updates.md)) through the system's package installer, or install a higher version over it by hand; Windows upgrades in place | Settings > Apps, `Remove-AppxPackage`, or `oneapp uninstall <app id>` | certificate file, store or cloud signing, [below](#windows-sign-the-msix) |
| Windows, per-user files | `oneapp install <project>` with no certificate (or `--unpackaged`) | `%LOCALAPPDATA%\Programs\<app id>`, a Start-menu shortcut, an Apps & features entry | the same command | in the app ([updates.md](updates.md)): the folder is swapped after the app exits. By hand: the same command replaces the folder (close the app first) | Settings > Apps, or `oneapp uninstall <app id>` | none |
| macOS | `oneapp install <project> --dmg` | `<prefix>/<Name>.app` and `<Name>.dmg` | open the image and drag the app to Applications | in the app ([updates.md](updates.md)), after checking it is signed by the same team. By hand: drag the newer app over the old one or run the command again | drag to the Trash, or `oneapp uninstall <app id>` | Developer ID and notarization, [below](#macos-sign-and-notarize) |
| Web | `oneapp package <project> --format web` | the folder `<name>-<version>-web` | copy it to any static host, [below](#web-a-folder-for-any-static-host) | replace the folder; the page can offer a reload ([updates.md](updates.md)) | delete it | none |
| iOS | `oneapp package <project> --format ipa [--distribution]` (or `--format simulator-app`) | `<Name>.ipa` | `oneapp install <project> --ios --device ID`, or your distribution channel | the store or your channel ([updates.md](updates.md)); by hand, install the newer build over it | remove the app on the device | a provisioning profile and code-signing identity, [mobile.md](mobile.md#signing-1) |
| Android | `oneapp package <project> --format apk` or `--format aab` | `<Name>-<version>-android.apk`, `.aab` for a store | `oneapp install <project> --android`, or `adb install` | the store or your channel ([updates.md](updates.md)); by hand, install a higher version code over it | remove the app on the device | your PKCS#12 key store (`--keystore`), or `--debug-key`, [mobile.md](mobile.md#signing) |

The version of every target is `OneAppVersion` in the project, written once. Installing never touches what the app saved in the user's own folders, so an upgrade keeps the user's data, and an uninstall removes what the install added and leaves the data where the app put it (delete it by hand if wanted: `~/.local/share/<OneAppId>`, `%LOCALAPPDATA%\<OneAppId>`, `~/Library/Application Support/<OneAppId>`, wherever the app writes).

The Linux packages are not signed. macOS bundles and images are signed, and notarized when notary settings exist; Windows packages are signed when a certificate exists. Nothing is published for you; accounts, certificates and package repositories belong to whoever owns them. [Set up signing once](#set-up-signing-once) below.

`oneapp` starts `dotnet` for `publish`, `run` and for reading the project. It looks in `DOTNET_ROOT_<ARCH>` (such as `DOTNET_ROOT_X64`), `DOTNET_ROOT`, on `PATH`, beside the runtime the tool itself runs on and in the usual install folders (`~/.dotnet`, `/usr/share/dotnet`, `/usr/lib/dotnet`, `/usr/local/share/dotnet`, `C:\Program Files\dotnet`), and when it finds none says which places it looked. The launcher that `dotnet tool install` creates needs `DOTNET_ROOT` set when .NET is not in a standard place; that is .NET's rule, not the tool's.

Updates are in the app, not a separate download: `oneapp update-key` once, then `--update-manifest` on `oneapp package` writes the signed manifest ([updates.md](updates.md)). `--format zip` builds the archive a Windows per-user install or a macOS bundle updates from.

## macOS: app bundle and disk image

```
oneapp install <project|dir> [--prefix ~/Applications] [--configuration Release] [--rid osx-arm64] [--no-aot]
                             [--dmg] [--dmg-out FILE] [--identity NAME] [--entitlements FILE]
oneapp uninstall <app id|project|dir> [--prefix DIR]
```

`install` publishes the app (NativeAOT when the project sets `PublishAot`; `--no-aot` publishes a self-contained managed build) and builds `<prefix>/<OneAppName>.app`: `Contents/Info.plist` (bundle identifier `OneAppId`, `OneAppName`, `OneAppVersion` default `1.0`, high-resolution capable), `Contents/Resources/AppIcon.icns` (the `OneAppIcon` PNG scaled to every icon-set size with `sips` and `iconutil`; use a 1024-pixel square source) and the published program in `Contents/MacOS`. The default prefix is `~/Applications`, never `/Applications`. The command prints one JSON object: `appId`, `bundle`, `exec`, `dmg`, `signed`.

**Sealing.** The bundle is signed ad hoc (`codesign --sign -`, no certificate), which Apple silicon requires and which ties the bundle identifier to the program, so notification permission is kept per app. `codesign` wants every file in `Contents/MacOS` signed before it seals the bundle, not only Mach-O files: a NativeAOT app has one file there, a managed `--no-aot` app has hundreds of assemblies. `install` signs those files, then the bundle, then runs `codesign --verify --deep --strict` and fails with `sign_failed` and codesign's message if the bundle does not pass. Both kinds of bundle verify and launch through LaunchServices.

**Signing with your own identity.** `--identity "Developer ID Application: Name (TEAMID)"` (or the environment variable `ONEAPP_SIGN_IDENTITY`) signs with that certificate from your keychain instead: with the hardened runtime and a secure timestamp, which notarization requires, and the disk image is signed too. A managed `--no-aot` bundle also gets the entitlements the .NET runtime needs under the hardened runtime (`allow-jit`, `allow-unsigned-executable-memory`, `disable-library-validation`); `--entitlements FILE` replaces them. With notary settings (below) the app is submitted to Apple's notary service, waited on and stapled; when there is an image, the image is built from the stapled app and submitted and stapled in turn (two submissions), so the app opens offline after it is dragged out of the image. An ad-hoc-signed app that was downloaded from the internet is held back by Gatekeeper until the user allows it in System Settings; a notarized one is not.

**The disk image.** `--dmg` (or `--dmg-out FILE`, default `<prefix>/<name>.dmg`) builds a compressed read-only image, volume name `<OneAppName>`, that holds the bundle and a link to `/Applications`. Opening it shows the app and the Applications link; dragging the app to either Applications folder (or `cp -R` / `ditto`) installs it, and the copy verifies and launches the same as the original. Eject the image afterwards (`hdiutil detach "/Volumes/<name>"`).

**Uninstalling.** Drag the app from `~/Applications` to the Trash, or run `oneapp uninstall <app id>` (it removes every `.app` in `--prefix` whose bundle identifier matches, and exits 1 when it removed none). The app's own data is not touched; it is where the app put it: normally `~/Library/Application Support/<OneAppId>`, `~/Library/Preferences/<OneAppId>.plist` and `~/Library/Caches/<OneAppId>`, which can be deleted by hand.

A Debug install keeps the development harness (Release builds contain no listener); a LaunchServices launch passes it with `open --env ONEAPP_HARNESS=unix:auto --env ONEAPP_HARNESS_INFO=FILE <bundle>`. See [harness.md](harness.md).

## `oneapp package`

```
oneapp package <project|dir> --format appimage|deb|web [--rid linux-x64|linux-arm64] [--output DIR] [--configuration Release] [--no-aot]
```

It publishes the app (NativeAOT when the project sets `PublishAot`; `--no-aot` publishes a self-contained managed build, meant for trying things on a machine without the native toolchain), then writes the package into `--output` (default: the `dist` folder beside the project file, for every format, so the files to hand out are in one place; the template's `.gitignore` leaves it out) and prints one JSON object: `format`, `file`, `size`, `package`, `version`, `depends` (deb). Errors are one JSON object with a `code` and a `message` that names the fix; exit code 2 means the project needs a change, 1 means the tool or a download failed.

A NativeAOT program is linked against the glibc of the machine that builds it, and the deb's `Depends` records the newest glibc version it uses. Build on any current distribution: `RecursiveAI.OneApp` binds the libm functions that recent glibc releases re-versioned (`atan2f`, `asinf`, `acosf`, `fmod`, `log10f`, `hypot` and others, whether the runtime or your own `Math`/`MathF` calls reach them) to the versions every glibc exports, so the program needs glibc 2.34 (Ubuntu 22.04, Debian 12, RHEL 9) whatever the build machine has. 2.34 is the least a program linked on a newer machine can need, because the C library took over threads and `dlopen` then; to support older distributions build on one, since the linker picks the versions it finds. `oneapp package` warns when the program still needs more than 2.34, naming how to find the symbol. `OneAppGlibcCompat=false` turns the binding off (Linux x64 and arm64 glibc only; the stubs are `buildTransitive/glibc-*.s`, assembled during the native link). Cross-architecture builds (`--rid linux-arm64` on x64, or the other way round): with `--no-aot` they need nothing more (the self-contained build is managed code plus the runtime's prebuilt libraries, and both a `.deb` and an `.AppImage` come out); NativeAOT needs clang, lld and the other architecture's cross toolchain and system libraries, otherwise build on a machine of the target architecture.

Symbol files (`*.dbg`, `*.pdb`), API documentation (`*.xml` with a `<doc>` root) and the runtime's LTTng trace provider (`libcoreclrtraceptprovider.so`) are left out of both formats. The trace provider is loaded only when the tracing library is installed, and keeping it would add a dependency whose name differs between distributions (`liblttng-ust.so.0` or `.so.1`). The same rule covers any other file that asks for the tracing library: `liblttng-ust.so.*` is an optional runtime library, so it is never listed in `Depends` and never stops the build with `unknown_library`. Every other library a file needs that no package name is known for still stops with `unknown_library`; name its package in `<OneAppDebDepends>`.

### Project properties

The same MSBuild properties `oneapp install` reads, plus the ones a package needs:

| Property | Used for | Default |
|---|---|---|
| `OneAppId` | desktop entry and icon file name; reverse-DNS | required |
| `OneAppName` | the entry's `Name`; the AppImage file name | the id |
| `OneAppComment` | the entry's `Comment`; the deb's one-line description | the name |
| `OneAppCategories` | the entry's `Categories` | none |
| `OneAppIcon` | PNG or SVG, path relative to the project | none (required for an AppImage) |
| `OneAppVersion` | package version | `1.0.0` |
| `OneAppUrlScheme` (items, or `OneAppUrlSchemes`, `;`-separated) | URL schemes that open the app: desktop entry and defaults, MSIX protocol or per-user registry, `CFBundleURLTypes`, Android intent filter; see [integration.md](integration.md) | none |
| `OneAppDocumentType` (items) | File types the app opens, with `MimeType`, `Description`, `Role` (Editor or Viewer) and optionally `Defines` and `Uti`: desktop entry `MimeType=` and shared-mime-info, MSIX file type association, `CFBundleDocumentTypes`, Android intent filters; see [documents.md](documents.md) | none |
| `OneAppPermissionUsage` (items, `Description` metadata) | why the app asks for Camera, Microphone, Notifications, Location or Biometrics ("confirm it's you"): `Info.plist` usage strings, Android permissions | none |
| `OneAppMaintainer` | deb `Maintainer`, `Name <address>` | required for a deb |
| `OneAppPackageName` | deb package name (lower case letters, digits, `+ - .`) | the assembly name, lower-cased |
| `OneAppDescription` | extra paragraphs of the deb description | none |
| `OneAppHomepage` | deb `Homepage` and the copyright file's source line | none |
| `OneAppLicense` | the copyright file's license line | "see the project" |
| `OneAppDebSection` | deb `Section` | `utils` |
| `OneAppDebDepends` | extra deb dependencies, comma separated | none |

The version must start with a digit and use only letters, digits and `. + ~ - :` (Debian Policy 5.6.12). `SOURCE_DATE_EPOCH`, when set, becomes the archive's modification time.

## The deb

Written by this tool, so `dpkg-deb` is not needed to build one. Layout:

- `/usr/lib/<package>/`: the published files.
- `/usr/bin/<package>`: a symbolic link to the program.
- `/usr/share/applications/<OneAppId>.desktop`: the desktop entry (`Exec=/usr/bin/<package> %U`).
- `/usr/share/icons/hicolor/<W>x<H>/apps/<OneAppId>.png` (or `scalable/apps/<OneAppId>.svg`).
- `/usr/share/doc/<package>/copyright` (machine-readable, with the license from `OneAppLicense`) and `changelog.gz` (one entry for the version; `changelog.Debian.gz` when the version has a `-revision`).

The archive is the `ar` container `deb(5)` describes: `debian-binary` (`2.0`), `control.tar.gz` (`control`, `md5sums`) and `data.tar.gz`, ustar tars owned by root. Check one with `dpkg-deb --info` and `--contents`. Installing a higher version over a lower one is an ordinary `dpkg` upgrade: the old files go, the new ones come, nothing outside `/usr` is touched. Lintian 2.129 (`--pedantic`) reports two tags on a package this tool makes, and both stay: `embedded-library zlib`, because the runtime statically links zlib (NativeAOT into the program, or the runtime's `libSystem.IO.Compression.Native.so` in a `--no-aot` build), which an app cannot change; and `no-manual-page` (a pedantic warning) for the program in `/usr/bin`. Everything else passes: the maintainer is quoted when its name has a comma, the changelog is `changelog.gz` for a version with no revision (`changelog.Debian.gz` with one), shared libraries and managed assemblies are not executable, and the extended description is `OneAppDescription` or a one-line default.

### Dependencies

`Depends` is computed from the published files, not guessed:

1. Every `DT_NEEDED` library of every ELF file in the publish folder that the folder does not carry itself, mapped to its Debian package (`libc.so.6`, `libm.so.6` and the loader to `libc6`; `libstdc++.so.6` to `libstdc++6`; `libz.so.1` to `zlib1g`; ...). A library the table does not know is an error (`unknown_library`): name its package in `OneAppDebDepends`.
2. `libc6 (>= X.Y)`, where X.Y is the newest `GLIBC_` symbol version the files use (`DT_VERNEED`).
3. The libraries OnePlatform opens with `dlopen`, which never show up as `DT_NEEDED`: `libvulkan.so.1` (`libvulkan1`), `libwayland-client.so.0` (`libwayland-client0`), `libX11.so.6` (`libx11-6`) and `libxkbcommon.so.0` (`libxkbcommon0`). The binary uses whichever of Wayland or X11 the session offers, so both are required.
4. `OneAppDebDepends`.

`Recommends` lists what is used when present: `mesa-vulkan-drivers | libvulkan-driver` (a Vulkan driver), `libx11-xcb1` and `libxkbcommon-x11-0` (the X11 session's keyboard handling), and `xdg-desktop-portal` (file dialogs, notifications, global shortcuts, screenshots).

## The AppImage

A type 2 AppImage ([specification](https://github.com/AppImage/AppImageSpec/blob/master/draft.md)): the AppImage project's runtime, then a SquashFS 4 image of an AppDir:

- `AppRun`: a shell script that starts `usr/bin/<program>` from wherever the image is mounted.
- `<OneAppId>.desktop` with `Icon=<OneAppId>`, `Exec=<program>` and `X-AppImage-Version`.
- `<OneAppId>.png` (or `.svg`) and `.DirIcon`.
- `usr/bin/`: the published files.

The image is written by this tool (zlib-compressed SquashFS, no fragments or extended attributes), so `mksquashfs` is not needed. The runtime is a binary of the AppImage project's, not ours: `oneapp` downloads the pinned release (`runtime-x86_64` or `runtime-aarch64` of `type2-runtime` 20251108) on first use, checks its SHA-256 against the value compiled in, and keeps it under `$XDG_CACHE_HOME/oneapp/appimage-runtime/` (else `~/.cache`). Nothing of it is in this repository. Without network access, download the file yourself and set `ONEAPP_APPIMAGE_RUNTIME` to it; it is checked against the same hash.

Running one needs FUSE 2 or 3 (`fusermount`) to mount the image. Without it, `./App.AppImage --appimage-extract-and-run` unpacks to a temporary folder and runs from there; `--appimage-extract` unpacks only. Desktop integration is `oneapp install App.AppImage` (`--prefix DIR` keeps the file somewhere other than `~/Applications`). It asks the image for its desktop entry and icon (`--appimage-extract`, which needs no FUSE) and writes the entry with `Exec=` pointing at the installed file and the icon into the `hicolor` theme, so the menu shows the app's icon instead of a generic one. The entry records the file (`X-OneApp-AppImage`), so `oneapp uninstall <app id>` removes the file, the entry and the icon and nothing else. Installing a newer image over an older one replaces the file by rename and prints `previousVersion`. Without `oneapp`, copy the `.desktop` file out of the image, set its `Exec=` to the `.AppImage` path and put it in `~/.local/share/applications/`, with the icon in `~/.local/share/icons/hicolor/<size>/apps/`.

Both formats carry the development harness only if the app was published with `--configuration Debug`; Release packages contain no listener.

## Checking a package

```
dpkg-deb --info App.deb; dpkg-deb --contents App.deb
dpkg-deb -x App.deb /some/scratch/root && /some/scratch/root/usr/bin/<package> ...
./App.AppImage --appimage-extract-and-run     # or just run it
unsquashfs -l -offset $(./App.AppImage --appimage-offset) App.AppImage
```

## Windows: MSIX

`oneapp package <project> --format msix` publishes the app for `win-x64` (or `--rid win-arm64`) and writes an `.msix`, an ordinary package that Windows installs per user once it is signed; with a certificate configured (below) it is signed here. It reads the same project properties as the other formats (`OneAppId` becomes the package name, `OneAppName` the display name, `OneAppVersion` the version, padded to four parts, and `OneAppIcon` the tile logos). `--publisher "CN=Name"` sets the package publisher; it must equal the subject of the certificate you sign with, and with a certificate configured the flag can be left out and the subject is used. A name with a comma in a value (`CN="Name, LLC"`) loses its quotes in Windows PowerShell 5, which passes `CN=Name, LLC` on; `oneapp` puts the quotes back, so either form works. The writer is ours: a stored zip, the block map, the manifest and the content types, with no Windows SDK needed to produce the file. The result object says `"signed"` and `"timestamped"`; with no certificate it is `"signed": "false"` and a note on stderr says what to set.

Sign it with your own certificate (for a test machine, a self-signed one whose subject is the publisher, trusted in `LocalMachine\TrustedPeople`):

```
signtool sign /fd SHA256 /f cert.pfx /p password app.msix
Add-AppxPackage -Path app.msix
```

The app then has a Start-menu entry, its own identity and an entry in Settings > Apps; `Remove-AppxPackage` removes it. A packaged app is a full-trust desktop app: it keeps the tray icon, the global hotkeys and the file dialogs of an unpackaged one. Installing through a remote shell session fails with access denied; install from the user's own desktop session. Signing with a certificate from a certificate authority, and the Store, are outside this tool.

## Web: a folder for any static host

`oneapp package <project> --format web [--output DIR] [--configuration Release]` publishes a `Microsoft.NET.Sdk.WebAssembly` project (it needs the `wasm-tools` workload) and copies the site to `<output>/<name>-<version>-web`: `index.html`, `oneui-browser.js` and `_framework/`, with the pre-compressed `.br` and `.gz` copies the SDK writes. It runs on every OS. The result object has `folder`, `files`, `size` and `entry`. [browser.md](browser.md) is the project side.

Serve the folder from any static file server, at the site root or under a sub-path (set `<base href>` for a sub-path). Plain file serving is enough; two things matter:

- **MIME types.** `.wasm` must be `application/wasm` (a browser refuses to compile anything else), `.js` and `.mjs` `text/javascript`, `.json` `application/json`, and `.dat` (ICU and timezone data, when the app has them) `application/octet-stream`. Current nginx, Apache, Caddy, S3-style hosts and Python's `http.server` already map these.
- **Compression and caching.** Serve the `.br` file with `Content-Encoding: br` when the request accepts it (else `.gz`, else the plain file); a server that only serves plain files still works, with a larger download. The runtime files under `_framework/` are named by content when `WasmFingerprintAssets` is on (the default), so they can be cached for a year as `immutable`. `index.html` and `oneui-browser.js` keep their names: serve those with `Cache-Control: no-cache`, and an update is just replacing the folder.

`dotnet run` on the same project serves the bridge module too, so `./oneui-browser.js` works in development as in the package.

## Set up signing once

Signing is configured once; after that every `package` and `install` signs. Each setting comes from, first found wins: a flag, an environment variable, a project property, the per-user file `signing.json` (`~/.config/oneapp/`, `~/Library/Application Support/oneapp/`, `%APPDATA%\oneapp\`; `ONEAPP_SIGNING_CONFIG` names another file; paths in it are relative to it). The certificate password comes from the environment or that file only, never from the project. A project that is checked in carries only `<OneAppSignIdentity>`, `<OneAppCertificate>` (a path relative to the project), `<OneAppCertificateThumbprint>` and `<OneAppTimestampUrl>`.

Example `signing.json` (every key optional):

```json
{ "identity": "Developer ID Application: Name (TEAMID)", "notaryKey": "AuthKey_ABC123.p8", "notaryKeyId": "ABC123", "notaryIssuer": "69a6de70-0000-0000-0000-000000000000",
  "certificate": "codesign.pfx", "password": "...", "timestampUrl": "http://timestamp.digicert.com" }
```

### macOS: sign and notarize

- **Sign:** `--identity` / `ONEAPP_SIGN_IDENTITY` / `identity` is a Developer ID Application certificate in your keychain. Without one the bundle is signed ad hoc, and `oneapp` prints that it was not notarized.
- **Notarize:** create an App Store Connect API key (Users and Access, Integrations; role Developer) and keep the `.p8` file. Set the key file (`--notary-key` / `ONEAPP_NOTARY_KEY` / `notaryKey`), the key id (`--notary-key-id` / `ONEAPP_NOTARY_KEY_ID` / `notaryKeyId`) and the issuer id (`--notary-issuer` / `ONEAPP_NOTARY_ISSUER` / `notaryIssuer`). `oneapp install --dmg` then runs `xcrun notarytool submit FILE --key … --key-id … --issuer … --wait`, and on acceptance `xcrun stapler staple` on the image and the bundle. `--no-notarize` skips it.
- **Errors** (exit code 1 or 2, JSON `error.code`): `notary_incomplete` names the missing settings, `notary_key_missing`, `notary_needs_identity`, `notarize_failed` (tool missing, credentials refused), `notarize_rejected` (carries Apple's submission id and log), `staple_failed`.

### Windows: sign the MSIX

Windows installs only signed packages, and the publisher in the manifest must equal the certificate's subject (`publisher_mismatch` otherwise; with a certificate configured `--publisher` may be left out and the subject is used). Pick one way to sign:

- **A .pfx file** (`--cert` / `ONEAPP_WINDOWS_CERT` / `OneAppCertificate` / `certificate`, password in `ONEAPP_WINDOWS_CERT_PASSWORD` or `password`). Signed by `oneapp` itself, in managed code, so it works when packaging on Linux or macOS too. RSA and ECDSA keys; the certificate needs the Code Signing usage.
- **A certificate in the Windows store** (`--cert-thumbprint` / `ONEAPP_WINDOWS_CERT_THUMBPRINT` / `thumbprint`): the current user's or the computer's personal store, on Windows only (`cert_store_unavailable` elsewhere).
- **Microsoft's cloud signing service** (Azure Trusted Signing, now Artifact Signing), where the certificate never leaves the service. Following Microsoft's documentation: create a signing account and a certificate profile (public trust for a published app), install the Windows SDK's `signtool` (10.0.2261 or newer) and Microsoft's client tools (`winget install -e --id Microsoft.Azure.ArtifactSigningClientTools`), give your identity the "Signer" role on the account and sign in the way the service documents (`az login`, or the `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET` variables). Then set the endpoint (`--cloud-endpoint` / `ONEAPP_CLOUD_SIGN_ENDPOINT` / `cloudEndpoint`, such as `https://eus.codesigning.azure.net`), the account (`--cloud-account` / `ONEAPP_CLOUD_SIGN_ACCOUNT` / `cloudAccount`) and the profile (`--cloud-profile` / `ONEAPP_CLOUD_SIGN_PROFILE` / `cloudProfile`). `oneapp` writes the metadata file and runs `signtool sign /fd SHA256 /tr http://timestamp.acs.microsoft.com /td SHA256 /dlib Azure.CodeSigning.Dlib.dll /dmdf metadata.json FILE`; it references no package for this. Pass the profile's subject as `--publisher` (or `OneAppPublisher`), since the certificate is not on this machine. It runs on Windows only (`cloud_sign_unavailable`). `ONEAPP_SIGNTOOL` and `ONEAPP_CLOUD_SIGN_DLIB` name the two files when they are not found in the SDK folder and in `%LOCALAPPDATA%\Microsoft\MicrosoftArtifactSigningClientTools`.
- **Timestamp:** `--timestamp-url` / `ONEAPP_TIMESTAMP_URL` / `timestampUrl` (an RFC 3161 service). Without one the signature stops being valid when the certificate expires, and `oneapp` says so.
- **Errors:** `cert_missing`, `cert_password`, `cert_no_key`, `cert_expired`, `cert_not_code_signing`, `cert_not_found`, `cert_conflict` (more than one way set), `cloud_sign_incomplete`, `bad_cloud_endpoint`, `signtool_missing`, `cloud_dlib_missing`, `cloud_sign_failed` (with signtool's message), `timestamp_failed`.

For a test machine, a self-signed certificate whose subject is the publisher works if it is added to the computer's *Trusted People* store (and, for `signtool verify`, *Root*).

## Installing on Windows

`oneapp install <project>` installs for the current user, no administrator rights, and `oneapp uninstall <app id>` removes it.

- **With a certificate configured** it builds the signed MSIX and runs `Add-AppxPackage -ForceApplicationShutdown` (so a running copy is closed and upgraded in place): a Start-menu entry, an entry in Settings > Apps, its own identity, clean removal. The certificate has to be trusted on the machine (a certificate from a certificate authority is; a self-signed one needs Trusted People). Install from the user's own desktop session; over a remote shell Windows answers access denied. `tools/msix-check.ps1` walks `samples/Installable` through install, launch from the Start menu, upgrade and removal with a signed package.
- **Without one** there is no package, because Windows will not install an unsigned one. The files go to `%LOCALAPPDATA%\Programs\<app id>`, a shortcut to the Start menu's Programs folder and an Uninstall entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\<app id>`, which is what a classic per-user installer writes: Windows lists the app in the Start menu and in Settings > Apps, and its Uninstall button runs the `uninstall.ps1` next to the program. The icon is the `OneAppIcon` PNG (256 pixels or smaller). `--unpackaged` forces this path even when a certificate is configured. The app has no package identity this way, so features that need one (packaged toast notifications with actions) behave as in an unpackaged app.

## Android

`oneapp package <project> --format apk` publishes the app as a NativeAOT library for `arm64-v8a` (every current phone; `--abi arm64-v8a,x86_64` adds the x86-64 emulators, and the package grows by one library), wraps it with the manifest and icon in an APK, aligns it for 16 KiB pages and signs it. `oneapp install <project> --android [--serial S]` builds for the connected device or emulator and installs the package; it adds nothing else to the device, and `oneapp uninstall <package> --android` removes it. Properties, signing and the tools you need are in [mobile.md](mobile.md#android). `--format aab` writes an Android App Bundle for stores from the same build (a `base` module with the manifest, resources, dex and the libraries of every ABI, signed with the release key store as a JAR signature, in managed code); both ABIs (`arm64-v8a` and `x86_64`) are the default for a bundle, because the store hands each device only the library for its own ABI (about 44 MB for the template app); pass `--abi` to limit it. An `.apk` is what people sideload onto one device, so it carries `arm64-v8a` alone by default (about 45 MB for the template app, against 91 MB with both); install it on an x86-64 emulator with `--abi x86_64` (`oneapp run --android` and `oneapp install --android` pick the connected device's ABI themselves). A build that works leaves only the package in `dist`; one that fails keeps its scratch folder (`.android-<name>`) there.

**Why 45 MB.** The library of the template app (stripped, NativeAOT) is 43 MiB: about 17 MB of compiled code (the HTML, CSS and layout engine, the image and media readers, the base library), 11.5 MB of data the engine embeds (the bundled fonts), 4.6 MB of type information, 4.3 MB of compressed static data, 2 MB of preinitialized objects and the rest runtime and metadata. It is stored uncompressed in the package because the system maps it from there; gzip would take it to 21 MB, but a compressed library must be extracted on install, so the device would hold both. Trying the compiler's size options on the template app gave: `OptimizationPreference=Size` -1%, plus identical-body folding and no stack-trace data -5% (the stack-trace data is what crash reports print, so it stays), so the defaults stand. What would make the package smaller is the engine's bundled fonts and optional parts, which the engine packages own.
