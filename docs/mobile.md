# Mobile

How a OneApp page behaves on a phone or tablet. Both mobile hosts share this part; platform sections follow.

## Touch

A finger drives the page the way a touch browser does. `OneApp.AppHost` turns the platform's touch events into DOM pointer events with `pointerType: "touch"`; the first finger acts, a second one cancels what the first began.

| Finger | Page sees |
|---|---|
| Press and release within 8 CSS px | `pointermove`, `pointerdown`, `pointerup`, then `click`; `:hover` and `:active` apply while it is down and end when it lifts |
| Move past 8 CSS px | `pointercancel`, then the box under the finger scrolls with it (scroll chains to the parent at the end, as wheel scrolling does) |
| Lift while moving | a fling: the speed of the last 100 ms (50 to 8000 CSS px/s) decays with a 325 ms time constant and stops at the end of the box |
| Touch during a fling | stops it, nothing else |
| Press on a `resize` handle (a text area's corner), within about 31 CSS px of it | the box follows the finger until it lifts; the page's pointer is not cancelled and nothing scrolls |

A fling draws frames only while it runs; an idle page stays at zero wakeups. The logic is `OneApp.Mobile.TouchGestures` and is tested without a window.

## Back

The system's back gesture or button reaches `AppWindow.BackHandler` first. If that is unset or returns false, an open dialog, menu or list box (`[aria-modal="true"]`, `[role=menu]`, `[role=listbox]`) gets Escape, which closes it for a keyboard user too. With none open, an app that has a router (`AppOptions.Router`, [navigation.md](navigation.md)) goes back one screen; otherwise, or at the bottom of its stack, the window closes, and closing the last main window ends the app.

## Safe area

On a phone the window reaches under the status bar, the display cut-out and the gesture bar, and the system tells the host how far each covers (Android's window insets, iOS's `safeAreaInsets`). What the page does with that is the `viewport-fit` of CSS Round Display 1, as in a mobile browser:

- **`auto`, the default.** The page is laid out inside the area the bars leave free: the layout viewport, `100vh`, `position: fixed` and the scroll area are that area, in CSS pixels, and the page's canvas colour (the `html` background, else the `body`'s) shows behind the bars. Pointer and touch positions, the caret and the edit menu follow it. `env(safe-area-inset-*)` is 0 there, which is what a browser answers too. Rotation, a multi-window split and the keyboard move the area, and the page gets the usual `resize`.
- **`cover`.** The page fills the whole window and draws under the bars. Ask for it with `<meta name="viewport" content="width=device-width, viewport-fit=cover">` in the document, or with `AppOptions.ViewportFit` / `AppWindowOptions.ViewportFit` (`ViewportFit.Cover`) for a component app, which has no head of its own; the tag wins when both are given. The page reads the insets with `env(safe-area-inset-top|right|bottom|left)` (and `safe-area-max-inset-*`), in CSS pixels, as in a mobile browser: `padding-top: env(safe-area-inset-top, 0px)`, as the template does. The host sets them when the page is created and again on every change (rotation, a cut-out, a split screen, a scale change), and only the elements that read `env()` are restyled, so focus, scroll positions and typed values stay. In `auto` they are 0, since the page already sits inside the bars. The keyboard is not reported through `keyboard-inset-*`: the page is laid out above it instead (see Soft keyboard).

Desktop windows have no insets and are laid out as before. The harness `click`, `touch` and `capture` verbs account for the offset, and a capture is the size of the window.

The launcher icon (`OneAppIcon`) should be a square PNG of at least 432 px; the template's is 512 px.

## Soft keyboard

When a text field takes focus the host asks the platform to show the keyboard; the page lays out in the part of the window above it and the focused field is scrolled into view. The keyboard's layout and action key follow the field's `inputmode`, `type` and `enterkeyhint`.

## Files and notifications

