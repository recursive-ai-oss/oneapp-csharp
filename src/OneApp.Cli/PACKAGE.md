# RecursiveAI.OneApp.Cli

The `oneapp` command line tool, installed with `dotnet tool install --global RecursiveAI.OneApp.Cli`. It launches OneApp apps, drives them, and packages them. Output is JSON.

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

`install` publishes the app, with NativeAOT when the project asks for it, and puts it in the user's launcher: a desktop entry and icon on Linux, a signed `.app` bundle in `~/Applications` on macOS (ad hoc by default; `--identity` takes a certificate). The app's identity, name, icon and version come from MSBuild properties (`OneAppId`, `OneAppName`, `OneAppIcon`, `OneAppVersion`). Signing with your own certificate and notarization stay with the account that owns them.

See [packaging](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/packaging.md) for the formats and properties and [harness](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/harness.md) for the verbs.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
