using System.Text;
using OneApp.Components;
using OneRender.Interaction;
using OnePlatform;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using U = OneUI.Components;

namespace OneApp.Rendering;

// Drag and drop with other programs. Into the page: what the system reports about a drag over the window becomes the HTML drag events
// (dragenter, dragover, dragleave, drop) at the element under the pointer, run through the processing model of HTML's "Drag and drop"
// section, and the page's answer (a cancelled dragover and its dropEffect) is what the system is told. Out of the page: a drag the page began
// (dragstart) that goes past the window's edge becomes the system's drag, carrying what the dragstart handlers put in the data transfer.
internal sealed partial class PageScreen
{
    // What a drag from another program is, from the moment it enters the window until it drops or leaves.
    private sealed class Incoming
    {
        public required DragOffer Offer { get; init; }

        public readonly ExternalDrag State = new();

        public MutableNode Target;

        public DragActions Operation;

        public double LastX = double.NaN, LastY = double.NaN;

        public bool Dropping;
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
            _incoming = new Incoming { Offer = offer };
            _incoming.State.Data.EffectAllowed = (U.DragEffects)(byte)offer.AllowedActions;
            Preview(_incoming);
        }

        var drag = _incoming;
        drag.State.X = x / _scale;
        drag.State.Y = y / _scale;
        drag.State.Modifiers = ComponentHost.Mods(modifiers);
        Evaluate(p, drag);
        Apply(InputOutcome.None);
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
        if (Interactive is { } p && !drag.Target.IsNull)
        {
            Fire(p, drag, "dragleave", drag.Target, cancelable: false);
        }

