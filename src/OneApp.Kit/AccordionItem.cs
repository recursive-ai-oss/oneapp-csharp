using OneUI.Components;

namespace OneApp.Kit;

/// <summary>
/// One item of an <see cref="Accordion"/>: a header button showing <see cref="Title"/> (or the <c>title</c> slot) and, while the item is open, its content (the default slot).
/// </summary>
/// <remarks>
/// The header is a button inside an <c>h3</c> with <c>aria-expanded</c> and <c>aria-controls</c>; the content is a <c>role="region"</c> labelled by the header. Items must be
/// present from the start and in display order. Attributes the page writes on the tag that are not parameters go to the item's element. All members are for the UI thread.
/// </remarks>
public partial class AccordionItem
{
    private static int s_next;

    private readonly string _id;
    private Action? _modelChanged;
    private AccordionModel? _subscribed;

    private ElementRef Header { get; } = new();

    /// <summary>The shared open state. Required.</summary>
    [Param(Required = true)]
    public partial AccordionModel Model { get; set; }

    /// <summary>The value that names this item in <see cref="AccordionModel.Values"/>. Required.</summary>
    [Param(Required = true)]
    public partial string Value { get; set; }

    /// <summary>The header's text. For a richer header use the <c>title</c> slot, which replaces it.</summary>
    [Param]
    public partial string Title { get; set; }

    /// <summary>Whether the header is dimmed, cannot be chosen and is skipped by the arrow keys.</summary>
    [Param]
    public partial bool Disabled { get; set; }

    /// <summary>Whether the item is open.</summary>
    public bool Open => Model.IsOpen(Value);

    [State]
    private partial int Revision { get; set; }

    private string TriggerId => _id + "-trigger";

    private string PanelId => _id + "-panel";

    /// <summary>Creates an item with a placeholder model; the parent's arguments replace it before the first build.</summary>
    public AccordionItem()
    {
        Model = new AccordionModel();
        Value = "";
        Title = "";
        _id = "accordion-item-" + System.Threading.Interlocked.Increment(ref s_next).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _subscribed.Register(this);
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
            _subscribed.Unregister(this);
        }
    }

    internal void FocusHeader() => Header.Focus();

    private void Toggle()
    {
        if (!Disabled)
        {
            Model.Toggle(Value);
        }
    }

    private void Key(KeyboardEvent e)
    {
        if (Model.Navigate(this, e.Key))
        {
            e.PreventDefault();
        }
    }
}
