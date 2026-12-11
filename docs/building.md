# Building from source

```
dotnet build OneApp.slnx
dotnet test --project tests/OneApp.Tests
```

`RecursiveAI.OnePlatform` and `RecursiveAI.OneUI` are referenced one of two ways, chosen by the MSBuild property `OneAppSiblingSources` (default in `Directory.Build.props`). With `true` the projects reference sibling checkouts (`../oneplatform-csharp`, `../oneui-csharp`), for developing the three together. With `false` they are package references, at `OnePlatformVersion` and `OneUIVersion` from `Directory.Packages.props`, and the repository builds on its own: `dotnet build -p:OneAppSiblingSources=false`. To try that against unreleased packages, pack the two libraries into a folder and add `-p:OnePlatformVersion=<version> -p:OneUIVersion=<version> -p:RestoreAdditionalProjectSources=<folder>`. Set `ONEAPP_ARTIFACTS` to choose where build output goes.

The tests run on the headless backend and open no window, tray item or dialog on your desktop. A test that needs a real window on macOS must skip unless `ONEPLATFORM_LIVE_DESKTOP=1` is set, so background runs on a logged-in Mac never touch the session.

## Samples

`samples/` has a hello window (`Hello`), the kit gallery, a native component sample, a desktop-shell demo, `Relay` (a four-screen app that runs on every target, with `Relay.Browser`; the screenshots in the README are its), phone samples (`Phone`, `Mobile`), an installer check app (`Installable`) and browser samples.
