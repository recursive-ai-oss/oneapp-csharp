# Packaging: files to hand out

`oneapp install` puts an app in the current user's launcher from source. To give an app to other people there is a file to download:

| Platform | Command | Result |
|---|---|---|
| Linux | `oneapp package <project> --format deb` | `<package>_<version>_<arch>.deb` |
| Linux | `oneapp package <project> --format appimage` | `<Name>-<version>-<arch>.AppImage` |
| macOS | `oneapp install <project> --dmg` | an `.app` bundle and a `.dmg` (see [shell.md](shell.md)) |

Windows packaging is not done yet. Nothing here signs anything; signing, notarization and package repositories belong to whoever owns the accounts.

## `oneapp package`

```
oneapp package <project|dir> --format appimage|deb [--rid linux-x64|linux-arm64] [--output DIR] [--configuration Release] [--no-aot]
```

It publishes the app (NativeAOT when the project sets `PublishAot`; `--no-aot` publishes a self-contained managed build, meant for trying things on a machine without the native toolchain), then writes the package into `--output` (default: the current folder) and prints one JSON object: `format`, `file`, `size`, `package`, `version`, `depends` (deb). Errors are one JSON object with a `code` and a `message` that names the fix; exit code 2 means the project needs a change, 1 means the tool or a download failed.

Build on the oldest distribution you want to support: a NativeAOT program is linked against the glibc it was built with, and the deb's `Depends` records that version. Cross-architecture builds (`--rid linux-arm64` on x64) need the cross toolchain `dotnet publish` itself asks for.

Symbol files (`*.dbg`, `*.pdb`) and API documentation (`*.xml` with a `<doc>` root) are left out of both formats.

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
- `/usr/share/doc/<package>/copyright`.

The archive is the `ar` container `deb(5)` describes: `debian-binary` (`2.0`), `control.tar.gz` (`control`, `md5sums`) and `data.tar.gz`, ustar tars owned by root. Check one with `dpkg-deb --info` and `--contents`.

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

Running one needs FUSE 2 or 3 (`fusermount`) to mount the image. Without it, `./App.AppImage --appimage-extract-and-run` unpacks to a temporary folder and runs from there; `--appimage-extract` unpacks only. Desktop integration (a launcher entry that runs the file) is the user's, or a helper's: copy the `.desktop` file out of the image, set its `Exec=` to the `.AppImage` path and put it in `~/.local/share/applications/`.

Both formats carry the development harness only if the app was published with `--configuration Debug`; Release packages contain no listener.

## Checking a package

```
dpkg-deb --info App.deb; dpkg-deb --contents App.deb
dpkg-deb -x App.deb /some/scratch/root && /some/scratch/root/usr/bin/<package> ...
./App.AppImage --appimage-extract-and-run     # or just run it
unsquashfs -l -offset $(./App.AppImage --appimage-offset) App.AppImage
```
