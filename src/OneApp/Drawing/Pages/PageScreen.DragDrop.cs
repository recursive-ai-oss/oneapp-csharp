using System.Text;
using OneApp.Components;
using OneRender.Interaction;
using OnePlatform;
using RecursiveAI.OneHtml.Mutation;
using U = OneUI.Components;

namespace OneApp.Rendering;

// Drag and drop with other programs. Into the page: a drag from another program is handed to the engine as an external drag (HTML's "Drag and
// drop" section: dragenter, dragover, dragleave and drop at the elements under the pointer, text dropped into a text control inserted by default),
// carrying what the drag holds as a data transfer with real files; the page's answer is what the system is told. Out of the page: a drag the
// page began (dragstart) that goes past the window's edge becomes the system's drag, carrying what the dragstart handlers put in the data transfer.
internal sealed partial class PageScreen
{
    // What a drag from another program is, from the moment it enters the window until it drops or leaves.
    private sealed class Incoming
    {
        public required DragOffer Offer { get; init; }

        public DataTransfer Data { get; set; } = new();

        // Reading what the drag holds; the engine's drag begins when it has finished, so the page sees the data's formats from its first event.
        public Task Loading = Task.CompletedTask;

        public bool Began, Dropping, Failed;

        // Where the pointer last was, in device pixels, and the keys held.
        public float X, Y;

        public OneRender.Interaction.KeyModifiers Modifiers;

        public DragActions Operation;

        public readonly List<string> Paths = [];
    }

    private Incoming? _incoming;

    // The data transfer a dragstart left behind, which an operating-system drag out of the window carries.
    private (List<(string Type, string Data)> Items, string Allowed)? _dragOut;

    private bool _osDragRunning;

    /// <summary>Starts the system's drag with what the app's page put in the drag: the data and the actions a target may choose. Set by the window.</summary>
    internal Func<DragData, DragActions, Task<DragActions>>? StartSystemDrag { get; set; }

    /// <summary>Whether the app listens for dropped files, so the window takes a file drop anywhere the page does not refuse it.</summary>
    internal bool WantsFiles { get; set; }

    /// <summary>The paths of the files a drop carried that the page did not handle; raised after the drop has run through the page.</summary>
    internal Action<IReadOnlyList<string>>? FilesDropped { get; set; }

    // ---- into the page --------------------------------------------------------------------------------------------------------------------

    /// <summary>A drag from another program is over the window. Returns the action the page would take; <see cref="DragActions.None"/> refuses it.</summary>
    internal DragActions DragOver(DragOffer offer, float x, float y, OneRender.Interaction.KeyModifiers modifiers)
    {
        if (Interactive is not { } p || offer.IsEnded)
        {
            return DragActions.None;
        }

        if (_incoming is null || !ReferenceEquals(_incoming.Offer, offer))
        {
            var fresh = new Incoming { Offer = offer };
            fresh.Data.EffectAllowed = EffectName(offer.AllowedActions);
            _incoming = fresh;
            Track(fresh, x, y, modifiers);
            // Often finished by the time this returns (the sources read at once); the engine's drag begins there.
            fresh.Loading = LoadThenBegin(fresh);
            return fresh.Operation;
        }

        var drag = _incoming;
        Track(drag, x, y, modifiers);
        if (drag.Began && !drag.Dropping)
        {
            Outcome(p, Outside(() => p.MoveExternalDrag(PointerAt(drag))));
            Answer(p, drag);
        }

        return drag.Operation;
    }

    /// <summary>The drag left the window or was cancelled: <c>dragleave</c> at the element it was over.</summary>
    internal void DragLeft(DragOffer offer)
    {
        if (_incoming is not { } drag || !ReferenceEquals(drag.Offer, offer) || drag.Dropping)
        {
            return;
        }

        _incoming = null;
        if (Interactive is { } p && drag.Began && p.IsExternalDrag)
        {
            Outcome(p, Outside(() => p.CancelDrag()));
        }
    }

