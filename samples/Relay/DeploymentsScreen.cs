using System.Globalization;
using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>The deployments table: search, two filters, sortable columns, paging, and a card list in place of the table on narrow windows.</summary>
public partial class DeploymentsScreen
{
    private const int PageSize = 8;

    /// <summary>The deployments to list. Required.</summary>
    [Param(Required = true)]
    public partial DeploymentStore Store { get; set; }

    /// <summary>Called when the person asks for a new deployment.</summary>
    [Param]
    public partial Action? OnNew { get; set; }

    /// <summary>Called with the row to deploy again.</summary>
    [Param]
    public partial Action<Deployment>? OnRedeploy { get; set; }

    /// <summary>Called with the id of the deployment whose page the person opened.</summary>
    [Param]
    public partial Action<string>? OnOpen { get; set; }

    [State]
    private partial string Search { get; set; }

    [State]
    private partial List<Deployment> Rows { get; set; }

    [State]
    private partial SortKey Sort { get; set; }

    [State]
    private partial bool Ascending { get; set; }

    [State]
    private partial int Page { get; set; }

    /// <summary>The status filter's state.</summary>
    public SelectModel StatusFilter { get; } = new("all");

    /// <summary>The environment filter's state.</summary>
    public SelectModel EnvFilter { get; } = new("all");

    /// <summary>The "started since" date filter's state: no later than today, which is the sample clock's date.</summary>
    public CalendarModel SinceFilter { get; } = new() { Today = DateOnly.FromDateTime(SampleData.Now), Max = DateOnly.FromDateTime(SampleData.Now) };

    /// <summary>Creates the screen sorted newest first.</summary>
    public DeploymentsScreen()
    {
        Search = "";
        Rows = [];
        Sort = SortKey.Started;
        Ascending = true;
        StatusFilter.ValueChanged += _ => FilterChanged();
        EnvFilter.ValueChanged += _ => FilterChanged();
        SinceFilter.ValueChanged += _ => FilterChanged();
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        Store.Changed += Refresh;
        Refresh();
    }

    /// <inheritdoc />
    protected override void OnDisposed() => Store.Changed -= Refresh;

    private void Refresh() => Rows = Store.Query(Search, StatusFilter.Value ?? "all", EnvFilter.Value ?? "all", Sort, Ascending, SinceFilter.Value);

    private void FilterChanged()
    {
        Page = 0;
        Refresh();
    }

    private void SearchChanged(string text)
    {
        Search = text;
        FilterChanged();
    }

    private void ClearFilters()
    {
        Search = "";
        StatusFilter.Value = "all";
        EnvFilter.Value = "all";
        SinceFilter.Value = null;
        FilterChanged();
    }

    private void SortBy(SortKey key)
    {
        if (Sort == key)
        {
            Ascending = !Ascending;
        }
        else
        {
            Sort = key;
            Ascending = true;
        }

        Page = 0;
        Refresh();
    }

    private string SortIcon(SortKey key) => Sort != key ? "sort" : Ascending ? "up" : "down";

    private string SortLabel(SortKey key)
    {
        string name = key == SortKey.Env ? "Environment" : key.ToString();
        return Sort != key ? $"Sort by {name}" : $"{name}, sorted {(Ascending ? "ascending" : "descending")}. Activate to sort {(Ascending ? "descending" : "ascending")}";
    }

    private int LastPage() => Math.Max(0, (Rows.Count - 1) / PageSize);

    private List<Deployment> PageRows() => Rows.Skip(Math.Min(Page, LastPage()) * PageSize).Take(PageSize).ToList();

    private string CountText()
    {
        if (Rows.Count == 0)
        {
            return "0 deployments";
        }

        int first = Math.Min(Page, LastPage()) * PageSize;
        return string.Create(CultureInfo.InvariantCulture, $"Showing {first + 1}-{Math.Min(first + PageSize, Rows.Count)} of {Rows.Count}");
    }
}
