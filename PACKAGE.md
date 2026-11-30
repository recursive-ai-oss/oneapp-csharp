# RecursiveAI.OneApp

Runs HTML and CSS pages as desktop apps. A page is laid out and painted by OneRender, drawn on the GPU (Vulkan) in a window from RecursiveAI.OnePlatform, and redrawn only when something changed: input, a timer the page asked for (a CSS transition, the text caret), or a resize. A window with nothing happening does no work.

- `AppHost` owns a window and a page: it feeds the window's pointer, wheel, key and text events to the page and presents damaged frames only.
- `PageCapture` renders the same page to PNG pixels, either through OneRender's own rasterizer or through the GPU path offscreen, so tools can compare them.
- NativeAOT- and trim-compatible. The only dependencies are .NET and Recursive AI packages.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>

Licensed under MIT OR Apache-2.0.
