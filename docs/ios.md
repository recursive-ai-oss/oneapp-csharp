# OneApp on iOS and iPadOS

An app built for `ios-arm64` (devices) or `iossimulator-arm64` (the Simulator) is a NativeAOT executable inside an app bundle. UIKit owns the main thread; the app's own `Main` runs on a thread of its own once the window exists, so the program needs a class `Program` with `static int Main(string[] args)` (top-level statements cannot be called). Nothing but our code, the one* libraries, the runtime and Apple's frameworks ships. Building needs a Mac with Xcode; no .NET workload is installed (OnePlatform's build file adds the two identifiers to the compiler pack's list and writes the program entry; the compiler and runtime packs are ordinary packages).

`samples/Phone` is a small app laid out this way.

## Commands

```
oneapp run <project> --ios [--simulator NAME|UDID | --device ID] [--no-harness] [-- app args]
oneapp install <project> --ios [--simulator NAME|UDID | --device ID] [--no-harness]
oneapp package <project> --format simulator-app|ipa [--device ID] [--harness] [--distribution] [--output DIR]
```

`run` builds, installs, starts the app and prints where its listener is; `--app <info file>` then drives it like any other OneApp app. The bundle takes its id from `OneAppId` (or `IosBundleId`), its name from `OneAppName`, its version from `OneAppVersion`, its icon from `OneAppIcon` (a PNG, scaled to the sizes iOS looks for) and its orientations from `IosOrientation` (`all`, `landscape`, `portrait`).

## Signing

The Simulator takes an ad-hoc signature. A device needs a provisioning profile for the bundle id that lists the device, and a code-signing identity whose certificate the profile lists. Nothing is created for you:

- the profile is `--ios-profile FILE` (or `ONEAPP_IOS_PROFILE`, or `iosProfile` in `signing.json`), else the newest unexpired matching profile in `~/Library/MobileDevice/Provisioning Profiles` and Xcode's own folder (and `ONEAPP_IOS_PROFILES`);
- the identity is `--ios-identity NAME|SHA1` (or `ONEAPP_IOS_IDENTITY`, `iosIdentity`), else the first identity in the keychains the profile lists. Signing needs that keychain unlocked and the key's access list to allow `codesign`; a locked keychain makes `codesign` wait for a password nobody can type, so name an identity from an unlocked one.
- A development profile is used unless `--distribution` asks for an ad hoc or store one.

A wildcard bundle id in the profile (`com.example.*`) covers every app under that prefix.

## Development listener

A debug (or `--harness`) build listens on `127.0.0.1` with a token and writes `{"pid", "address", "token"}` to `Documents/oneapp-harness.json` inside the app's data folder. On the Simulator the folder is on the computer's disk and the port is the computer's own. On a device the port is on the device's loopback and Apple's tools offer no forwarding to it, so a device cannot be driven from the computer yet.
