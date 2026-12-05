using RecursiveAI.OneGpu;

namespace OneApp;

internal static class GpuDeviceExtensions
{
    // A lost device has no work left to wait for, and waiting on it throws; teardown and resource replacement must still go on.
    public static void WaitIdleUnlessLost(this GpuDevice device)
    {
        if (!device.IsLost)
        {
            try
            {
                device.WaitIdle();
            }
            catch (GpuDeviceLostException)
            {
                // Lost while waiting: the same case.
            }
        }
    }
}
