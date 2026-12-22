using OnePlatform;

namespace OneApp;

// Drag and drop with other programs for one window: what lands on the page, and what the page drags out.
public sealed partial class AppWindow
{
    private Action<IReadOnlyList<string>>? _filesDropped;
    private bool _canAcceptDrops;

    /// <summary>
    /// Raised on the UI thread with the absolute paths of files and folders a user dropped on the window that the page did not take itself: no
    /// <c>drop</c> listener cancelled the event. Listening makes the window accept a drag that carries files anywhere over it, so an app that
    /// only wants files needs no markup for it. A page that wants the data itself listens for <c>dragover</c> and <c>drop</c> instead and reads
    /// <c>DataTransfer.files</c>. Not raised where the system has no drag and drop (<see cref="CanAcceptDrops"/> is false).
    /// </summary>
    public event Action<IReadOnlyList<string>>? FilesDropped
    {
        add
        {
            _filesDropped += value;
            _screen.WantsFiles = _filesDropped is not null;
        }

        remove
        {
            _filesDropped -= value;
            _screen.WantsFiles = _filesDropped is not null;
        }
    }

    /// <summary>
    /// Whether this window can take drags from other programs: the system supports it and, on Windows, the UI thread is a single-threaded
    /// apartment (mark <c>Main</c> with <c>[STAThread]</c>).
    /// </summary>
    public bool CanAcceptDrops => !IsClosed && _canAcceptDrops;

    /// <summary>
    /// Turns the window's acceptance of drags from other programs off or on. On by default where <see cref="CanAcceptDrops"/> can be true; while
    /// it is on, the page's <c>dragenter</c> and <c>dragover</c> listeners decide whether a drag is taken, and a drag nobody takes is refused
    /// without any effect. Set on the UI thread.
    /// </summary>
    /// <param name="accept">True to accept.</param>
    public void SetAcceptDrops(bool accept)
    {
        if (IsClosed)
        {
            return;
        }

        try
        {
            Window.AcceptDrops = accept && Window.IsDragTargetSupported;
        }
        catch (DragDropUnavailableException)
        {
            // This system, or this thread on Windows, cannot take drops: the window stays one that does not.
        }
    }

    private void AttachDragAndDrop()
    {
        _screen.StartSystemDrag = (data, allowed) => Window.StartDragAsync(data, allowed);
        _screen.FilesDropped = paths => _filesDropped?.Invoke(paths);
        SetAcceptDrops(true);
        // Whether the system took the window as a drop target says whether it can; a later SetAcceptDrops(false) does not change that.
        _canAcceptDrops = Window.AcceptDrops;
    }
}
