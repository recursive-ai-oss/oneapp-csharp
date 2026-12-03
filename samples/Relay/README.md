# Relay

A deployment console written with OneApp: four screens, built from `RecursiveAI.OneApp.Kit` and a handful of components of its own. The same markup and C# run natively
in a window and, compiled to WebAssembly, in a browser.

| Screen | What it shows |
|---|---|
| Overview | Four headline numbers with trend lines, a traffic chart (7 or 30 days, hover for values), weekly deployments as bars, recent activity |
| Deployments | Search, status and environment filters, sortable columns, paging, a redeploy button per row; narrow windows get a card list in place of the table |
| Services | One card per service with health numbers, a trend, an auto-deploy switch |
| Settings | Profile form with validation, dark mode and accent colour (design tokens), notification switches |

Also: a **New deployment** dialog with validation (a production deployment needs a confirmation), toasts, and a command palette on **Ctrl+K**. New deployments move
from Queued to Running to Succeeded on their own. The sidebar becomes a tab bar below 760 px, with touch-sized targets.

Everything the app owns carries a stable `id` (`nav-deployments`, `search`, `deploy-submit`, ...) and an accessible name, so a script can drive it by selector.

## Run it

```
dotnet run --project samples/Relay                    # a window
dotnet run --project samples/Relay -- --dark --screen deployments --size 390x780
dotnet oneapp install samples/Relay                   # NativeAOT publish and a launcher entry
```

In the browser:

```
dotnet publish samples/Relay.Browser -c Release -p:WasmFingerprintAssets=false
# serve the publish folder's wwwroot: index.html is <relay-app>, elements.html shows each screen as its own element
```

`<relay-app screen="deployments" accent="green" dark>` is the whole application; `<relay-overview>`, `<relay-deployments>`, `<relay-services>` and
`<relay-settings>` are single screens with their own theme.

## Checks

- `tests/Relay.Tests` drives the app headlessly: navigation, search, sort, paging, the form's errors and a valid submission, the palette, the theme switch, the phone layout.
- `node tools/web/run-relay.mjs --site <wwwroot> --out <dir> [--width 390 --height 800]` drives the published browser build in headless Chrome the same way and fails on any console error.

## Where things are

| File | |
|---|---|
| `RelayApp.*` | The shell: sidebar, top bar, tab bar, screen switching, dialogs |
| `OverviewScreen.*`, `DeploymentsScreen.*`, `ServicesScreen.*`, `SettingsScreen.*` | The screens |
| `DeployDialog.*`, `CommandPalette.*` | The form and the palette |
| `AreaChart.*`, `BarChart.*`, `Sparkline.*` | Charts drawn with inline SVG and boxes, hover readouts included |
| `Data.cs`, `DeploymentStore.cs` | Sample data (fixed, so every run looks the same) and the shared list |