        ClearExternal();
        Apply(InputOutcome.None);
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
            _incoming = new Incoming { Offer = offer };
            _incoming.State.Data.EffectAllowed = (U.DragEffects)(byte)offer.AllowedActions;
        }

        var drag = _incoming!;
        if (!seen)
        {
            // A drop with no move before it (a source that sends none) is judged where it fell. Otherwise the page's last answer stands: the
            // drop event of some systems (Wayland's) carries no position, and the drag was over this spot when the user let go.
            drag.State.X = x / _scale;
            drag.State.Y = y / _scale;
            drag.State.Modifiers = ComponentHost.Mods(modifiers);
            Evaluate(p, drag);
        }

        drag.Dropping = true;
        var paths = new List<string>();
        try
        {
            await Load(drag, paths).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OperationCanceledException or DragDropUnavailableException)
        {
            // A source that went away or sent something unreadable: the drop carries what was read.
        }

        var performed = DragActions.None;
        if (Interactive is { } page && !offer.IsEnded)
        {
            var handled = false;
            if (drag.Operation != DragActions.None && !drag.Target.IsNull)
            {
                drag.State.Data.DropEffect = (U.DragEffects)(byte)drag.Operation;
                handled = !Fire(page, drag, "drop", drag.Target, cancelable: true);
                if (handled)
                {
                    performed = Allowed(drag.State.Data.DropEffect, offer.AllowedActions);
                }
            }
            else if (!drag.Target.IsNull)
            {
                Fire(page, drag, "dragleave", drag.Target, cancelable: false);
            }

            if (!handled && WantsFiles && paths.Count > 0 && FilesDropped is { } raise)
            {
                performed = (offer.AllowedActions & DragActions.Copy) != 0 ? DragActions.Copy : offer.AllowedActions;
                raise(paths);
            }
        }

        _incoming = null;
        ClearExternal();
        if (!offer.IsEnded)
        {
            offer.Finish(performed);
        }

        Apply(InputOutcome.None);
    }

    // HTML's drag-and-drop processing model for one iteration: dragenter at the element under the pointer, then dragleave at the one left,
    // then dragover at the target. The operation is what a cancelled dragover chose, one the source allows.
    private void Evaluate(InteractivePage p, Incoming drag)
    {
        MutableNode hit;
        try
        {
            hit = p.MutableElementFromPoint(drag.State.X, drag.State.Y);
        }
        catch (ArgumentException)
        {
            hit = default;
        }

        var body = _components?.Body ?? p.MutableDocument?.DocumentElement.LastChild ?? default;
        var immediate = hit.IsNull ? body : hit;
        if (immediate.IsNull)
        {
            drag.Operation = DragActions.None;
            return;
        }

        if (drag.Target.IsNull || !drag.Target.Equals(immediate))
        {
            var previous = drag.Target;
            var target = immediate;
            if (Fire(p, drag, "dragenter", immediate, cancelable: true))
            {
                // Not taken by a handler: the body gets the chance (HTML: the body is the default drop target).
                target = body.IsNull ? immediate : body;
                if (!target.Equals(immediate))
                {
                    Fire(p, drag, "dragenter", target, cancelable: true);
                }
            }

            if (!previous.IsNull && !previous.Equals(target))
            {
                Fire(p, drag, "dragleave", previous, cancelable: false);
            }

            drag.Target = target;
        }

        drag.State.Data.DropEffect = DefaultEffect(drag.Offer.AllowedActions, drag.State.Modifiers);
        var notCanceled = Fire(p, drag, "dragover", drag.Target, cancelable: true);
        if (notCanceled)
        {
            // Nothing in the page took it. An app that listens for dropped files takes them anywhere the page did not refuse.
            drag.Operation = WantsFiles && drag.Offer.HasFiles && (drag.Offer.AllowedActions & DragActions.Copy) != 0 ? DragActions.Copy : DragActions.None;
        }
        else
        {
            drag.Operation = Allowed(drag.State.Data.DropEffect, drag.Offer.AllowedActions);
        }

        drag.Offer.Accept(drag.Operation);
    }

    // The effect a drag has without a handler's say: what the keys ask for when the source allows it, else copy, move, link in that order.
    private static U.DragEffects DefaultEffect(DragActions allowed, U.EventModifiers keys)
    {
        var wanted = (keys & U.EventModifiers.Shift) != 0 ? DragActions.Move : (keys & U.EventModifiers.Control) != 0 ? DragActions.Copy : (keys & U.EventModifiers.Alt) != 0 ? DragActions.Link : DragActions.None;
        if (wanted != DragActions.None && (allowed & wanted) != 0)
        {
            return (U.DragEffects)(byte)wanted;
        }

        return (allowed & DragActions.Copy) != 0 ? U.DragEffects.Copy : (allowed & DragActions.Move) != 0 ? U.DragEffects.Move : (allowed & DragActions.Link) != 0 ? U.DragEffects.Link : U.DragEffects.None;
    }

    // dropEffect is one operation, and only one the source allows counts.
    private static DragActions Allowed(U.DragEffects effect, DragActions allowed)
    {
        var action = (effect & U.DragEffects.Copy) != 0 ? DragActions.Copy : (effect & U.DragEffects.Move) != 0 ? DragActions.Move : (effect & U.DragEffects.Link) != 0 ? DragActions.Link : DragActions.None;
        return (allowed & action) != 0 ? action : DragActions.None;
    }

    private void ClearExternal()
    {
        if (_components is { } host)
        {
            host.External = null;
        }
    }

    // Dispatches one drag event at a node. True when no handler cancelled it.
    private bool Fire(InteractivePage p, Incoming drag, string type, MutableNode target, bool cancelable)
    {
        Node node;
        try
        {
            node = p.NodeOf(target);
        }
        catch (ArgumentException)
        {
            return true;
        }

        if (node.IsNull)
        {
            return true;
        }

        var e = new OneRender.Interaction.DragEvent(type, bubbles: true, cancelable);
        if (_components is { } host)
        {
            host.External = drag.State;
        }

        try
        {
            return p.Events.Dispatch(e, EventTarget.Of(node));
        }
        finally
        {
            ClearExternal();
        }
    }

    // The formats are known when the drag enters; what they hold is read at the drop. A page decides in dragover whether it wants the drag from
    // the types alone ("Files" above all), so the link list is read at once to tell files from addresses. A source that can't be read before the
    // drop (some systems hand the data over only then) is taken for files, as a stand-in entry that the drop replaces.
    private void Preview(Incoming drag)
    {
        var data = drag.State.Data;
        foreach (var format in drag.Offer.Formats)
        {
            if (format is DragFormats.Text or DragFormats.Html)
            {
                data.SetData(format, "");
            }
        }

        if (drag.Offer.HasFiles)
        {
            _ = Peek(drag);
        }
    }

    private async Task Peek(Incoming drag)
    {
        IReadOnlyList<string> files = [];
        IReadOnlyList<string> urls = [];
        var failed = false;
        try
        {
            files = await drag.Offer.ReadFilesAsync().ConfigureAwait(true);
            urls = await drag.Offer.ReadUrlsAsync().ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or OperationCanceledException or DragDropUnavailableException)
        {
            failed = true;
        }

        if (!ReferenceEquals(_incoming, drag) || drag.Dropping)
        {
            return;
        }

        var data = drag.State.Data;
        if (urls.Count > 0)
        {
            data.SetData("text/uri-list", string.Join("\r\n", urls));
        }

        if (files.Count > 0 || failed)
        {
            data.ClearData("text/plain");
        }

        foreach (var path in files)
        {
            AddFile(data, path);
        }

        if (failed)
        {
            data.AddFile(new U.DataTransferFile("", "", 0, () => Stream.Null));
        }
    }

    private static void AddFile(U.DataTransfer data, string path)
    {
        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            data.AddFile(new U.DataTransferFile(info.Name, MediaTypes.Of(info.Name), info.Length, () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)));
        }
    }

    // Reads everything the drop carries into the data transfer the drop event hands out, and the paths it names.
    private static async Task Load(Incoming drag, List<string> paths)
    {
        var offer = drag.Offer;
        var data = new U.DataTransfer { EffectAllowed = drag.State.Data.EffectAllowed, DropEffect = drag.State.Data.DropEffect };
        var files = offer.HasFiles ? await offer.ReadFilesAsync().ConfigureAwait(true) : [];
        var urls = offer.HasUrls ? await offer.ReadUrlsAsync().ConfigureAwait(true) : [];
        var text = offer.HasText ? await offer.ReadTextAsync().ConfigureAwait(true) : null;
        var html = offer.HasHtml ? await offer.ReadHtmlAsync().ConfigureAwait(true) : null;
        foreach (var path in files)
        {
            paths.Add(path);
            AddFile(data, path);
        }

        if (urls.Count > 0)
        {
            data.SetData("text/uri-list", string.Join("\r\n", urls));
        }

        // A file drag also offers its paths as text; a page told about files should not take them for typed text.
        if (!string.IsNullOrEmpty(text) && files.Count == 0)
        {
            data.SetData("text/plain", text);
        }

        if (!string.IsNullOrEmpty(html))
        {
            data.SetData("text/html", html);
        }

        drag.State.Data = data;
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

    /// <summary>The pointer left the window with a page drag running (a platform that reports the leave): the drag goes to the system.</summary>
    internal void PointerLeft()
    {
        if (Interactive is { IsDragging: true } p)
        {
            HandOverDrag(p);
        }
    }
}

// Media types by extension for the files a drop names: the common ones a page branches on. Anything else is empty, as a browser's File reports.
internal static class MediaTypes
{
    public static string Of(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".txt" or ".log" => "text/plain",
        ".md" => "text/markdown",
        ".html" or ".htm" => "text/html",
        ".css" => "text/css",
        ".csv" => "text/csv",
        ".json" => "application/json",
        ".xml" => "application/xml",
        ".js" or ".mjs" => "text/javascript",
        ".pdf" => "application/pdf",
        ".zip" => "application/zip",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".bmp" => "image/bmp",
        ".ico" => "image/x-icon",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".ogg" => "audio/ogg",
        ".mp4" => "video/mp4",
        ".webm" => "video/webm",
        ".ics" => "text/calendar",
        _ => "",
    };
}
