# Networking and storage

What an app can call over the network, and where it can keep data, natively and in the browser. The table was produced by running the same C# against one
test server, once natively (the JIT and NativeAOT builds) and once as `browser-wasm` in headless Chrome: `samples/NetProbe` and `samples/NetProbe.Browser`
share `NetProbe.cs`, `tools/web/net-server.mjs` is the server and `tools/web/run-netprobe.mjs` drives the page.

## What works where

| | Desktop (JIT or NativeAOT) | Browser (`browser-wasm`) |
|---|---|---|
| `HttpClient` GET and POST, JSON, request headers (`Authorization`, your own) | works | works; the browser's `fetch` does the work, so the server must answer the preflight and allow the headers (`Access-Control-Allow-Headers`) |
| A response header in code | all of them | only the ones the server lists in `Access-Control-Expose-Headers` (and the CORS-safelisted ones) |
| A 4xx or 5xx status | a response with `IsSuccessStatusCode == false` | the same |
| Cancelling with a `CancellationToken` or a timeout | works | works (`OperationCanceledException`) |
| A server-sent event stream: `SendAsync(request, HttpCompletionOption.ResponseHeadersRead)`, then read `ReadAsStreamAsync()` line by line | works; lines arrive as the server sends them | works; the same call, and the lines arrive as they are sent |
| `ClientWebSocket` text and binary messages, a normal close | works | works (the browser's `WebSocket`) |
| A server that sends no CORS headers | works | **fails** with `HttpRequestException` ("Failed to fetch"): the browser withholds the response. Nothing in the app can change it; the server (or a proxy on the page's own origin) has to send them |

**On Android** `http:` needs the app's permission: the system blocks cleartext traffic from target SDK 28, so a plain `http:` request fails with `Cleartext HTTP traffic to <host> not permitted` until the project sets `OneAppAndroidCleartext` (`true`, or a host list such as `10.0.2.2`; [mobile.md](mobile.md#project-properties)). `https:` needs nothing. A `Host` header that differs from the request address cannot be sent there: the system's HTTP stack sets it from the address, so `AppNetwork` clients throw an `HttpRequestException` naming the limit. Requests there are asynchronous only: the synchronous `HttpClient.Send` is not supported by the Android handler, so use `SendAsync`, `GetAsync` and the other async methods.

Both builds of the sample report the same lines for every row except the CORS one, and NativeAOT behaves like the JIT build. Rows about the browser's rules (preflight, exposed headers, CORS) are what the browser's `fetch` documents; the sample shows the preflighted POST and the blocked response, not each header case.

## `HttpClient` in code that runs everywhere

- **Reuse one `HttpClient`** for the life of the app; do not create one per request.
- **On a phone use `AppNetwork.CreateClient()`** (or `CreateHandler()` under your own client) instead of `new HttpClient()`: Android's C library has no OpenSSL, and a
  plain `https:` request there would end the process. Everywhere else it is an ordinary client. See [mobile.md](mobile.md#network-and-cryptography-on-android).
- **In the browser, a page that must send the host's credentials** (a login the page already has) uses `BrowserHost.Fetch`, not your own `HttpClient`, so the host decides how
  a request is authenticated: [browser.md](browser.md). `HttpClient` there is the browser's `fetch` and follows its same-origin and CORS rules.
- **Never block on a request on the UI thread.** `await` it.

## Server-sent events

Read the stream, not the body: `ResponseHeadersRead` hands you the response as soon as the headers arrive, and `ReadAsStreamAsync()` gives the lines as they come.
Lines starting `data: ` carry the payload, a blank line ends an event, and a `retry:` or `id:` line is yours to honour if you reconnect. The sample's `sse`
step is the smallest version. There is no automatic reconnect; loop with a delay when the stream ends.

## WebSockets

`ClientWebSocket` is the same type in both builds. Receive into a buffer you own, check `MessageType` and `EndOfMessage`, and close with `CloseAsync`. A browser cannot set
request headers on a WebSocket handshake, so send a token in the first message or in the address, not in `Options.SetRequestHeader`.

## Where to keep data

| What | Native | Browser |
|---|---|---|
| Preferences and small documents | `SettingsStore<T>` in a per-user file ([settings.md](settings.md)) | the same store over `LocalStorageSettingsStorage`: per origin, read synchronously, may be dropped in a private window |
| Tokens and passwords | `SetSecretAsync` / `GetSecretAsync` in the system's secret store ([shell.md](shell.md#secrets)) | there is none: keep a session in an `HttpOnly` cookie the server sets, not in the page |
| Files the person chooses | the file dialogs ([shell.md](shell.md)) | the page's file input |
| Larger or structured data | an OneLite database in the per-user data folder (`SettingsLocation.DataDirectory`, [data.md](data.md)), or a file there | the same OneLite code over the page's private file system (OPFS, [data.md](data.md)) for what stays on this browser; the server for what must follow the person |
