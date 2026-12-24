# Navigation

A `Router` keeps the app's back stack: which screen is showing, the screens behind it, and the ones you went back from. It lives in
`RecursiveAI.OneApp.Core`, which has no window or browser code, so the same router runs natively, on a phone and in `browser-wasm`, and a test can
drive it with no window at all. `RecursiveAI.OneApp` and `RecursiveAI.OneApp.Browser` both reference it.

```csharp
using OneApp.Navigation;

var routes = new RouteTable()
    .Add("overview", "/")
    .Add("detail", "/deployments/{id}")      // {id}: one segment
    .Add("docs", "/docs/{*path}");           // {*path}: the rest of the path

var router = new Router(routes);              // starts on "/"
router.Push(router.Url("detail", ("id", "42")));   // /deployments/42
router.Back();                                // true; false when there is nothing behind
```

## Moving

| Call | What it does |
|---|---|
| `Push(url)` | Opens a screen on top of the current one. Back returns to the current one. |
| `Replace(url)` | Swaps the current entry; nothing is added to the stack. |
| `Reset(url)` | Clears the stack and starts again from `url`. Use it for tabs and sections, which are not "behind" one another. |
| `Back()`, `Forward()` | One step along the stack. `CanGoBack` and `CanGoForward` say whether there is one. |
| `GoTo(id)` | Jumps to an entry from `Stack` or `ForwardEntries` by its `Id`. |
| `Open(link)` | Takes an address from outside (an `https:` or app-scheme link, or a path), checks it and pushes it. Of an `https:` or `http:` link only the path and query are used: the server's name is not checked, so an app that hands `Open` web links checks their host first. A malformed link returns false and changes nothing; a well-formed path no route matches is pushed with an empty `Name`, like any other URL. |

A URL no route matches is still a move: the entry's `Name` is empty, so the app can show a "not found" screen, and an address typed in the browser or a link from outside lands on it the same way. The calls return false, and leave the stack alone, when the `Guard` refuses it or, for `Push`, the URL is already current. A malformed URL throws `ArgumentException` (`Open` checks it first and returns false). A URL is a path with an optional query (`/deployments/42?tab=logs`); `RouteEntry` gives `Id`, `Name`, `Path`, `Url`, `Title`, `Param(name)`, `TryGetInt(name, out n)` and `Query(name)`. When a query name repeats, `Url` keeps every value and `Query(name)` gives the last. `Guard` is a `Func<NavigationRequest, bool>`: return false to refuse, for example to keep a signed-out person on the sign-in
screen. Parameters come from untrusted places (links, the address bar), so a route that needs a number should use `TryGetInt` and show "not found" when it
is not one.

`Navigated` fires after every change with the kind (`Initial`, `Push`, `Replace`, `Reset`, `Back`, `Forward`), the new entry and the previous one, and `TitleChanged` after
`SetTitle(title)`, which the browser host copies to the tab's title.

## Showing screens

Keep the screen components in step with `Router.Entries`: the stack plus the forward entries, each with a stable `Id`. Render one component per
entry and show only the current one, and a screen keeps its state (what was typed, where it was scrolled) while you are in another one. The Relay
sample does exactly that in `samples/Relay/RelayApp.html`; render only `Current` if you would rather rebuild screens on return.

A screen change should be easy to follow without seeing it. Move focus to the new screen's heading and announce it politely: Relay gives the
heading `tabindex="-1"`, focuses it on `Navigated`, and sets a live region to the title ([accessibility.md](accessibility.md)).

## The system's ways back

Set `AppOptions.Router` (or `AppHost.Router`) and the host connects the router to every way back:

- the phone's back button or swipe, after an open dialog, menu or list box has taken it first ([mobile.md](mobile.md));
- the mouse's Back and Forward buttons, Alt+Left and Alt+Right (Windows, Linux), and Command+[ and Command+] (macOS). The page does not see a mouse
  back button the router consumed;
- links that open the app (`AppHost.UrlOpened`, see [links.md](links.md)), which go to `Router.Open`. Web links that Android delivers are the exception: they raise `UrlOpened` only, so check the host and pass them to `Router.Open` yourself.

At the bottom of the stack the system's back does what it did before there was a router: the window closes, and closing the last main window ends the app. The mouse buttons and Alt+Left do nothing there.
`AppWindow.BackHandler` still gets the gesture first.

## In the browser

On the browser path the stack follows the browser's history, so the back button, a reload and a pasted address all work:

```csharp
IDisposable history = BrowserRouter.Attach(router, basePath: "/");   // call once, on the UI thread
```

Each `Push` becomes `history.pushState`, `Replace` a `replaceState`, and the browser's Back and Forward (`popstate`) move the router. A page opened on
`/deployments/42` starts the router there; an address no route matches stays in the address bar and shows the app's not-found screen. `basePath` is
where the app lives on the site. `Router.SetTitle` sets `document.title`. It is opt-in, so an embedded component does not take over the page's
address.

The site must answer every route's path with the app's page, or a reload on `/deployments/42` is a 404. Serve the same HTML for unknown paths (a
single-page-app fallback; `tools/web/cdp.mjs` has one for tests). Relay's `app.html` is the addressable page, with `history="/"` on the element.

## Testing

Drive it from the harness with the `route` verb ([harness.md](harness.md)): `route` alone reports the current entry, `stack`, `forward` and
`canGoBack`; `push`, `replace`, `reset`, `back`, `forward` and `goto` move it, and `system_back` sends the system's gesture so a dialog closes first.
`samples/Relay` tests (`NavigationTests`) show a headless drive of list, detail, back, forward, Alt+Left, the mouse buttons and a deep link.