    /// <summary>The user released a drag over the window. Reads what it carries, runs <c>drop</c> through the page and tells the system what happened.</summary>
    internal async Task DropAsync(DragOffer offer, float x, float y, OneRender.Interaction.KeyModifiers modifiers)
    {
        if (Interactive is not { } p)
        {
            offer.Finish(DragActions.None);
            return;
        }

        var seen = _incoming is not null && ReferenceEquals(_incoming.Offer, offer);
        if (!seen)
        {
            var fresh = new Incoming { Offer = offer };
            fresh.Data.EffectAllowed = EffectName(offer.AllowedActions);
            _incoming = fresh;
            Track(fresh, x, y, modifiers);
            fresh.Loading = LoadThenBegin(fresh);
        }

        var drag = _incoming!;
        drag.Dropping = true;
        // The drop event of some systems (Wayland's) carries no position: the drag was over the spot of its last move when the user let go.
        try
        {
            await drag.Loading.ConfigureAwait(true);
            if (drag.Failed)
            {
                // A source that gives its data only at the drop: read it now. The page saw a stand-in entry until here, so its drag starts again.
                await Retry(p, drag).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OperationCanceledException or DragDropUnavailableException)
        {
            // A source that went away or sent something unreadable: the drop carries what was read.
        }

        var performed = DragActions.None;
        if (Interactive is { } page && ReferenceEquals(page, p) && !offer.IsEnded)
        {
            if (!drag.Began)
            {
                Begin(p, drag);
            }

            var handled = false;
            if (p.IsExternalDrag)
            {
                var effect = "none";
                Outcome(p, Outside(() => p.DropExternalDrag(PointerAt(drag), out effect)));
                handled = effect != "none";
                if (handled)
                {
                    performed = Allowed(effect, offer.AllowedActions);
                }
            }

            if (!handled && WantsFiles && drag.Paths.Count > 0 && FilesDropped is { } raise)
            {
                performed = (offer.AllowedActions & DragActions.Copy) != 0 ? DragActions.Copy : offer.AllowedActions;
                raise(drag.Paths);
            }
        }

        _incoming = null;
        if (!offer.IsEnded)
        {
            offer.Finish(performed);
        }

        if (Interactive is not null)
        {
            Apply(InputOutcome.None);
        }
    }

    private static void Track(Incoming drag, float x, float y, OneRender.Interaction.KeyModifiers modifiers)
    {
        drag.X = x;
        drag.Y = y;
        drag.Modifiers = modifiers;
    }

    private PointerInput PointerAt(Incoming drag) =>
        new() { Action = PointerAction.Move, X = drag.X / _scale, Y = drag.Y / _scale, Modifiers = drag.Modifiers, Time = _now, PointerType = "mouse" };

    // Runs an engine call that raises drag events with the component host told they belong to a drag from another program.
    private InputOutcome Outside(Func<InputOutcome> call)
    {
        if (_components is null)
        {
            return call();
        }

        _components.OutsideDrag = true;
        try
        {
            return call();
        }
        finally
        {
            _components.OutsideDrag = false;
        }
    }

    private void Outcome(InteractivePage p, InputOutcome outcome)
    {
        if (ReferenceEquals(Interactive, p))
        {
            Apply(outcome);
        }
    }

    // Reads what the drag holds, then starts the engine's drag over the page at the pointer's last position.
    private async Task LoadThenBegin(Incoming drag)
    {
        try
        {
            await Fill(drag).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OperationCanceledException or DragDropUnavailableException)
        {
            // Some systems hand the data over only at the drop. The page is told of files by a stand-in entry; the drop reads again.
            drag.Failed = true;
            drag.Data.ClearData("text/plain");
            drag.Data.AddFile(new DataTransferFile("", "", 0));
        }

        if (!ReferenceEquals(_incoming, drag) || drag.Dropping || Interactive is not { } p || drag.Offer.IsEnded)
        {
            return;
        }

        Begin(p, drag);
        Apply(InputOutcome.None);
    }

    private async Task Retry(InteractivePage p, Incoming drag)
    {
        var again = new Incoming { Offer = drag.Offer };
        again.Data.EffectAllowed = drag.Data.EffectAllowed;
        await Fill(again).ConfigureAwait(true);
        if (drag.Began && p.IsExternalDrag)
        {
            Outcome(p, Outside(() => p.CancelDrag()));
        }

        drag.Began = false;
        drag.Failed = false;
        drag.Data = again.Data;
        drag.Paths.Clear();
        drag.Paths.AddRange(again.Paths);
    }

    private void Begin(InteractivePage p, Incoming drag)
    {
        drag.Began = true;
        if (p.IsDragging)
        {
            return;
        }

        Outcome(p, Outside(() => p.BeginExternalDrag(drag.Data, PointerAt(drag))));
        Answer(p, drag);
    }

    // What the page chose, as the system's action: the engine's drop effect, one the source allows.
    private void Answer(InteractivePage p, Incoming drag)
    {
        drag.Operation = p.IsExternalDrag ? Allowed(p.DragOperation, drag.Offer.AllowedActions) : DragActions.None;
        if (drag.Operation == DragActions.None && p.IsExternalDrag && WantsFiles && drag.Offer.HasFiles && (drag.Offer.AllowedActions & DragActions.Copy) != 0)
        {
            // Nothing in the page took it. An app that listens for dropped files takes them anywhere the page did not refuse.
            drag.Operation = DragActions.Copy;
        }

        if (!drag.Offer.IsEnded)
        {
            drag.Offer.Accept(drag.Operation);
        }
    }

    // dropEffect is one operation, and only one the source allows counts.
    private static DragActions Allowed(string effect, DragActions allowed)
    {
        var action = effect switch { "copy" => DragActions.Copy, "move" => DragActions.Move, "link" => DragActions.Link, _ => DragActions.None };
        return (allowed & action) != 0 ? action : DragActions.None;
    }

    private static string EffectName(DragActions allowed) => allowed switch
    {
        DragActions.None => "none",
        DragActions.Copy => "copy",
        DragActions.Move => "move",
        DragActions.Link => "link",
        _ when allowed == (DragActions.Copy | DragActions.Link) => "copyLink",
        _ when allowed == (DragActions.Copy | DragActions.Move) => "copyMove",
        _ when allowed == (DragActions.Link | DragActions.Move) => "linkMove",
        _ => "all",
    };

    // Everything the drag carries, into the data the engine's drag begins with. A drag of files carries no text/plain: a page told about files
    // should not take their paths for typed text.
    private static async Task Fill(Incoming drag)
    {
        var offer = drag.Offer;
        var data = drag.Data;
        var files = offer.HasFiles ? await offer.ReadFilesAsync().ConfigureAwait(true) : [];
        var urls = offer.HasUrls ? await offer.ReadUrlsAsync().ConfigureAwait(true) : [];
        var text = offer.HasText ? await offer.ReadTextAsync().ConfigureAwait(true) : null;
        var html = offer.HasHtml ? await offer.ReadHtmlAsync().ConfigureAwait(true) : null;
        foreach (var path in files)
        {
            drag.Paths.Add(path);
            AddFile(data, path);
        }

        if (urls.Count > 0)
        {
            data.SetData("text/uri-list", string.Join("\r\n", urls));
        }

        if (!string.IsNullOrEmpty(text) && files.Count == 0)
        {
            data.SetData("text/plain", text);
        }

        if (!string.IsNullOrEmpty(html))
        {
            data.SetData("text/html", html);
        }
    }

    internal static void AddFile(DataTransfer data, string path)
    {
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            data.AddFile(new DataTransferFile(info.Name, MediaTypes.Of(info.Name), info.Length, () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), path));
        }
    }

    // ---- out of the page ------------------------------------------------------------------------------------------------------------------

    // Keeps what the page's dragstart handlers decided, once they have all run (this listener bubbles to the window last).
    private void WatchDrags(InteractivePage p)
    {
        p.Events.AddEventListener(EventTarget.Window, "dragstart", e =>
        {
            if (e is not OneRender.Interaction.DragEvent { DataTransfer: { } transfer })
            {
                return;
            }

            var items = new List<(string, string)>();
            foreach (var type in transfer.Types)
            {
                if (type != "Files")
                {
                    items.Add((type, transfer.GetData(type)));
                }
            }

            _dragOut = (items, transfer.EffectAllowed);
        }, new EventListenerOptions());
    }

    // The page's drag has reached the window's edge: the system takes it from here, as a browser does when a drag leaves its window.
    private void HandOverDrag(InteractivePage p)
    {
        if (_osDragRunning || _dragOut is not { } snapshot || StartSystemDrag is not { } start)
        {
            return;
        }

        var allowed = snapshot.Allowed switch
        {
            "none" => DragActions.None,
            "copy" => DragActions.Copy,
            "move" => DragActions.Move,
            "link" => DragActions.Link,
            "copyLink" => DragActions.Copy | DragActions.Link,
            "copyMove" => DragActions.Copy | DragActions.Move,
            "linkMove" => DragActions.Link | DragActions.Move,
            _ => DragActions.Copy | DragActions.Move | DragActions.Link,
        };
        var data = SystemDragData(snapshot.Items);
        if (allowed == DragActions.None || data is null)
        {
            return;
        }

        Task<DragActions> running;
        try
        {
            running = start(data, allowed);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or DragDropUnavailableException)
        {
            // No button held, or a system that cannot drag: the page's own drag goes on.
            return;
        }

        _osDragRunning = true;
        _ = Finish(running);
    }

    private async Task Finish(Task<DragActions> running)
    {
        var took = DragActions.None;
        try
        {
            took = await running.ConfigureAwait(true);
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException or DragDropUnavailableException)
        {
            // The drag ended without an answer: the page learns it was cancelled.
        }

        _osDragRunning = false;
        _dragOut = null;
        _buttonsDown = MouseButtons.None;
        if (Interactive is { } p && p.IsDragging)
        {
            if (_components is { } host)
            {
                host.OsDropEffect = (U.DragEffects)(byte)took;
            }

            Apply(p.CancelDrag());
        }
    }

    // What a dragstart left in the data transfer as the system's drag data: addresses with the file scheme are files, other addresses links.
    private static DragData? SystemDragData(List<(string Type, string Data)> items)
    {
        var data = new DragData();
        foreach (var (type, text) in items)
        {
            switch (type)
            {
                case "text/plain":
                    data.Text = text;
                    break;
                case "text/html":
                    data.Html = text;
                    break;
                case "text/uri-list":
                    foreach (var line in text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.StartsWith('#'))
                        {
                            continue;
                        }

                        if (Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.IsFile)
                        {
                            data.Files.Add(uri.LocalPath);
                        }
                        else if (Uri.TryCreate(line, UriKind.Absolute, out _))
                        {
                            data.Urls.Add(line);
                        }
                    }

                    break;
                default:
                    try
                    {
                        data.Set(type, Encoding.UTF8.GetBytes(text));
                    }
                    catch (ArgumentException)
                    {
                        // Not a media type the system can carry: the page's own drags still see it.
                    }

                    break;
            }
        }

        return data.IsEmpty ? null : data;
    }

    private bool OutsideWindow(float x, float y) => x < 0 || y < 0 || x >= _width || y >= _height;

    /// <summary>
    /// The pointer left the window (a platform that reports the leave). A page drag running goes to the system; otherwise the page learns the pointer is
    /// gone, so what was under it stops matching <c>:hover</c> and gets <c>mouseleave</c>. A press that holds the pointer keeps it: the window still owns it.
    /// </summary>
    internal void PointerLeft()
    {
        if (Interactive is not { } p)
        {
            return;
        }

        if (p.IsDragging)
        {
            HandOverDrag(p);
        }
        else if (_buttonsDown == 0)
        {
            Apply(p.HandlePointer(new PointerInput { Action = PointerAction.Leave, Time = _now, PointerType = "mouse" }));
        }
    }
}