The system's own pickers and local notifications work on Android and iOS through the same calls a desktop app makes. The picker is the system's sheet (the document picker on Android, `UIDocumentPickerViewController` and the photo picker on iOS), and what it returns is a document that may have no path, so a phone has two ways to use a picked file:

| Want | Use | On a phone |
|---|---|---|
| Read or write the picked file in place | `Shell.PickFilesAsync`, `PickSaveFileAsync`, `PickFolderAsync`, which give `AppFile` items with `OpenRead()`, `OpenWrite()`, `List()`, `Name`, `Length`, `MimeType` | the document itself, no copy; dispose the item when done. Works the same on a desktop, where `Path` is set |
| A path | `Shell.OpenFilesAsync` | a copy in the app's cache folder (`oneapp-picked/…`, removed after a day); `OpenFolderAsync` and `SaveFileAsync` throw `ShellUnavailableException` that names the stream call, since a folder or a save target has no path to hand out |
| A page's `<input type=file>` | the page's own control, then `AppWindow.GetInputFiles(id)` | opens the same picker; `accept` becomes the picker's types (an `image/*` input opens the photo picker on iOS), `multiple` allows several, and `webkitdirectory` asks for a folder whose files all fill the input (copies, the folder's layout kept; `AppFile.RelativePath` and the form data carry `folder/sub/file` as `File.webkitRelativePath` does) |

Filters are `*.ext` patterns; the "All files" entry a desktop shows is dropped on a phone, which has no filter menu.

`Shell.NotifyAsync` posts a notification with a title, a body, a tap (`Clicked`) and `Buttons`; `NotificationActivated` and the callbacks run on the UI thread, also for a tap that started the app. The first call asks the person for permission (Android 13 and later, iOS); a refusal throws `NotificationPermissionException` (`Status` says denied or not yet asked). `CloseNotificationAsync(id)` removes one. Declare `<OneAppPermissionUsage Include="Notifications" />` in the project: it adds Android's `POST_NOTIFICATIONS` permission to the manifest, without which the system never shows the prompt.

`samples/Pickers` has a button for each call and a file input; its log shows names, sizes, types and the first bytes read back.

`FileDialogOptions.Persist` keeps the app's access to a picked item across restarts. Save `AppFile.PersistentAddress` (opaque text: the document's `content://` address on Android, a security-scoped bookmark on iOS; null when nothing was kept, and `PersistProblem` says why: `LimitReached` or `NotSupported`), and after a restart `AppShell.ReopenAsync(address)` gives the item back, with the same streams. It throws `PersistedAccessException` (OnePlatform's, with `Problem`: `Revoked` when the grant is gone, `NotFound` when the file is, `Invalid` for an address from another platform) and the app asks the user to pick again. `ForgetAsync(item)` or `ForgetAsync(address)` gives the access back; `ListPersistedAsync()` lists what Android still holds (Android caps an app's grants at a few hundred; iOS keeps no list, so it is empty there). On a desktop a path needs no grant: `ReopenAsync` throws `ShellUnavailableException` and the list is empty. `AppFile.Uri` names the item, for a list of recent files.

## Camera, position and "confirm it's you"

The same three calls work on a phone, a desktop where the system has the service, and (with `BrowserHost` for `AppShell`) in the browser. The types live in `OneApp.Device` (package `RecursiveAI.OneApp.Core`), so a component written once compiles for both.

| Call | Android and iOS | Desktop | Browser (`BrowserHost`) |
|---|---|---|---|
| `CaptureAsync(CaptureOptions?)` → `DeviceFile?` (`AppFile` natively) | the system camera screen: photo or video, front or back, optionally saved to the library; the file is deleted when you dispose it | a typed `DeviceUnavailableException` (pick a photo with `PickFilesAsync`) | a file input with `capture`: the camera screen on a phone, the file chooser on a desktop; call it from a click |
| `GetPositionAsync(GeolocationOptions?)` and `WatchPosition(onPosition, onError, options)` | `LocationManager`, `CLLocationManager` | macOS `CLLocationManager`; Linux GeoClue2; Windows throws `DeviceUnavailableException` | `navigator.geolocation` (`getCurrentPosition`, `watchPosition`), secure contexts only |
| `CanConfirmPresenceAsync()` and `ConfirmPresenceAsync(reason, options)` → `UserPresenceResult` | `BiometricPrompt` (fingerprint, face, optionally the screen lock), `LAContext` | macOS `LAContext` (Touch ID or the password); Linux and Windows `NotAvailable` | WebAuthn user verification by a platform authenticator, or `NotAvailable` |

