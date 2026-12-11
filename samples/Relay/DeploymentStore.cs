using System.Globalization;

namespace Relay;

/// <summary>The column the deployments table is sorted by.</summary>
public enum SortKey
{
    /// <summary>Newest first (the default).</summary>
    Started,

    /// <summary>By service name.</summary>
    Service,

    /// <summary>By environment.</summary>
    Env,

    /// <summary>By status.</summary>
    Status,

    /// <summary>By how long it ran.</summary>
    Duration,
}

/// <summary>The deployments the screens share. Not thread-safe: use it on the UI thread.</summary>
public sealed class DeploymentStore
{
    private readonly List<Deployment> _all = SampleData.CreateDeployments();
    private int _next = 4822;

    /// <summary>Raised after any change, so screens can show it.</summary>
    public event Action? Changed;

    /// <summary>Every deployment, newest first.</summary>
    public IReadOnlyList<Deployment> All => _all;

    /// <summary>One deployment by its id, or null when there is none.</summary>
    /// <param name="id">The id, such as <c>d-4821</c>.</param>
    /// <returns>The deployment, or null.</returns>
    public Deployment? Find(string id) => _all.Find(d => d.Id == id);

    /// <summary>The deployments that match the filters, in the requested order.</summary>
    /// <param name="search">Text that must appear in the id, service, branch or author; empty for all.</param>
    /// <param name="status">A status name, or "all".</param>
    /// <param name="env">An environment name, or "all".</param>
    /// <param name="sort">The column to sort by.</param>
    /// <param name="since">When not null, only deployments that started on or after this date.</param>
    /// <param name="ascending">The direction; the default order for <see cref="SortKey.Started"/> is newest first, which is ascending age.</param>
    public List<Deployment> Query(string search, string status, string env, SortKey sort, bool ascending, DateOnly? since = null)
    {
        IEnumerable<Deployment> rows = _all;
        string needle = search.Trim();
        if (needle.Length > 0)
        {
            rows = rows.Where(d => Has(d.Id, needle) || Has(d.Service, needle) || Has(d.Branch, needle) || Has(d.Author, needle));
        }

        if (status != "all")
        {
            rows = rows.Where(d => d.StatusText.Equals(status, StringComparison.OrdinalIgnoreCase));
        }

        if (env != "all")
        {
            rows = rows.Where(d => d.Env == env);
        }

        if (since is { } from)
        {
            rows = rows.Where(d => DateOnly.FromDateTime(d.Started) >= from);
        }

        rows = sort switch
        {
            SortKey.Service => ascending ? rows.OrderBy(d => d.Service, StringComparer.Ordinal) : rows.OrderByDescending(d => d.Service, StringComparer.Ordinal),
            SortKey.Env => ascending ? rows.OrderBy(d => d.Env, StringComparer.Ordinal) : rows.OrderByDescending(d => d.Env, StringComparer.Ordinal),
            SortKey.Status => ascending ? rows.OrderBy(d => d.Status) : rows.OrderByDescending(d => d.Status),
            SortKey.Duration => ascending ? rows.OrderBy(d => d.DurationSeconds) : rows.OrderByDescending(d => d.DurationSeconds),
            _ => ascending ? rows.OrderBy(d => d.AgeMinutes) : rows.OrderByDescending(d => d.AgeMinutes),
        };
        return rows.ToList();
    }

    /// <summary>Queues a new deployment at the top.</summary>
    /// <param name="service">The service.</param>
    /// <param name="env">The environment.</param>
    /// <param name="branch">The branch.</param>
    /// <param name="author">Who is deploying.</param>
    /// <returns>The new row, status <see cref="DeployStatus.Queued"/>.</returns>
    public Deployment Add(string service, string env, string branch, string author)
    {
        var d = new Deployment
        {
            Id = "d-" + (_next++).ToString(CultureInfo.InvariantCulture),
            Service = service,
            Env = env,
            Branch = branch,
            Author = author,
            AgeMinutes = 0,
            Status = DeployStatus.Queued,
        };
        _all.Insert(0, d);
        Changed?.Invoke();
        return d;
    }

    /// <summary>Moves a deployment to a new state.</summary>
    /// <param name="d">The row.</param>
    /// <param name="status">Its new status.</param>
    /// <param name="seconds">How long it has run.</param>
    public void Set(Deployment d, DeployStatus status, int seconds)
    {
        d.Status = status;
        d.DurationSeconds = seconds;
        Changed?.Invoke();
    }

    /// <summary>How many deployments are in each state.</summary>
    public int Count(DeployStatus status) => _all.Count(d => d.Status == status);

    /// <summary>Share of finished deployments that succeeded, in percent.</summary>
    public double SuccessRate()
    {
        int ok = Count(DeployStatus.Succeeded);
        int bad = Count(DeployStatus.Failed);
        return ok + bad == 0 ? 100 : 100.0 * ok / (ok + bad);
    }

    /// <summary>The median run time of finished deployments, in seconds.</summary>
    public int MedianSeconds()
    {
        var times = _all.Where(d => d.Status is DeployStatus.Succeeded or DeployStatus.Failed).Select(d => d.DurationSeconds).Order().ToList();
        return times.Count == 0 ? 0 : times[times.Count / 2];
    }

    private static bool Has(string text, string needle) => text.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