// Media types by extension for the files a drop or a chooser names: the common ones a page branches on. Anything else is empty, as a browser's File reports.
internal static class MediaTypes
{
    private static readonly (string Extension, string Type)[] Known =
    [
        (".txt", "text/plain"), (".log", "text/plain"), (".md", "text/markdown"), (".html", "text/html"), (".htm", "text/html"),
        (".css", "text/css"), (".csv", "text/csv"), (".json", "application/json"), (".xml", "application/xml"),
        (".js", "text/javascript"), (".mjs", "text/javascript"), (".pdf", "application/pdf"), (".zip", "application/zip"),
        (".png", "image/png"), (".jpg", "image/jpeg"), (".jpeg", "image/jpeg"), (".gif", "image/gif"), (".webp", "image/webp"),
        (".svg", "image/svg+xml"), (".bmp", "image/bmp"), (".ico", "image/x-icon"),
        (".mp3", "audio/mpeg"), (".wav", "audio/wav"), (".ogg", "audio/ogg"),
        (".mp4", "video/mp4"), (".webm", "video/webm"), (".ics", "text/calendar"),
    ];

    public static string Of(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        foreach (var (known, type) in Known)
        {
            if (known == extension)
            {
                return type;
            }
        }

        return "";
    }

    /// <summary>The extensions of one media type, or of a family (<c>image/*</c>); empty when none is known.</summary>
    public static IEnumerable<string> ExtensionsOf(string type)
    {
        foreach (var (extension, known) in Known)
        {
            if (known == type || (type.EndsWith("/*", StringComparison.Ordinal) && known.StartsWith(type[..^1], StringComparison.Ordinal)))
            {
                yield return extension;
            }
        }
    }
}