The position has the Geolocation API's shape (`GeoPosition`: latitude, longitude, accuracy, altitude, heading, speed, timestamp; `GeolocationOptions`: `EnableHighAccuracy`, `Timeout`, `MaximumAge`). A refusal is a `GeolocationException` with `Code` `PermissionDenied`, `PositionUnavailable` or `Timeout`, the numbers `GeolocationPositionError` uses. A camera the user refused throws `DevicePermissionDeniedException`; a device without the service throws `DeviceUnavailableException` (a simulator has no camera). Confirming never reports a failed attempt: the system's prompt lets the user retry or cancel, and the app hears `Success`, `Cancelled`, `NotEnrolled`, `NotAvailable` or `LockedOut`.

A page's `<input type=file accept="image/*" capture>` (or `capture="user"` for the front camera, `accept="video/*"` for a clip) opens the camera on a phone, as HTML Media Capture says, and falls back to the picker on a device with no camera.

Declare what the app uses in the project: `<OneAppPermissionUsage Include="Camera" Description="…" />`, `Location` and `Biometrics` write Android's `CAMERA`, `ACCESS_FINE_LOCATION` with `ACCESS_COARSE_LOCATION`, and `USE_BIOMETRIC`, and iOS's `NSCameraUsageDescription`, `NSLocationWhenInUseUsageDescription` and `NSFaceIDUsageDescription`. The system asks the person the first time each is used.

`samples/Pickers` has a button for each, and `samples/Device.Browser` and `tools/web/run-device.mjs` do the same in the browser.

## Forms on a phone

A page's form controls behave as a phone user expects:

| Control | What a tap does |
|---|---|
| `<input type=text|email|tel|url|number|search|password>` | the soft keyboard with the layout `inputmode`, `type` and `enterkeyhint` ask for (a number pad for `type=number`, `@` and `.` keys for `email`) |
| `<input type=date|time|datetime-local|month|week>` | opens the system's date and time picker (`DatePickerDialog` and `TimePickerDialog` on Android, a `UIDatePicker` sheet on iOS); the whole field is the button, since a finger cannot aim at the desktop control's small segments. No keyboard appears. The chosen value lands in `value` (and a bound state property) as `1970-01-15`, `01:00` and so on |
| `<select>` | opens the system's option list (a dialog on Android, a sheet on iOS; `multiple` selects get check boxes, `optgroup` labels become headings and disabled options cannot be chosen); the choice reaches `value` and an `input` handler as the option's `value` |
| `<input type=color>` | the system's colour chooser (`UIColorPickerViewController` on iOS, a swatch with sliders on Android); `input` and `change` carry `#rrggbb` |
| `<input type=file>` | the photo library or document picker (`accept`, `capture` and `multiple` as above) |

**How a raw control is drawn.** A plain `<input>`, `<select>` or `<textarea>` that no style touches takes the platform's own look, as that platform's browser draws it: Chrome for Android on Android (date, time, month, week and datetime-local inputs are plain fields with a chevron that open the picker, text and number fields have thin borders), Safari's controls on iOS and the desktop browsers' look on a desktop. `AppOptions.FormTheme` (and `AppWindowOptions.FormTheme`) overrides the choice, and `samples/RawControls` shows one of every control. These are the browsers' unstyled controls, not the kit's: a page that wants the kit's look uses `Input`, `Textarea` and `NativeSelect` from `RecursiveAI.OneApp.Kit` (below), which are the same elements wearing shadcn/ui's tokens and so look the same on every platform.

