using OneUI.Components;

namespace OneApp.Kit;

/// <summary>What an <see cref="UpdateBanner"/> shows.</summary>
public enum UpdateBannerState
{
    /// <summary>Nothing: the banner is not drawn.</summary>
    Hidden,

    /// <summary>A newer version is available: offers a button to download it.</summary>
    Available,

    /// <summary>The download is under way: shows <see cref="UpdateBanner.Progress"/>.</summary>
    Downloading,

    /// <summary>The download is checked and ready: offers "Restart to update".</summary>
    Ready,

    /// <summary>The update failed: shows <see cref="UpdateBanner.Message"/> and offers to try again.</summary>
    Failed,
}

/// <summary>
/// A ready-made "Update available / Restart to update" banner. It knows nothing about how updates work: the page sets <see cref="State"/>, <see cref="Version"/> and
/// <see cref="Progress"/> from what the app's updater reports and handles <see cref="OnAction"/> by taking the next step (download, then apply), so the same banner
/// serves the browser, where an update is a reload.
/// </summary>
/// <remarks>
/// It is a <c>role="status"</c> region with <c>aria-live="polite"</c>, so a screen reader announces each change. The dismiss button raises <see cref="OnDismiss"/>.
/// Colours come from the kit's tokens. All members are for the UI thread.
/// </remarks>
public partial class UpdateBanner
{
    /// <summary>What to show.</summary>
    [Param]
    public partial UpdateBannerState State { get; set; }

    /// <summary>The new version's number, shown in the text.</summary>
    [Param]
    public partial string? Version { get; set; }

    /// <summary>Download progress from 0 to 1, drawn while <see cref="State"/> is <see cref="UpdateBannerState.Downloading"/>.</summary>
    [Param]
    public partial double Progress { get; set; }

    /// <summary>The failure text shown while <see cref="State"/> is <see cref="UpdateBannerState.Failed"/>.</summary>
    [Param]
    public partial string? Message { get; set; }

    /// <summary>Called when the main button is pressed (download, restart or try again, by <see cref="State"/>).</summary>
    [Param]
    public partial Action? OnAction { get; set; }

    /// <summary>Called when the dismiss button is pressed; null hides that button.</summary>
    [Param]
    public partial Action? OnDismiss { get; set; }

    private string Title => State switch
    {
        UpdateBannerState.Available => "Update available",
        UpdateBannerState.Downloading => "Downloading update",
        UpdateBannerState.Ready => "Restart to update",
        UpdateBannerState.Failed => "Update failed",
        _ => "",
    };

    private string Detail => State switch
    {
        UpdateBannerState.Available => Version is { Length: > 0 } ? $"Version {Version} is ready to download." : "A new version is ready to download.",
        UpdateBannerState.Downloading => Version is { Length: > 0 } ? $"Version {Version}, {(int)(Math.Clamp(Progress, 0, 1) * 100)}%" : $"{(int)(Math.Clamp(Progress, 0, 1) * 100)}%",
        UpdateBannerState.Ready => Version is { Length: > 0 } ? $"Version {Version} is installed when the app restarts." : "The new version is installed when the app restarts.",
        UpdateBannerState.Failed => Message ?? "The update could not be installed. The current version is unchanged.",
        _ => "",
    };

    private string ActionLabel => State switch
    {
        UpdateBannerState.Available => "Download",
        UpdateBannerState.Ready => "Restart",
        UpdateBannerState.Failed => "Try again",
        _ => "",
    };

    private string PercentValue => ((int)(Math.Clamp(Progress, 0, 1) * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string Percent => PercentValue + "%";
}
