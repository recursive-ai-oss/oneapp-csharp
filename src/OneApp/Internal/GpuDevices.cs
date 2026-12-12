using RecursiveAI.OneGpu;

namespace OneApp;

/// <summary>
/// The one place the app asks for a GPU device. Requests are taken one at a time: the Vulkan loader maps drivers and the app changes the
/// process environment around it (<see cref="VulkanDrivers"/>), and doing either from several threads at once crashed the process at
/// random places when several windows or tests started together. Which driver choices failed is remembered in <see cref="VulkanDrivers"/>.
/// </summary>
internal static class GpuDevices
{
    private static readonly object s_lock = new();

    /// <summary>Makes a device with the loader's driver choice applied, one caller at a time.</summary>
    /// <param name="applicationName">Reported to the driver.</param>
    /// <returns>The device. The caller disposes it.</returns>
    /// <exception cref="GpuException">No device can be made with the driver choice.</exception>
    /// <exception cref="DllNotFoundException">The Vulkan loader is not installed.</exception>
    internal static GpuDevice Create(string applicationName)
    {
        lock (s_lock)
        {
            return VulkanDrivers.WithDriversChosen(() => GpuBackends.CreateDevice(new GpuDeviceOptions { ApplicationName = applicationName }));
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> while no GPU device is being made. Opening a media file asks the Vulkan loader once whether the machine decodes
    /// video in hardware; the loader must not run beside a device being made, or the process environment be rewritten under it.
    /// </summary>
    /// <param name="work">The call that may reach the Vulkan loader.</param>
    internal static T WhileLoaderIsQuiet<T>(Func<T> work)
    {
        lock (s_lock)
        {
            return work();
        }
    }
}