These pickers are the system's own, so they look and behave as the phone's other apps do. The page tells them what the input says: its current value, `min`, `max` and, for `time`, `step` in minutes (60, 120, 300, 600, 900 or 1800 s; anything else gives one-minute steps). Choosing fires `input` and then `change`; backing out fires nothing and leaves the value. `month` and `week` have no system picker, so the day picker is shown and the month or the ISO week of the chosen day is kept. On a tablet the picker is a popover at the control. If a picker cannot be shown (a value the picker cannot take, such as a malformed `value`), the page's own popup opens instead, and desktops and the browser keep the page's own popups throughout. A field that should not open a picker is `readonly`.

The accessibility tree names every one of these controls by its label, states a date, time or colour field's value and offers it the press action, and gives the options of a closed `select` the select's bounds (a phone's accessibility service wants a box to put a tap or a focus ring in). The `query` harness verb reports a `select`'s `selectedIndex`.

`RecursiveAI.OneApp.Kit` fields are the phone-sized form controls: `Input` takes `Type="number"`, `"date"`, `"time"`, `"file"` and the rest, plus `inputmode` and `enterkeyhint` as plain attributes, and its text is 16 px below 768 px wide, as shadcn/ui's is (which also keeps a phone's browser from zooming in on focus). `NativeSelect` is the system's `<select>` in the kit's look. `samples/PhoneForms` has one control of each kind and prints each chosen value.

## Push notifications

`AppShell.RegisterForPushAsync` registers the phone and gives a token for the app's server; `PushTokenChanged`, `PushReceived` and `PushOpened` deliver refreshes, messages that arrive while the app runs, and the notification the user tapped (also the one that started the app). Setting `<OneAppPush>true</OneAppPush>` in the project makes the packager add what each phone needs: on iOS the `aps-environment` entitlement and the `remote-notification` background mode, on Android the receiver and its permissions. Android token registration needs the optional Firebase adapter; the browser has none yet. See [push.md](push.md); `samples/Push` logs every event.

## Android

The status bar's icon colour follows the page: `AppOptions.SystemBarStyle` is `Auto` by default (dark icons over a light colour at the top edge, light over a dark one, chosen again after each change to the page) and takes `LightContent` or `DarkContent` to fix it.

Touch hosts draw no scrollbars by default (`AppOptions.TouchScrollbars` and `AppWindowOptions.TouchScrollbars`, `Hidden` unless set to `Classic`); content scrolls by finger. A tap that hides the on-screen keyboard still lands on the element under the finger: the page keeps the keyboard-reduced layout until the finger lifts.

A OneApp app on Android is a NativeAOT shared library that the platform package's activity class (a `NativeActivity` subclass, `dev.oneplatform.OnePlatformActivity`) loads. The class carries the soft keyboard, clipboard, share and open-address hooks; the app's own code is all C#. The window is the activity's surface, drawn with Vulkan (or the CPU path when no GPU driver answers) only when something changes; an idle app wakes no threads.

### The app

The activity calls `Program.Main(string[] args)` on the app's own thread. The class must be static-reachable as `Program.Main`, or named with `<OneAppMain>Namespace.Program.Main</OneAppMain>`. `Main` creates the `AppHost` and calls `Run` as on a desktop; `AppOptions.Backend` stays `Auto`.

```
dotnet new oneapp -n Notes
cd Notes
dotnet oneapp package . --format apk --debug-key        # dist/Notes-1.0.0-android.apk, arm64-v8a (--abi arm64-v8a,x86_64 adds the emulator's)
dotnet oneapp package . --format aab --keystore release.p12   # the bundle a store takes
dotnet oneapp install . --android                       # build for the connected device and install it
dotnet oneapp run . --android                           # the same, then start it with the harness reachable from this computer
```

### Tools

