using OneUI.Components;

namespace OneApp.Kit;

/// <summary>One entry of a <see cref="PaginationBar"/>, as its template shows it.</summary>
internal sealed class PaginationEntry
{
    public int Key { get; init; }
    public int Page { get; init; }
    public bool IsEllipsis => Page == 0;
}

/// <summary>
/// A complete pager for a <see cref="PaginationModel"/>: Previous, the page numbers with ellipses where pages are left out, and Next. Choosing a number
/// or a control sets the model's <see cref="PaginationModel.Page"/>; the bar follows changes the app makes to it.
/// </summary>
/// <remarks>Attributes the page writes on the tag that are not parameters go to the landmark's element (the <c>nav</c>). All members are for the UI thread.</remarks>
public partial class PaginationBar
{
    private Action? _modelChanged;
    private PaginationModel? _subscribed;

    /// <summary>The shared page state. Required.</summary>
    [Param(Required = true)]
    public partial PaginationModel Model { get; set; }

    /// <summary>The accessible name of the landmark. Default "pagination".</summary>
    [Param]
    public partial string AriaLabel { get; set; }

    [State]
    private partial int Revision { get; set; }

    /// <summary>Creates the bar with a placeholder model; the parent's <c>Model</c> argument replaces it before the first build.</summary>
    public PaginationBar()
    {
        Model = new PaginationModel(1);
        AriaLabel = "pagination";
    }

    private IReadOnlyList<PaginationEntry> Entries
    {
        get
        {
            IReadOnlyList<int> items = Model.Items();
            var list = new List<PaginationEntry>(items.Count);
            int gaps = 0;
            foreach (int p in items)
            {
                // Ellipses take distinct negative keys so that two never share one.
                list.Add(new PaginationEntry { Key = p == 0 ? -(++gaps) : p, Page = p });
            }

            return list;
        }
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        _subscribed = Model;
        _modelChanged = () => Revision++;
        _subscribed.Changed += _modelChanged;
    }

    /// <inheritdoc />
    protected override void OnDisposed()
    {
        if (_subscribed is not null)
        {
            _subscribed.Changed -= _modelChanged;
        }
    }

    private bool CanPrevious => Model.CanPrevious;

    private bool CanNext => Model.CanNext;

    private int Current => Model.Page;

    private void Previous() => Model.Previous();

    private void Next() => Model.Next();

    private void Go(int page) => Model.Page = page;
}
