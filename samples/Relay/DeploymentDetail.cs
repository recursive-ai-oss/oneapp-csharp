using OneApp.Kit;
using OneUI.Components;

namespace Relay;

/// <summary>One deployment's page: its facts, a notes field and a way to deploy it again. It opens on top of the list, and Back returns to the list as it was left.</summary>
public partial class DeploymentDetail
{
    /// <summary>The deployments; the page looks its row up here. Required.</summary>
    [Param(Required = true)]
    public partial DeploymentStore Store { get; set; }

    /// <summary>The deployment's id, such as <c>d-4821</c>. Required.</summary>
    [Param(Required = true)]
    public partial string Id { get; set; }

    /// <summary>Called with the row to deploy again.</summary>
    [Param]
    public partial Action<Deployment>? OnRedeploy { get; set; }

    /// <summary>Called when the person asks to go back.</summary>
    [Param]
    public partial Action? OnBack { get; set; }

    [State]
    private partial string Notes { get; set; }

    [State]
    private partial Strings T { get; set; }

    /// <summary>Creates the page with empty notes.</summary>
    public DeploymentDetail()
    {
        Notes = "";
        T = Strings.Current;
    }

    /// <inheritdoc />
    protected override void OnMounted()
    {
        T = Strings.Current;
        Strings.Changed += OnLanguage;
    }

    /// <inheritdoc />
    protected override void OnDisposed() => Strings.Changed -= OnLanguage;

    private void OnLanguage(Strings strings) => T = strings;

    private Deployment? Row => Store.Find(Id);

    private void Redeploy()
    {
        if (Row is { } d)
        {
            OnRedeploy?.Invoke(d);
        }
    }
}