`oneapp` finds the Android SDK from `--sdk`, `ANDROID_HOME`, `ANDROID_SDK_ROOT` or `~/Android/Sdk` and says what to install when a piece is missing: `build-tools` (aapt2, zipalign), a `platforms` folder (android.jar), `platform-tools` (adb) and an `ndk` (the linker for the NativeAOT library, Linux x86-64 host). Signing and the key store are managed code. The activity class comes with `RecursiveAI.OnePlatform`: prebuilt as `classes.dex` when the package has it, otherwise as Java source that needs a JDK (17 or newer, `JAVA_HOME` or on `PATH`) with the SDK's `d8`; the error says so when there is none.

### Project properties

| Property | Meaning |
|---|---|
| `OneAppId` | The package name (`org.example.notes`; no `-`). |
| `OneAppName`, `OneAppVersion`, `OneAppIcon` | Launcher label, version name, icon. A square PNG becomes the adaptive icon's foreground (inset to the part every launcher shows); `OneAppAndroidIconBackground` (`#RRGGBB`, default white) is its background. |
| `OneAppAndroidVersionCode` | Overrides the version code (default `major*10000 + minor*100 + patch`). |
| `OneAppAndroidTargetSdk` | Default 34. From 35 the system draws windows edge to edge; the host still lays the page out inside the safe area (see Safe area). Google Play asks for 35 or more. |
| `OneAppAndroidPermissions` | `;`-separated permissions the app asks for. Nothing else is requested; Debug builds add `INTERNET` for the harness. |
| `OneAppAndroidCleartext` | Plain `http:`. Android blocks it from target SDK 28 (`Cleartext HTTP traffic to ... not permitted`), so it is off unless asked for, in Debug and Release alike. `true` allows every host (`android:usesCleartextTraffic`); a `;`-separated list (`10.0.2.2;*.example.com`) writes a network security configuration that allows those hosts only (`*.` adds the subdomains) and leaves everything else blocked. Needs the `INTERNET` permission, like any request (see `OneAppAndroidInternet`). Do not lower the target SDK for this: it brings the system's "built for an older version" dialog on every launch. |
| `OneAppAndroidOrientation` | An `android:screenOrientation` value (default `unspecified`). |
| `OneAppPush` | `true` adds the push receiver, the `com.google.android.c2dm.permission.RECEIVE` and `POST_NOTIFICATIONS` permissions and the package visibility entry for Google Play services. |
| `OneAppMain` | The entry method for Android and iOS, `Namespace.Program.Main` (default `Program.Main`). `OneAppAndroidMain` still names the Android entry alone and wins there when set. |

### Signing

A Debug build or `--debug-key` is signed with a per-user key made on first use next to `signing.json` (`android-debug.p12`); devices and emulators accept it, stores do not. A release is signed with your own PKCS#12 key store: `--keystore FILE`, `ONEAPP_ANDROID_KEYSTORE`, `<OneAppAndroidKeystore>` or `"androidKeystore"` in `signing.json`, with the password in `ONEAPP_ANDROID_KEYSTORE_PASSWORD` or `"androidPassword"` (never a flag). APK Signature Scheme v2 is written in managed code. Convert a Java keystore with `keytool -importkeystore ... -deststoretype pkcs12`.

### Harness

`oneapp run --android` starts the Debug app with a listener on a device-local loopback port and a token, forwards it with `adb forward`, and writes the discovery file the other commands read, so `oneapp query`, `click`, `tap`, `swipe`, `type`, `press`, `wait`, `capture` (the picture comes back and is written on this computer) and `oneapp mcp` work as against a desktop app. Add `--serial S` when several devices are connected.

### Back and keyboard

