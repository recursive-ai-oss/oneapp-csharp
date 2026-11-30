namespace OneApp.Kit;

/// <summary>One message in a <see cref="ToastModel"/>.</summary>
/// <param name="Id">The number <see cref="ToastModel.Show"/> returned; it names the message to <see cref="ToastModel.Dismiss"/>.</param>
/// <param name="Title">The headline.</param>
/// <param name="Description">A second line, or null.</param>
/// <param name="Variant">The look.</param>
/// <param name="ActionLabel">The label of the action button, or null for none.</param>
/// <param name="OnAction">Called when the action button is pressed; the message is dismissed after it.</param>
public sealed record ToastMessage(int Id, string Title, string? Description, ToastVariant Variant, string? ActionLabel, Action? OnAction);

/// <summary>The messages a <see cref="Toaster"/> shows. The app can keep its own model or use <see cref="Default"/>, which <see cref="Toast"/> writes to.</summary>
/// <remarks>Not thread-safe; use it on the UI thread. Messages disappear after their duration when a <see cref="Toaster"/> showing the model is mounted in a host with a scheduler (the native host and the browser bridge have one), or <see cref="KitTimers.Scheduler"/> is set.</remarks>
public sealed class ToastModel
{
    private readonly List<ToastMessage> _items = [];
    private readonly Dictionary<int, IDisposable> _timers = [];
    private int _next;
    private OneUI.Components.IUiScheduler? _scheduler;

    /// <summary>How long a message stays by default: four seconds.</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(4);

    /// <summary>Set by a mounted <see cref="Toaster"/>, so durations run on its host's clock.</summary>
    internal void UseScheduler(OneUI.Components.IUiScheduler? scheduler) => _scheduler = scheduler;

    private IDisposable? After(TimeSpan delay, Action action) => _scheduler?.Schedule(delay, action) ?? KitTimers.After(delay, action);

    /// <summary>The model <see cref="Toast.Show"/> uses and a <see cref="Toaster"/> without a <c>Model</c> shows.</summary>
    public static ToastModel Default { get; } = new();

    /// <summary>The most messages shown at once; showing another dismisses the oldest. Default 3.</summary>
    public int MaxVisible { get; set; } = 3;

    /// <summary>The messages now showing, oldest first.</summary>
    public IReadOnlyList<ToastMessage> Items => _items;

    /// <summary>Raised after a message is added or removed.</summary>
    public event Action? Changed;

    /// <summary>Shows a message.</summary>
    /// <param name="title">The headline; not null.</param>
    /// <param name="description">A second line, or null.</param>
    /// <param name="variant">The look.</param>
    /// <param name="duration">How long it stays; null for <see cref="DefaultDuration"/>, <see cref="Timeout.InfiniteTimeSpan"/> or <see cref="TimeSpan.Zero"/> to stay until dismissed.</param>
    /// <param name="actionLabel">The label of an action button, or null for none.</param>
    /// <param name="onAction">Called when the action button is pressed.</param>
    /// <returns>The message's id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public int Show(string title, string? description = null, ToastVariant variant = ToastVariant.Default, TimeSpan? duration = null, string? actionLabel = null, Action? onAction = null)
    {
        ArgumentNullException.ThrowIfNull(title);
        int id = ++_next;
        _items.Add(new ToastMessage(id, title, description, variant, actionLabel, onAction));
        TimeSpan stay = duration ?? DefaultDuration;
        if (stay > TimeSpan.Zero && stay != Timeout.InfiniteTimeSpan && After(stay, () => Dismiss(id)) is { } timer)
        {
            _timers[id] = timer;
        }

        while (MaxVisible > 0 && _items.Count > MaxVisible)
        {
            RemoveAt(0);
        }

        Changed?.Invoke();
        return id;
    }

    /// <summary>Removes a message; nothing happens for an id that is already gone.</summary>
    /// <param name="id">The id <see cref="Show"/> returned.</param>
    public void Dismiss(int id)
    {
        int at = _items.FindIndex(m => m.Id == id);
        if (at >= 0)
        {
            RemoveAt(at);
            Changed?.Invoke();
        }
    }

    private void RemoveAt(int index)
    {
        int id = _items[index].Id;
        _items.RemoveAt(index);
        if (_timers.Remove(id, out IDisposable? timer))
        {
            timer.Dispose();
        }
    }
}

/// <summary>Shows messages from anywhere in the app on <see cref="ToastModel.Default"/>, which a <see cref="Toaster"/> placed once in the page displays.</summary>
public static class Toast
{
    /// <inheritdoc cref="ToastModel.Show"/>
    public static int Show(string title, string? description = null, ToastVariant variant = ToastVariant.Default, TimeSpan? duration = null, string? actionLabel = null, Action? onAction = null) =>
        ToastModel.Default.Show(title, description, variant, duration, actionLabel, onAction);

    /// <summary>Shows a <see cref="ToastVariant.Success"/> message.</summary>
    /// <param name="title">The headline.</param>
    /// <param name="description">A second line, or null.</param>
    /// <returns>The message's id.</returns>
    public static int Success(string title, string? description = null) => Show(title, description, ToastVariant.Success);

    /// <summary>Shows an <see cref="ToastVariant.Error"/> message.</summary>
    /// <param name="title">The headline.</param>
    /// <param name="description">A second line, or null.</param>
    /// <returns>The message's id.</returns>
    public static int Error(string title, string? description = null) => Show(title, description, ToastVariant.Error);

    /// <inheritdoc cref="ToastModel.Dismiss"/>
    public static void Dismiss(int id) => ToastModel.Default.Dismiss(id);
}
