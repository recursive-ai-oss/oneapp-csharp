# RecursiveAI.OneApp.Browser

Runs OneUI components in the browser as WebAssembly: each top-level component becomes a custom element, so a page loads it like any web component. The app is compiled to `browser-wasm`; each top-level component is registered as a custom element, and a small ES module that ships in the package (`oneui-browser.js`, no dependencies) applies the component model's change sets to the real DOM and sends DOM events back. Layout and painting are the browser's. The same components run natively through RecursiveAI.OneApp.

```csharp
// Program.cs of a Microsoft.NET.Sdk.WebAssembly app
BrowserApp.Define("oneui-todo", host => new TodoApp { Added = t => host.Emit("added", t) }, o => o
    .StringParam("heading", (c, v) => c.Heading = v));
```

```html
<oneui-todo heading="Groceries"></oneui-todo>
<script type="module">
  import { boot } from './oneui-browser.js';
  await boot();
</script>
```

The package's build targets serve `oneui-browser.js` as a static web asset (from `dotnet run`, `dotnet watch` and the published site; nothing to copy into your project); `dotnet publish -c Release` produces a static folder for any file server. Attributes map to component parameters through `ElementOptions`, components send events to the page with `ElementHost.Emit`, and `BrowserHost.Fetch` is the host interface for requests an app makes through its page. [docs/browser.md](https://github.com/recursive-ai-oss/oneapp-csharp/blob/main/docs/browser.md) has the API, the bridge protocol and how to host it.

Source and issues: <https://github.com/recursive-ai-oss/oneapp-csharp>. Licensed under MIT OR Apache-2.0.