The back gesture closes an open dialog, menu or list box and otherwise leaves the app (above). The soft keyboard shows when a text field takes focus, with the layout and action key the field's `inputmode`, `type` and `enterkeyhint` ask for (`email`, `tel`, `url`, `numeric`/`decimal`, `password`; `done`, `go`, `next`, `search`, `send`). The window is not resized (`adjustNothing`); the page lays out above the keyboard and the field stays in view. The system bars are shown and the page is laid out inside the safe area (`viewport-fit=auto`); with `viewport-fit=cover` it draws under them and reads the insets with `env()` (see Safe area). Shell services a phone does not have (tray, global hotkeys, file portals, screenshots, notifications) fail with `ShellUnavailableException`; `AppShell.OnPhone` says so up front.

## Network and cryptography on Android

An Android app is a NativeAOT library on the Linux runtime with Android's C library, which has no OpenSSL. The class library binds `System.Security.Cryptography` (hashes, `RandomNumberGenerator`, X.509) and TLS (`SslStream`, so `https:` through `HttpClient`) to OpenSSL on every Linux-family system, and with no library to load the first call does not throw: it **aborts the process** (`SIGABRT`, no managed exception, nothing in the app's own log). Checked on an API 35 emulator: an `https:` request through a plain `HttpClient`, `SHA256.HashData` and `RandomNumberGenerator.GetBytes` each end the app. Plain `http:` through a plain `HttpClient` works, and so do `Guid.NewGuid()` (the system's random source), `Random`, and `CryptographicOperations.FixedTimeEquals`. iOS uses Apple's own libraries, and none of this applies there.

What OneApp does about it:

- `https:` goes through the system's own HTTP stack (`OnePlatform.Network.PlatformHttp`, `HttpURLConnection` on the app's activity class), so pictures, CSS `url(...)`, frames, documents and `AppNetwork` clients reach `https:` servers, with the system's certificate checks. Only if the app runs on an activity class built without the network hooks (`AppNetwork.SecureConnections` is false) are those shown as missing, as a failed fetch is. `http:` loads where the app allows cleartext traffic (`OneAppAndroidCleartext`); Android blocks it otherwise. There is no scripting (`fetch`, `XMLHttpRequest` and WebSockets are not offered to pages), and a network `<video>` or `<audio>` source ends in the element's `network` error as everywhere.
- `AppOptions.SingleInstance` and hot reload do nothing on a phone; the system keeps one copy of an app, and a phone has no source tree to reload.
- PDFs the app saves (a window's PDF export) take their hashes and random bytes from the platform (`OnePlatform.Security.PlatformCrypto`) through OnePdf's `PdfCryptoProvider`, which OneApp sets when the app starts, so a document with embedded fonts saves. AES comes from the platform too, so a password-protected PDF (AES-128 and AES-256) saves and opens; signing and signature checks work there too, through the platform's RSA (PKCS#1 and PSS) and ECDSA P-256. Give the credential as bytes, never as an `X509Certificate2` (the runtime's X.509 classes end the process on Android): `PdfSigningCredential.FromPkcs8(certificateDer, privateKeyPkcs8)`. A signed file checks out with integrity, signature, key usage and times, and its chain is `PdfChainStatus.Unknown`, because a phone has no runtime trust store to ask. A P-384 or P-521 key is a `PdfCryptoUnavailableException`, and so is SHA-1 for a signature.
- The harness token comes from `Guid.NewGuid()`.

What your app should do:

