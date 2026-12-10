namespace OneApp;

/// <summary>What puts a window's pixels on the screen.</summary>
public enum PresenterKind : byte
{
    /// <summary>The page is drawn on the GPU and presented through a swapchain.</summary>
    Gpu,

    /// <summary>OneRender's rasterizer paints the page on the CPU and the window shows the pixels (<c>Window.PresentPixels</c>).</summary>
    Cpu,

    /// <summary>Nothing is shown: the window is headless, or no presenter can work on this platform (see <see cref="PresenterUnavailableException"/>).</summary>
    None,
}

/// <summary>Why a window is not drawn on the GPU.</summary>
public enum PresenterReason : byte
{
    /// <summary>Nothing is wrong: the GPU is used.</summary>
    None,

    /// <summary>The app turned the GPU off with <see cref="AppOptions.UseGpu"/>.</summary>
    Requested,

    /// <summary>The user forced the CPU path with <c>ONEAPP_PRESENTER=cpu</c>.</summary>
    Environment,

    /// <summary>No GPU device could be made (no driver, a virtual machine, a remote session).</summary>
    NoGpuDevice,

    /// <summary>Creating the swapchain, drawing or presenting on the GPU failed for this window; it draws on the CPU from then on.</summary>
    GpuFailed,

    /// <summary>The window is see-through (<see cref="AppWindowOptions.Transparent"/>), which the CPU presenter carries to the compositor.</summary>
    Transparent,
}

/// <summary>How a window is presented and, when it is not on the GPU, why. It is decided once and does not flap back.</summary>
/// <param name="Kind">The presenter in use.</param>
/// <param name="Reason">Why the GPU is not used, or <see cref="PresenterReason.None"/>.</param>
/// <param name="Detail">The error message behind <paramref name="Reason"/> when there was a failure, otherwise null.</param>
public readonly record struct PresenterStatus(PresenterKind Kind, PresenterReason Reason, string? Detail = null)
{
    /// <summary>The environment variable users set to <c>cpu</c> to force the CPU path.</summary>
    public const string EnvironmentVariable = "ONEAPP_PRESENTER";

    /// <summary>Decides whether the GPU is skipped on purpose.</summary>
    /// <param name="useGpu"><see cref="AppOptions.UseGpu"/>.</param>
    /// <param name="environment">The value of <see cref="EnvironmentVariable"/>, or null.</param>
    /// <returns>The reason (<see cref="PresenterReason.Environment"/> wins over <see cref="PresenterReason.Requested"/>), or null when the GPU may be used.</returns>
    public static PresenterReason? ForcedReason(bool useGpu, string? environment)
    {
        if (string.Equals(environment?.Trim(), "cpu", StringComparison.OrdinalIgnoreCase))
        {
            return PresenterReason.Environment;
        }

        return useGpu ? null : PresenterReason.Requested;
    }

    /// <summary>Works out a window's presenter from what is available.</summary>
    /// <param name="hasGpuDevice">Whether the app has a GPU device.</param>
    /// <param name="hostReason">Why there is none (ignored when there is one).</param>
    /// <param name="hostDetail">The error behind <paramref name="hostReason"/>, or null.</param>
    /// <param name="canPresentPixels">Whether the window can show CPU pixels.</param>
    /// <param name="windowFailure">The failure that moved this window off the GPU, or null.</param>
    /// <returns>The status.</returns>
    public static PresenterStatus For(bool hasGpuDevice, PresenterReason hostReason, string? hostDetail, bool canPresentPixels, PresenterStatus? windowFailure)
    {
        if (windowFailure is { } failed)
        {
            return failed;
        }

        if (hasGpuDevice)
        {
            return new PresenterStatus(PresenterKind.Gpu, PresenterReason.None);
        }

        return new PresenterStatus(canPresentPixels ? PresenterKind.Cpu : PresenterKind.None, hostReason == PresenterReason.None ? PresenterReason.NoGpuDevice : hostReason, hostDetail);
    }
}

/// <summary>
/// Neither the GPU nor the CPU path can show a window on this platform: the GPU is off or failed, and the window system's window cannot take CPU
/// pixels (<c>Window.CanPresentPixels</c> is false).
/// </summary>
public sealed class PresenterUnavailableException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="status">The presenter state when it failed.</param>
    /// <param name="message">What was expected.</param>
    /// <param name="inner">The GPU error, or null.</param>
    public PresenterUnavailableException(PresenterStatus status, string message, Exception? inner = null) : base(message, inner) => Status = status;

    /// <summary>The presenter state when it failed.</summary>
    public PresenterStatus Status { get; }
}
