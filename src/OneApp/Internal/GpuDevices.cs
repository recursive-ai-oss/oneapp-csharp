using RecursiveAI.OneGpu;

namespace OneApp;

/// <summary>
/// The one place the app asks for a GPU device. A machine whose Vulkan driver cannot make an instance (a virtual machine, a driver without
/// its hardware, a remote session) keeps answering the same way, so the first failure is remembered for the process: asking the loader
/// again maps and unmaps the driver each time, which races with that driver's own threads and its changes to the process environment
/// and crashed the process at random places when several windows or tests started together.
/// </summary>
internal static class GpuDevices
{
    private static readonly object s_lock = new();
    private static string? s_failure;

    /// <summary>Makes a device with the loader's driver choice applied, one caller at a time.</summary>
    /// <param name="applicationName">Reported to the driver.</param>
    /// <returns>The device. The caller disposes it.</returns>
    /// <exception cref="GpuException">No device can be made; the same text for every call after the first failure.</exception>
    /// <exception cref="DllNotFoundException">The Vulkan loader is not installed.</exception>
    internal static GpuDevice Create(string applicationName)
    {
        lock (s_lock)
        {
            if (s_failure is not null)
            {
                throw new GpuException(s_failure);
            }

            try
            {
                return VulkanDrivers.WithDriversChosen(() => GpuBackends.CreateDevice(new GpuDeviceOptions { ApplicationName = applicationName }));
            }
            catch (Exception ex) when (ex is GpuException or DllNotFoundException or EntryPointNotFoundException)
            {
                s_failure = ex.Message;
                throw;
            }
        }
    }
}