- Make requests with `AppNetwork.CreateClient()` (or `AppNetwork.CreateHandler()` under your own `HttpClient`) instead of `new HttpClient()`. Where `AppNetwork.SecureConnections` is true (everywhere, on Android too when the app runs on the package's activity class) it is the ordinary client, with the platform's HTTP stack on Android; where it is false an `https:` request, and a redirect to one, throws an `HttpRequestException` at once, so the app can show "no connection" instead of disappearing. The app's manifest needs the `INTERNET` permission. A request over `http:` also needs `OneAppAndroidCleartext` (see the project properties); without it the system refuses with an `IOException` saying cleartext traffic is not permitted. A `Host` header (`DefaultRequestHeaders.Host` or one on the request) that names another authority than the address cannot be sent through the system's HTTP stack, which sets `Host` from the address: such a request throws an `HttpRequestException` that says so, instead of sending the address's host unnoticed. Address the server by the name you mean, or make it accept the address's authority.
- Do not call `SHA256`, `MD5`, `HMACSHA256`, `RandomNumberGenerator`, `X509Certificate2` or `System.Security.Cryptography.Aes` on Android. Use `OnePlatform.Security.PlatformCrypto` (hashes, HMAC, random bytes), which uses the system's providers there and the class library elsewhere. Secrets belong in `AppHost.Shell.SetSecretAsync` (the Android Keystore).

## iOS and iPadOS

An app built for `ios-arm64` (devices) or `iossimulator-arm64` (the Simulator) is a NativeAOT executable inside an app bundle. UIKit owns the main thread; the app's own `Main` runs on a thread of its own once the window exists, so the program needs a class `Program` with `static int Main(string[] args)` (top-level statements cannot be called). If `Program` is in a namespace, name the entry with `<OneAppMain>Namespace.Program.Main</OneAppMain>` (as the template does). Nothing but our code, the one* libraries, the runtime and Apple's frameworks ships. Building needs a Mac with Xcode; no .NET workload is installed (OnePlatform's build file adds the two identifiers to the compiler pack's list and writes the program entry; the compiler and runtime packs are ordinary packages).

`samples/Phone` is a small app laid out this way; `samples/Relay` runs on iOS too (`IosBundleId` and `OnePlatformMain` in its project).

### Commands

```
oneapp run <project> --ios [--simulator NAME|UDID | --device ID] [--no-harness] [-- app args]
oneapp install <project> --ios [--simulator NAME|UDID | --device ID] [--no-harness]
oneapp package <project> --format simulator-app|ipa [--device ID] [--harness] [--distribution] [--output DIR]
```

`run` builds, installs, starts the app and prints where its listener is; `--app <info file>` then drives it like any other OneApp app. The bundle takes its id from `OneAppId` (or `IosBundleId`), its name from `OneAppName`, its version from `OneAppVersion`, its icon from `OneAppIcon` (a PNG, scaled to the sizes iOS looks for) and its orientations from `IosOrientation` (`all`, `landscape`, `portrait`).

### Signing

The Simulator takes an ad-hoc signature. A device needs a provisioning profile for the bundle id that lists the device, and a code-signing identity whose certificate the profile lists. Nothing is created for you:

- the profile is `--ios-profile FILE` (or `ONEAPP_IOS_PROFILE`, or `iosProfile` in `signing.json`), else the newest unexpired matching profile in `~/Library/MobileDevice/Provisioning Profiles` and Xcode's own folder (and `ONEAPP_IOS_PROFILES`);
- the identity is `--ios-identity NAME|SHA1` (or `ONEAPP_IOS_IDENTITY`, `iosIdentity`), else the first identity in the keychains the profile lists. Signing needs that keychain unlocked and the key's access list to allow `codesign`; a locked keychain makes `codesign` wait for a password nobody can type, so name an identity from an unlocked one.
- A development profile is used unless `--distribution` asks for an ad hoc or store one.

A wildcard bundle id in the profile (`com.example.*`) covers every app under that prefix.

### Development listener

A debug (or `--harness`) build listens on `127.0.0.1` with a token and writes `{"pid", "address", "token"}` to `Documents/oneapp-harness.json` inside the app's data folder. On the Simulator the folder is on the computer's disk and the port is the computer's own. On a device the port is on the device's loopback and Apple's tools offer no forwarding to it, so the `oneapp` tool reaches it over USB (or a network pairing the multiplexer lists) through the USB multiplexer, `/var/run/usbmuxd`, so the address in the info file is `usbmux:UDID:PORT`; the listener stays on loopback.

### Real touch for tests

`tools/ios-drive` is an XCUITest runner that sends taps, drags, typing, rotation and Home/activate to a running app on the Simulator or a device (see its readme).
