using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using OneUI.Components;

namespace OneApp.Browser.Internal;

/// <summary>The functions the bridge module provides to .NET (<c>[JSImport]</c>).</summary>
[SupportedOSPlatform("browser")]
internal static partial class Interop
{
    private const string Module = "oneui-bridge";

    /// <summary>Calls <c>customElements.define</c> for a tag.</summary>
    [JSImport("define", Module)]
    internal static partial void Define(string tag, bool shadow, [JSMarshalAs<JSType.Array<JSType.String>>] string[] attributes);

    /// <summary>Applies one packed commit (see <see cref="ChangeEncoder"/>) to an element's DOM. The span is only valid during the call.</summary>
    [JSImport("apply", Module)]
    internal static partial void Apply(int host, [JSMarshalAs<JSType.MemoryView>] Span<byte> packed);

    /// <summary>The border box (x, y, width, height) of an element, as <c>getBoundingClientRect</c> gives it; an empty array when it has no box.</summary>
    [JSImport("queryRect", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] QueryRect(int host, int node);

    /// <summary>The viewport's width and height.</summary>
    [JSImport("queryViewport", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] QueryViewport(int host);

    /// <summary>The scroll left and top, scroll width and height and client width and height of an element; empty when it has no box.</summary>
    [JSImport("queryScroll", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] QueryScroll(int host, int node);

    /// <summary>The ids of the elements inside a node that Tab reaches, in order.</summary>
    [JSImport("queryTabbable", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] QueryTabbable(int host, int node);

    /// <summary>The id of the element that has focus in the element's tree, or 0.</summary>
    [JSImport("queryActive", Module)]
    internal static partial int QueryActive(int host);

    /// <summary>Whether a node is another node or inside it.</summary>
    [JSImport("queryContains", Module)]
    internal static partial bool QueryContains(int host, int ancestor, int node);

    /// <summary>The dialog, popover and fullscreen state of an element as eight texts (see the bridge), or none when the node is unknown.</summary>
    [JSImport("queryElementState", Module)]
    internal static partial string[] QueryElementState(int host, int node);

    /// <summary>Whether an element or an ancestor has the <c>inert</c> attribute.</summary>
    [JSImport("queryInert", Module)]
    internal static partial bool QueryInert(int host, int node);

    /// <summary>Replays a canvas frame (JSON, see <c>CanvasJson</c>) on the element's 2D context.</summary>
    [JSImport("canvasFrame", Module)]
    internal static partial void CanvasFrame(int host, int node, int width, int height, bool reset, string commandsJson, bool alpha, string colorSpace, bool willReadFrequently, bool desynchronized);

    /// <summary>Measures text with the element's 2D context; twelve numbers in the order of <c>TextMetrics</c>, or none when the node is no canvas.</summary>
    [JSImport("canvasMeasure", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] CanvasMeasure(int host, int node, string text, string font, string align, string baseline, string direction, string letterSpacing, string wordSpacing, string fontKerning, string textRendering, string fontStretch, string fontVariantCaps, string lang);

    /// <summary>The canvas's bitmap as a <c>data:</c> URL; empty when the node is no canvas. The quality is NaN when the page gave none.</summary>
    [JSImport("canvasDataUrl", Module)]
    internal static partial string CanvasDataUrl(int host, int node, string type, double quality);

    /// <summary>The canvas's bitmap encoded, as <c>type|base64</c>, or empty for no image.</summary>
    [JSImport("canvasBlob", Module)]
    internal static partial Task<string> CanvasBlob(int host, int node, string type, double quality);

    /// <summary>Reads RGBA pixels of a canvas element, 4 bytes per pixel.</summary>
    [JSImport("canvasPixels", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial byte[] CanvasPixels(int host, int node, int x, int y, int width, int height);

    /// <summary>Reads an <c>audio</c> or <c>video</c> element's state as fourteen numbers (the order of <c>MediaState</c>), or none when the node is no media element.</summary>
    [JSImport("mediaState", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] MediaState(int host, int node);

    /// <summary>The address a media element plays (<c>currentSrc</c>), or empty.</summary>
    [JSImport("mediaSource", Module)]
    internal static partial string MediaSource(int host, int node);

    /// <summary>The browser's answer to <c>canPlayType</c> for a media element: <c>probably</c>, <c>maybe</c> or empty.</summary>
    [JSImport("mediaCanPlay", Module)]
    internal static partial string MediaCanPlay(int host, int node, string type);

    /// <summary>Runs a media command (the number of <c>MediaCommand</c>) on an element.</summary>
    [JSImport("mediaControl", Module)]
    internal static partial bool MediaControl(int host, int node, int command, double value);

    /// <summary>Calls <c>setTimeout</c>; the bridge calls <see cref="Exports.Fire"/> with <paramref name="timer"/> when it expires.</summary>
    [JSImport("startTimer", Module)]
    internal static partial void StartTimer(int timer, int milliseconds);

    /// <summary>Mounts every element's component again in place, so the running components are made from the changed code.</summary>
    [JSImport("reloadPage", Module)]
    internal static partial void ReloadPage();

    /// <summary>Calls <c>clearTimeout</c> for a timer that was started and has not fired.</summary>
    [JSImport("stopTimer", Module)]
    internal static partial void StopTimer(int timer);

    /// <summary>The DOM node a host knows by id, or null.</summary>
    [JSImport("nodeOf", Module)]
    internal static partial JSObject? NodeOf(int host, int node);

    /// <summary>The custom element of a host, or null once it was unmounted.</summary>
    [JSImport("hostElement", Module)]
    internal static partial JSObject? HostElement(int host);

    /// <summary>The element's shadow root, or the element itself without one; null once it was unmounted.</summary>
    [JSImport("hostRoot", Module)]
    internal static partial JSObject? HostRoot(int host);

    /// <summary>Whether the element is the page's fullscreen element or holds or is inside it.</summary>
    [JSImport("isFullscreen", Module)]
    internal static partial bool IsFullscreen(int host);

    /// <summary>Enters or leaves fullscreen with the element; the promise rejects as the Fullscreen API's does.</summary>
    [JSImport("setFullscreen", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Void>>]
    internal static partial Task SetFullscreen(int host, bool on);

    /// <summary>Whether a host still knows a node id (false once the node was removed).</summary>
    [JSImport("hasNode", Module)]
    internal static partial bool HasNode(int host, int node);

    /// <summary>The bytes of a file a user dropped, by the handle the drop event carried; empty once the bridge let it go.</summary>
    [JSImport("takeFile", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial byte[] TakeFile(int handle);

    /// <summary>One position request (<c>getCurrentPosition</c>), answered as text: a fix, or an error. A negative timeout waits without limit.</summary>
    [JSImport("geoCurrent", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> GeoCurrent(bool highAccuracy, double timeoutMs, double maximumAgeMs);

    /// <summary>Starts <c>watchPosition</c>; the callback gets each fix or error as text. Returns the id for <see cref="GeoClear"/>, 0 when the page has no geolocation.</summary>
    [JSImport("geoWatch", Module)]
    internal static partial int GeoWatch(bool highAccuracy, double maximumAgeMs, [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> callback);

    /// <summary>Stops a watch.</summary>
    [JSImport("geoClear", Module)]
    internal static partial void GeoClear(int id);

    /// <summary>Opens the camera as a file input with <c>capture</c> does; the answer is empty when the person backed out, else the capture's id, name, type and size.</summary>
    [JSImport("captureFile", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> CaptureFile(bool video, bool front);

    /// <summary>The bytes of a capture, once.</summary>
    [JSImport("takeCapture", Module)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial byte[] TakeCapture(int id);

    /// <summary>Hands one file's bytes to the bridge for the next <see cref="ShareStaged"/>.</summary>
    [JSImport("shareStage", Module)]
    internal static partial void ShareStage(bool first, string name, string type, [JSMarshalAs<JSType.MemoryView>] Span<byte> data);

    /// <summary>Calls <c>navigator.share</c> with the staged files: <c>ok</c>, <c>cancelled</c> or <c>na:</c> and a reason.</summary>
    [JSImport("shareStaged", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> ShareStaged(string title, string text, string url);

    /// <summary>Whether the browser can verify the user: <c>success</c> or <c>unavailable</c>.</summary>
    [JSImport("presenceAvailable", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> PresenceAvailable();

    /// <summary>Asks the browser to verify the user: <c>success</c>, <c>cancelled</c> or <c>unavailable</c>.</summary>
    [JSImport("presenceConfirm", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    internal static partial Task<string> PresenceConfirm(string reason, string title);

    /// <summary>Opens the browser's print dialog for the page (<c>window.print()</c>).</summary>
    [JSImport("printPage", Module)]
    internal static partial void PrintPage();

    /// <summary>The browser's device pixel ratio: the display's scale times the page zoom the person chose.</summary>
    [JSImport("devicePixelRatio", Module)]
    internal static partial double DevicePixelRatio();

    /// <summary>Dispatches a <c>CustomEvent</c> on an element.</summary>
    [JSImport("emit", Module)]
    internal static partial void Emit(int host, string type, string? detail);

    /// <summary>Dispatches a <c>CustomEvent</c> whose detail is parsed from JSON.</summary>
    [JSImport("emitJson", Module)]
    internal static partial void EmitJson(int host, string type, string detailJson);

    /// <summary>The id the router stored in the current history entry (0 when none), a space, then the page address as path and query, e.g. <c>3 /deployments/4?tab=logs</c>.</summary>
    [JSImport("historyLocation", Module)]
    internal static partial string HistoryLocation();

    /// <summary><c>history.pushState</c> with the router's entry id and the address to show.</summary>
    [JSImport("historyPush", Module)]
    internal static partial void HistoryPush(int id, string url);

    /// <summary><c>history.replaceState</c> with the router's entry id and the address to show.</summary>
    [JSImport("historyReplace", Module)]
    internal static partial void HistoryReplace(int id, string url);

    /// <summary><c>history.go</c>: the browser answers with a <c>popstate</c> event, which comes back through <see cref="Exports.HistoryPopped"/>.</summary>
    [JSImport("historyGo", Module)]
    internal static partial void HistoryGo(int delta);

    /// <summary>Starts or stops listening for <c>popstate</c>.</summary>
    [JSImport("historyListen", Module)]
    internal static partial void HistoryListen(bool on);

    /// <summary>Sets <c>document.title</c>.</summary>
    [JSImport("setTitle", Module)]
    internal static partial void SetTitle(string title);

    /// <summary>Reads <c>localStorage</c>; null when the key is absent. Throws when the storage is unavailable (blocked by the browser).</summary>
    [JSImport("storageGet", Module)]
    internal static partial string? StorageGet(string key);

    /// <summary>Writes <c>localStorage</c>; throws when the quota is exceeded or the storage is blocked.</summary>
    [JSImport("storageSet", Module)]
    internal static partial void StorageSet(string key, string value);
}

/// <summary>The functions .NET provides to the bridge module (<c>[JSExport]</c>). Every call arrives on the UI thread.</summary>
[SupportedOSPlatform("browser")]
internal static partial class Exports
{
    /// <summary>Creates the component and context for a new element. The element is not mounted yet.</summary>
    [JSExport]
    internal static void Create(string tag, int host) => Registry.Create(tag, host);

    /// <summary>Sets a parameter from an attribute or property (a <see langword="null"/> value means removed).</summary>
    [JSExport]
    internal static void SetParam(int host, string name, string? value) => Registry.Get(host).SetParam(name, value);

    /// <summary>Mounts the element's component; its first commit is applied before this returns.</summary>
    [JSExport]
    internal static void Mount(int host)
    {
        Instance i = Registry.Get(host);
        if (!i.Mounted)
        {
            i.Mounted = true;
            i.Context.Mount(i.Component);
        }
    }

    /// <summary>Unmounts the element's component (its removals are applied before this returns).</summary>
    [JSExport]
    internal static void Unmount(int host)
    {
        Instance i = Registry.Get(host);
        if (i.Mounted)
        {
            i.Mounted = false;
            i.Context.Unmount(i.Component);
        }
    }

    /// <summary>Runs a timer the bridge started with <c>setTimeout</c>.</summary>
    [JSExport]
    internal static void Fire(int timer) => BrowserScheduler.Fire(timer);

    /// <summary>The browser went to another history entry (back, forward, a jump); the address and the entry id the router stored are passed on.</summary>
    [JSExport]
    internal static void HistoryPopped(int id, string url) => BrowserRouter.Popped(id, url);

    /// <summary>Forgets an element for good. It must be unmounted first.</summary>
    [JSExport]
    internal static void Destroy(int host) => Registry.Destroy(host);

    /// <summary>
    /// Delivers a DOM event to the listeners registered on <paramref name="node"/>. The payload is the same for every type; the class
    /// that <see cref="DomEvents.PayloadOf"/> names for the type reads the fields it needs. Returns bit 0 when a handler stopped
    /// propagation and bit 1 when one cancelled the default action; the bridge applies both to the real event.
    /// </summary>
    [JSExport]
    internal static int Dispatch(
        int host, int node, int target, string type, int modifiers, int button, double x, double y, double dx, double dy,
        string key, string code, int flags, string value, int related)
    {
        Instance i = Registry.Get(host);
        EventModifiers mods = (EventModifiers)(modifiers & 15);
        Type? payload = DomEvents.PayloadOf(type);
        DomEvent e;
        if (payload == typeof(MouseEvent))
        {
            e = new MouseEvent(type) { Target = target, Button = button, ClientX = x, ClientY = y, DeltaX = dx, DeltaY = dy, Modifiers = mods };
        }
        else if (payload == typeof(KeyboardEvent))
        {
            e = new KeyboardEvent(type) { Target = target, Key = key, Code = code, Repeat = (flags & 1) != 0, Modifiers = mods };
        }
        else if (payload == typeof(InputEvent))
        {
            e = new InputEvent(type) { Target = target, Value = value, Checked = (flags & 2) != 0 };
        }
        else if (payload == typeof(FocusEvent))
        {
            e = new FocusEvent(type) { Target = target, RelatedTarget = related };
        }
        else
        {
            e = new DomEvent(type) { Target = target };
        }

        i.Context.Dispatch(node, e);
        return (e.PropagationStopped ? 1 : 0) | (e.DefaultPrevented ? 2 : 0);
    }

    /// <summary>
    /// Delivers a DOM event with every field the real event has: <paramref name="detail"/> is one JSON object (see <c>RichEvents</c>). A
    /// malformed or oversized detail is dropped with a diagnostic and answers as if nothing handled the event. The answer is a JSON object
    /// whose <c>f</c> has bit 0 for stopped propagation and bit 1 for a cancelled default action; copy, cut and drag events add the data
    /// and effects a handler set.
    /// </summary>
    [JSExport]
    internal static string DispatchRich(int host, int node, int target, string type, int modifiers, string detail)
    {
        Instance i = Registry.Get(host);
        RichEvents.FileSource ??= Interop.TakeFile;
        DomEvent? e = RichEvents.Build(type, target, modifiers, detail);
        if (e is null)
        {
            Console.Error.WriteLine("OneApp.Browser: dropped a malformed '" + type + "' event from the bridge.");
            return "{\"f\":0}";
        }

        i.Context.Dispatch(node, e);
        return RichEvents.Answer(e);
    }
}
