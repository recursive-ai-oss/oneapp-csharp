using OneUI.Components;

namespace Relay;

/// <summary>A pill with a coloured dot and the status as a word, so colour is never the only signal.</summary>
public partial class StatusBadge
{
    /// <summary>The status to show.</summary>
    [Param(Required = true)]
    public partial DeployStatus Status { get; set; }

    private string Label => Status switch
    {
        DeployStatus.Queued => "Queued",
        DeployStatus.Running => "Running",
        DeployStatus.Succeeded => "Succeeded",
        _ => "Failed",
    };
}
