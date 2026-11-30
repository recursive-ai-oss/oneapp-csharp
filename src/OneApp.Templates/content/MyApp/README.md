# MyApp

A OneApp desktop app. The page is `MainPage.html` (markup), `MainPage.css` and `MainPage.cs`; `Program.cs` opens the window.

```
dotnet tool restore                 # the oneapp tool
dotnet run                          # open the window
dotnet oneapp run . --detach        # Debug build with the development harness on
dotnet oneapp click '#count'        # drive it like a person
dotnet oneapp capture --out out.png
dotnet oneapp install .             # NativeAOT build and a launcher entry
```
