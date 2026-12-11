# RecursiveAI.OneApp.Cli

The `oneapp` command-line tool for apps built on RecursiveAI.OneApp: run an app, drive it the way a person does (query, click, type, capture) and package it for Linux, macOS, Windows, Android and iOS. Install it with `dotnet tool install --global RecursiveAI.OneApp.Cli`; output is JSON.

```
oneapp run <project|dir> [--headless] [--detach]      start a Debug build with its development listener on
oneapp query|click|type|press|wait|capture ...        drive the running app the way a person does
oneapp call <verb> [json]                             any harness verb
oneapp mcp                                            a stdio MCP bridge to the running app
oneapp install <project|dir> [--no-aot]               install for the current user
oneapp package <project|dir> --format deb|appimage    write a file to hand out (Linux)
oneapp install <project|dir> --dmg                    macOS: an app bundle and a disk image
oneapp uninstall <app id|project|dir>
```

`install` publishes the app, with NativeAOT when the project asks for it, and puts it in the user's launcher: a desktop entry and icon on Linux, a signed `.app` bundle in `~/Applications` on macOS (ad hoc by default; `--identity` takes a certificate, and notary settings add notarization and stapling), and on Windows a signed MSIX when a certificate is configured, otherwise the files in `%LOCALAPPDATA%\Programs` with a Start-menu shortcut and an Apps & features entry. The app's identity, name, icon and version come from MSBuild properties (`OneAppId`, `OneAppName`, `OneAppIcon`, `OneAppVersion`). Set signing up once, in the environment or a per-user file (`docs/packaging.md`, "Set up signing once"); certificates and Apple or Microsoft accounts are yours.

See [packaging](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/packaging.md) for the formats and properties and [harness](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/harness.md) for the verbs.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
