using System.Globalization;

namespace OneApp.Kit;

/// <summary>
/// The shared state of one <see cref="Collapsible"/>: whether it is open. The app creates one, passes it as <c>Model</c> to the
/// <see cref="Collapsible"/>, its <see cref="CollapsibleTrigger"/> and its <see cref="CollapsibleContent"/>, and may read or set <see cref="Open"/> at any time.
/// </summary>
/// <remarks>Not thread-safe; use it on the UI thread like the components that share it.</remarks>
public sealed class CollapsibleModel
{
    private static int s_next;

    private bool _open;
    private bool _disabled;

    /// <summary>Creates a model.</summary>
    /// <param name="open">Whether the content starts shown.</param>
    public CollapsibleModel(bool open = false)
    {
        _open = open;
        ContentId = "collapsible-" + Interlocked.Increment(ref s_next).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Whether the content is shown. Setting it raises <see cref="Changed"/> and <see cref="OpenChanged"/> if it differs.</summary>
    public bool Open
    {
        get => _open;
        set
        {
            if (_open != value)
            {
                _open = value;
                Changed?.Invoke();
                OpenChanged?.Invoke(value);
            }
        }
    }

    /// <summary>Whether the trigger is dimmed and does nothing. Raises <see cref="Changed"/> when it changes.</summary>
    public bool Disabled
    {
        get => _disabled;
        set
        {
            if (_disabled != value)
            {
                _disabled = value;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The element id of the content, which the trigger's <c>aria-controls</c> names.</summary>
    public string ContentId { get; }

    /// <summary>Raised after <see cref="Open"/> or <see cref="Disabled"/> changes, for the components that show them.</summary>
    public event Action? Changed;

    /// <summary>Raised with the new value after <see cref="Open"/> changes, for the app.</summary>
    public event Action<bool>? OpenChanged;
}
