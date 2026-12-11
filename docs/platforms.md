# Platforms

OneApp apps run natively on Windows, macOS, Linux, iOS and Android, and in the browser as WebAssembly custom elements. Native apps are NativeAOT- and trim-compatible. `AppHost` with HTML pages is native only.

| Platform | Window and drawing | Desktop services | Accessibility | Packaging |
|---|---|---|---|---|
| Linux | Wayland (server-side decorations, layer-shell overlays) and X11; Vulkan | tray, notifications, file dialogs, global hotkeys, screenshots and single instance through the desktop portals and the session bus | AT-SPI | `.deb`, AppImage, desktop entry |
| macOS (Apple silicon) | Cocoa; Metal | menu bar, status item, notifications, file dialogs, single instance | NSAccessibility | `.app` bundle, `.dmg` |
| Windows | Win32; Vulkan where the driver has it, otherwise OneRender's CPU rasterizer shown through GDI | menu bar, tray icon, notifications, file dialogs, global hotkeys, screenshots, single instance | UI Automation | `.msix` (signed with your certificate, a store thumbprint or Microsoft's cloud signing; `oneapp install` adds a Start-menu entry) |
| iOS and iPadOS | UIKit; Metal | touch, soft keyboard, safe-area insets, status bar style, open URL, share | UIAccessibility (VoiceOver) | `.ipa`, Simulator app |
| Android | `NativeActivity`; Vulkan, or the CPU rasterizer | touch, soft keyboard, back gesture, system bars, open URL, share | accessibility node provider (TalkBack) | `.apk`, `.aab` |
| Browser | Components only, in `RecursiveAI.OneApp.Browser`: custom elements on `browser-wasm`, drawn by the browser | | the browser's | static folder |

[mobile.md](mobile.md) covers the phone and tablet hosts, [browser.md](browser.md) the browser, [packaging.md](packaging.md) the formats and [shell.md](shell.md) the desktop services.
