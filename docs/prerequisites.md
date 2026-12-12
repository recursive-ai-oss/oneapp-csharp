# Prerequisites

What each kind of build needs on the machine, and how to install it. `oneapp doctor` checks all of it and prints what is present, what is missing and the command to install it:

```
dotnet tool restore            # in a project made from the template; or: dotnet tool install -g RecursiveAI.OneApp.Cli
dotnet oneapp doctor           # JSON: {"os", "ready", "checks": [{target, needed, name, status, detail, install}]}
dotnet oneapp doctor --text    # the same, to read
dotnet oneapp doctor --target android
```

`needed` says which step wants the item: `build` (`dotnet build`), `run` (starting the app), `aot` (the NativeAOT publish behind `oneapp install` and `oneapp package`) or `package`. `status` is `present`, `missing` (the desktop build for this computer fails without it) or `not_found` (an optional piece, or a target such as Android that you may not use). The exit code is 1 when something `missing` is listed, so a script can stop before a long build.

| For | You need | Install |
|---|---|---|
| Everything | The .NET 10 SDK | <https://dotnet.microsoft.com/download>, or the `dotnet-install` script; put it on `PATH` or set `DOTNET_ROOT` |
| `dotnet run`, tests, `oneapp run` | nothing more on Windows, macOS and desktop Linux (Wayland or X11). A machine with no display (CI, SSH) runs on the headless backend: use `oneapp run <project> --headless` | |
| Linux: `oneapp install`, `oneapp package` (NativeAOT) | `clang` or `gcc` as the linker driver (the publish uses `clang` when it is on `PATH` and `gcc` otherwise; a name with a version, `clang-18`, is not looked for); `binutils` (`objcopy`). No zlib headers: the runtime pack carries its own `libz.a` | Debian/Ubuntu: `sudo apt install clang binutils`. Fedora: `sudo dnf install clang binutils`. Arch: `sudo pacman -S clang binutils` |
| Linux: GPU drawing | a Vulkan loader and a driver (`libvulkan.so.1`) | `sudo apt install libvulkan1` and your GPU's Mesa or vendor driver. Without one the window is drawn on the CPU |
| Linux: `.deb`, AppImage | nothing; written by `oneapp` itself | |
| Windows: NativeAOT | MSVC build tools (the C++ x64/x86 workload) and a Windows SDK | `winget install Microsoft.VisualStudio.2022.BuildTools --override "--add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"`, or tick "Desktop development with C++" in the Visual Studio installer |
| Windows: MSIX | nothing to build; `signtool` only for a certificate in the Windows store | part of the Windows SDK |
| macOS: NativeAOT, `.app`, `.dmg` | Xcode or the Command Line Tools (clang, the linker, the macOS SDK), `codesign` | `xcode-select --install`, or Xcode from the App Store then `sudo xcode-select -s /Applications/Xcode.app/Contents/Developer` |
| macOS: notarization, a Developer ID | an Apple Developer account | [packaging.md](packaging.md) |
| Android: `.apk`, `.aab`, `oneapp run --android` | the Android SDK (`build-tools`, a platform, `platform-tools`, an NDK) in `ANDROID_HOME`, a JDK (`javac`) only when the platform package has no prebuilt activity, and **a Linux x86-64 computer**: the NativeAOT library is linked with the NDK's Linux toolchain | [command-line tools](https://developer.android.com/studio#command-line-tools-only), then `sdkmanager "build-tools;36.0.0" "platforms;android-36" "platform-tools" "ndk;27.2.12479018"`. A JDK 17+: `sudo apt install openjdk-17-jdk-headless` |
| iOS: `.ipa`, Simulator | a Mac with Xcode and the iOS platform; a provisioning profile and signing identity for a device | Xcode from the App Store; [mobile.md](mobile.md) |
| Browser: publish a site | the `wasm-tools` workload (`dotnet publish` of a `browser-wasm` project) | `dotnet workload install wasm-tools` |
| Browser: try it headlessly | Chrome or Chromium and Node 22 (for `tools/web`) | your package manager |

`dotnet build` and `dotnet run` of a desktop app need only the SDK: the native toolchain is for the NativeAOT publish (`PublishAot` is on in the template, and `oneapp install` and `oneapp package` use it). To try packaging without it, `--no-aot` publishes a self-contained managed build instead ([packaging.md](packaging.md)).
