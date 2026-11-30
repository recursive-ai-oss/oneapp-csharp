using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// The corner of the page where toast messages appear. Place one in the page, once; it shows <see cref="ToastModel.Default"/> (what <see cref="Toast.Show"/> writes to)
/// or the queue passed as <see cref="Model"/>.
/// </summary>
/// <remarks>
/// The region is <c>role="region"</c> with <c>aria-live="polite"</c>, so a screen reader announces a new message without interrupting. Each message has a close
/// button and, when asked, an action button. Messages leave after their duration on the host's scheduler (<see cref="UiContext.Scheduler"/>) or <see cref="KitTimers"/>. All members are for the UI thread.
/// </remarks>
public partial class Toaster
{
    private Action? _changed;
    private ToastModel? _subscribed;

    /// <summary>The messages to show; null for <see cref="ToastModel.Default"/>.</summary>
    [Param]
    public partial ToastModel? Model { get; set; }

    /// <summary>The accessible name of the region. Default <c>Notifications</c>.</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    /// <summary>Counts queue changes, so the list is re-read.</summary>
    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates a toaster for the default queue.</summary>
    public Toaster() => AriaLabel = "Notifications";

    private IReadOnlyList<ToastMessage> Items => (Model ?? ToastModel.Default).Items;

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model ?? ToastModel.Default;
        _subscribed.UseScheduler(Context.Scheduler);
        _changed = () => Revision++;
        _subscribed.Changed += _changed;
        Revision++;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _changed;
        }
    }

    private void Close(int id) => (Model ?? ToastModel.Default).Dismiss(id);

    private void Act(ToastMessage m)
    {
        m.OnAction?.Invoke();
        Close(m.Id);
    }
}
